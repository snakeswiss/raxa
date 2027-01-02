// SPDX-License-Identifier: GPL-2.0-or-later
using System.Numerics;
using Raxa.Core.Formats;

namespace Raxa.Core.Scene;

/// <summary>Additions that the program makes itself when it saves.</summary>
public sealed record Fx
{
    public Weather? Weather { get; init; } public Breath? Breath { get; init; } public MapPlan? Map { get; init; } public Haze? Haze { get; init; } public Tint? Tint { get; init; } public Mist? Mist { get; init; }
    /// <summary>Own commands in text form, put into the script of every region.</summary>
    public string Commands { get; init; } = "";
    /// <summary>Things of a versus stage that were read as models, see <see cref="Fixtures"/>; Bare = the script keeps none of its own.</summary>
    public List<string> Things { get; init; } = []; public bool Bare { get; init; }
    /// <summary>Which of them changed, so that a save leaves the others alone.</summary>
    public bool WeatherNew { get; init; } public bool BreathNew { get; init; } public bool MapNew { get; init; } public bool HazeNew { get; init; } public bool TintNew { get; init; } public bool MistNew { get; init; }
}

/// <summary>The open map: items, pictures, light and look, with undo.</summary>
public sealed class MapDoc
{
    sealed record State(List<Item> Items, Dictionary<uint, TexEntry> Tex, LightSet Sun, Look Look, List<uint> Sounds, List<ColLine> Lines, Dictionary<string, string> Texts, Dictionary<Tune, MusicPiece> Music, Fx Fx, MissionInfo? Mission, Dictionary<long, int> Cases, Part Dirty, int Rev, string What);

    public List<Item> Items = [];
    public Dictionary<uint, TexEntry> Textures = [];
    /// <summary>Sun and ambient light of the stage; the lamps are items.</summary>
    public LightSet Sun = new();
    public Look Look = new();
    /// <summary>Step sound names of the collision, up to 15.</summary>
    public List<uint> Sounds = [];
    /// <summary>Lines of the collision file that no item uses.</summary>
    public List<ColLine> Lines = [];
    /// <summary>Scripts edited as text (file name -> text).</summary>
    public Dictionary<string, string> Texts = [];
    /// <summary>Own music instead of the stage's.</summary>
    public Dictionary<Tune, MusicPiece> Music = [];
    /// <summary>Weather, breath, mini map and own commands.</summary>
    public Fx Fx = new();
    /// <summary>Grid of the collision that came from another stage.</summary>
    public Geom.Grid? Cells;
    /// <summary>Single player side of the stage, null for a versus stage.</summary>
    public MissionInfo? Mission;
    /// <summary>Values chosen for variables of the saved game, for reading the script.</summary>
    public Dictionary<long, int> Cases = [];
    public Stage? Base;
    public Part Dirty;
    public string Title = "map";
    public string? Path;
    /// <summary>Goes up with every change.</summary>
    public int Rev { get; private set; }
    public int SavedRev { get; set; }
    public bool Unsaved => Rev != SavedRev;
    int _next = 1, _stamp = 1, _top;
    readonly List<State> _undo = [], _redo = [];

    public MapDoc() { foreach (var s in new[] { "CONC_A", "IRON_A", "IRON_B", "IRON_C", "IRON_D", "WOOD_A", "PIPE_A", "GLAS_A", "SOIL_A", "GRAS_A", "SNOW_A", "ROCK_A", "WATE_A" }) Sounds.Add(Hash.Str24(s)); }

    State Snap(string what) => new([.. Items], new(Textures), Sun, Look, [.. Sounds], [.. Lines], new(Texts), new(Music), Fx, Mission, new(Cases), Dirty, Rev, what);
    void Put(State s) { Items = [.. s.Items]; Textures = new(s.Tex); Sun = s.Sun; Look = s.Look; Sounds = [.. s.Sounds]; Lines = [.. s.Lines]; Texts = new(s.Texts); Music = new(s.Music); Fx = s.Fx; Mission = s.Mission; Cases = new(s.Cases); Dirty = s.Dirty; Rev = s.Rev; _stamp++; }

    /// <summary>Starts a change. Everything up to the next Begin is one undo step; the same non-empty key continues the last step.</summary>
    public void Begin(string what, string? key = null)
    {
        if (key != null && _key == key && _undo.Count > 0 && _redo.Count == 0) { Rev = ++_top; return; }
        _key = key; _undo.Add(Snap(what)); if (_undo.Count > 200) _undo.RemoveAt(0); _redo.Clear(); _stamp++; Rev = ++_top;
    }
    string? _key;
    /// <summary>The next Begin starts a new step even with the same key.</summary>
    public void Seal() => _key = null;
    public string? UndoName => _undo.Count > 0 ? _undo[^1].What : null;
    public string? RedoName => _redo.Count > 0 ? _redo[^1].What : null;
    public bool Undo() { if (_undo.Count == 0) return false; var s = _undo[^1]; _undo.RemoveAt(_undo.Count - 1); _redo.Add(Snap(s.What)); Put(s); _key = null; return true; }
    public bool Redo() { if (_redo.Count == 0) return false; var s = _redo[^1]; _redo.RemoveAt(_redo.Count - 1); _undo.Add(Snap(s.What)); Put(s); _key = null; return true; }
    /// <summary>Takes the last step back without a redo.</summary>
    public void Cancel() { if (Undo()) _redo.Clear(); }
    public void ClearHistory() { _undo.Clear(); _redo.Clear(); _key = null; }

    /// <summary>A copy for work in the background; later changes here do not touch it.</summary>
    public MapDoc Freeze() { _stamp++; return new MapDoc { _stamp = _stamp, Items = [.. Items], Textures = new(Textures), Sun = Sun, Look = Look, Sounds = [.. Sounds], Lines = [.. Lines], Texts = new(Texts), Music = new(Music), Fx = Fx, Cells = Cells, Mission = Mission, Cases = new(Cases), Base = Base, Dirty = Dirty, Title = Title, Path = Path, _next = _next, Rev = Rev }; }

    public Item? Find(int id) { foreach (var i in Items) if (i.Id == id) return i; return null; }
    public T? Find<T>(int id) where T : Item => Find(id) as T;
    public IEnumerable<T> All<T>() where T : Item => Items.OfType<T>();

    public T Add<T>(T i) where T : Item { i.Id = _next++; i.Stamp = _stamp; Items.Add(i); Dirty |= i.Part; return i; }
    /// <summary>Loading only: keeps the number and does not mark anything as changed.</summary>
    public T Load<T>(T i) where T : Item { if (i.Id == 0) i.Id = _next++; else _next = Math.Max(_next, i.Id + 1); i.Stamp = _stamp; Items.Add(i); return i; }

    /// <summary>After items came from a copy of this document: the next free number.</summary>
    public void Renumber() { foreach (var i in Items) { _next = Math.Max(_next, i.Id + 1); i.Stamp = 0; } }
    /// <summary>The item was made or changed in this step.</summary>
    public bool Fresh(Item i) => i.Stamp == _stamp;
    /// <summary>The item, ready to be changed in this step.</summary>
    public T? Own<T>(int id) where T : Item
    {
        int k = Items.FindIndex(i => i.Id == id); if (k < 0 || Items[k] is not T t) return null; Dirty |= t.Part;
        if (t.Stamp != _stamp) { t = (T)t.Copy(); t.Stamp = _stamp; t.Auto = false; Items[k] = t; }
        return t;
    }
    public void Remove(int id) { int k = Items.FindIndex(i => i.Id == id); if (k < 0) return; Dirty |= Items[k].Part; Items.RemoveAt(k); if (Items.RemoveAll(i => i is ColObj c && c.From == id) > 0) Dirty |= Part.Collision; }

    public TexEntry SetTexture(uint code, Picture p, string name, int colors = 16)
    {
        var e = Textures.TryGetValue(code, out var o) ? o.Copy() : new TexEntry { Code = code, Name = name, Colors = colors };
        e.Pic = p; e.Changed = true; if (o == null) e.Colors = colors; Textures[code] = e; Dirty |= Part.Textures; return e;
    }

    /// <summary>A free name word for a zone, line or corner.</summary>
    public uint FreeId(uint from)
    {
        var used = new HashSet<uint>(); foreach (var i in Items) switch (i) { case ZoneObj z: used.Add(z.Z.Id & 0xFFFFFF); break; case CornerObj c: used.Add(c.C.Id & 0xFFFFFF); break; case CatchObj c: used.Add(c.Zone & 0xFFFFFF); used.Add(c.Line & 0xFFFFFF); break; case LadderObj l: used.Add(l.FootZone); used.Add(l.TopZone); break; }
        foreach (var l in Lines) used.Add(l.Id & 0xFFFFFF); while (used.Contains(from)) from++; return from;
    }

    public Box Bounds()
    {
        var b = Box.Empty; foreach (var i in Items) if (i is MeshObj { Role: Role.Level } m && m.Mesh.Count > 0) b.Add(m.Bounds());
        if (b.IsEmpty) foreach (var i in Items) if (i is ColObj c && c.Faces.Count > 0) b.Add(c.Bounds()); if (b.IsEmpty) foreach (var i in Items) if (i is not MeshObj { Role: Role.Sky }) b.Add(i.Bounds());
        return b.IsEmpty ? new(new(-5000, 0, -5000), new(5000, 3000, 5000)) : b;
    }

    /// <summary>Lamps, shade boxes and sun as one light set.</summary>
    public LightSet Lights() { var s = new LightSet { SunDir = Sun.SunDir, Sun = Sun.Sun, Ambient = Sun.Ambient }; s.Lights.AddRange(All<LightObj>().Select(l => l.L)); return s; }

    /// <summary>All level faces in the world, in the order they are drawn.</summary>
    public Soup LevelSoup()
    {
        var l = All<MeshObj>().Where(m => m.Role == Role.Level && m.Mesh.Count > 0).ToList(); if (l.Count == 1 && l[0].Matrix.IsIdentity) return l[0].Mesh;
        var s = new Soup(l.Sum(m => m.Mesh.Count)); int off = 0; foreach (var m in l) { var w = m.World(); int top = 0; for (int t = 0; t < w.Count; t++) { top = Math.Max(top, w.Order[t]); s.AddFrom(w, t); s.Order[s.Count - 1] = off + w.Order[t]; } off += top + 1; }
        return s;
    }
}
