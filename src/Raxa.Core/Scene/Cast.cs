// SPDX-License-Identifier: GPL-2.0-or-later
using System.Numerics;
using Raxa.Core.Formats;

namespace Raxa.Core.Scene;

/// <summary>Models and motions that the user's own disc keeps outside of the stages: weapons, the player, the claymore.</summary>
public sealed class DiscModels
{
    public readonly Dictionary<uint, byte[]> Models = [], Pictures = []; public readonly Dictionary<string, byte[]> Motions = [];
    /// <summary>Bodies and motions of the stages in <see cref="Arsenal.Stages"/>.</summary>
    public readonly Dictionary<string, Stage> Stages = [];
    public static readonly uint Player = Hash.Str24("sna_def");

    public static DiscModels Read(Disc d, CancellationToken stop = default)
    {
        var o = new DiscModels();
        if (d.Read(Disc.StageDir + "r_main01/_zar") is { } z) foreach (var m in Zar.Read(z, out _)) { stop.ThrowIfCancellationRequested(); if (m.Name == "resident.dar") foreach (var x in Dar.Read(m.Data, out _)) o.Take(x); else if (m.Name == "resident.qar") foreach (var x in Qar.Read(m.Data)) o.Take(x); }
        if (d.Read("psp_game/usrdir/slot.dat") is { } b) { stop.ThrowIfCancellationRequested(); o.Slots(b, [.. Arms.Models, Player, .. Stars.Models, .. Inmate.Models]); if (d.Game == 2) o.Stages[Stars.People] = Stars.Bodies(o); }
        // cameras and dogs, so that they can be shown on every base
        foreach (var (n, files) in d.Game == 1 ? [("st09", "sv_camera"), ("st19", "gun_camera"), ("st05", "grd")] : new[] { ("trneko0103", "gun_camera"), ("trneko0901", "grd") }) if (d.Open(n) is { } has) foreach (var (f, b2) in has.All()) if (f.StartsWith(files + ".") || f.StartsWith(files + "_def.")) o.Take(new(f, b2));
        foreach (var n in Arsenal.Stages(d.Game).Append(Arsenal.FrogStage(d.Game)))
        {
            stop.ThrowIfCancellationRequested(); if (d.Open(n) is not { } st) continue; st = o.Stages[n] = Arsenal.Part(st); if (n == Arsenal.FrogStage(d.Game)) { foreach (var (f, b2) in st.All()) if (f.StartsWith("kerotan.")) o.Take(new(f, b2)); o.Stages[n] = Stage.From(n, st.All().Where(f => f.name.StartsWith("kerotan."))); continue; } foreach (var (f, b2) in st.All()) if (!f.EndsWith(".mtar")) o.Take(new(f, b2));
            if (st.Get("researcher.mtar") is { } rm) o.Motions.TryAdd("researcher", rm); if (st.Get("enemy.mtar") is { } m) { if (!o.Motions.TryGetValue("enemy", out var had)) o.Motions["enemy"] = m; else { var x = new Mtar(had); var y = new Mtar(m); if (x.Count == y.Count) { var more = Enumerable.Range(0, x.Count).Where(i => x.NameOf(i) == 0 && y.NameOf(i) != 0).ToHashSet(); if (more.Count > 0) o.Motions["enemy"] = Mtar.Merge(had, m, more); } } }
        }
        return o;
    }
    /// <summary>Only the people who can play a boss.</summary>
    public static DiscModels OfPeople(Disc d) { var o = new DiscModels(); if (d.Game == 2 && d.Read("psp_game/usrdir/slot.dat") is { } b) o.Slots(b, [.. Stars.Models]); return o; }
    void Take(Member m) { if (m.Name.EndsWith(".mdp")) Models[Hash.Str24(m.Name[..^4])] = m.Data; else if (m.Name.EndsWith(".txp")) Pictures[Hash.Str24(m.Name[..^4])] = m.Data; else if (m.Name.EndsWith(".mtar")) Motions[m.Name[..^5]] = m.Data; }

    /// <summary>The file is a row of pages; each begins with the kinds, names and places of its parts.</summary>
    void Slots(byte[] b, HashSet<uint> want)
    {
        if (b.Length < 0x1000) return; var r = new Bin(b); int n = r.U16(8); long at = 0x800;
        for (int p = 0; p < n && at + 4 < b.Length; p++)
        {
            int c = r.I32((int)at); if (c is < 1 or > 4096) return; long start = at + ((4 + 8 * c + 0x7FF) & ~0x7FF); int size = 0; var l = new List<(uint key, int from)>();
            for (int i = 0; i < c; i++) { uint k = r.U32((int)at + 4 + 8 * i); int f = (int)(r.U32((int)at + 8 + 8 * i) & 0x3FFFFFFF); if (k == 0x7F000002) size = f; else l.Add((k, f)); }
            if (l.Exists(x => x.key >> 24 == 0x13 && want.Contains(x.key & 0xFFFFFF))) foreach (var (k, f) in l) { if (k >> 24 is not (0x13 or 0x14)) continue; int end = l.Select(x => x.from).Append(size).Where(x => x > f).DefaultIfEmpty(f).Min(); if (end <= f || start + end > b.Length) continue; var to = k >> 24 == 0x13 ? Models : Pictures; to.TryAdd(k & 0xFFFFFF, b[(int)(start + f)..(int)(start + end)]); }
            at = start + ((size + 0x7FF) & ~0x7FF);
        }
    }
}

/// <summary>The real models of soldiers, dogs, cameras, mines, bosses and of the player, with their motions.</summary>
public sealed class Cast
{
    readonly Dictionary<uint, byte[]> _mdp = [], _txp = []; readonly Dictionary<string, byte[]> _mtar = []; readonly Dictionary<string, Figure?> _made = []; readonly Dictionary<string, Mtar?> _motions = []; readonly int _game;
    /// <summary>The disc was read: weapons, the claymore and the player can be shown.</summary>
    public bool HasDisc { get; }

    public Cast(Stage? st, DiscModels? disc)
    {
        _game = Memory.GameOf(st) is > 0 and var g ? g : 2; HasDisc = disc != null;
        if (st != null) foreach (var (n, b) in st.All()) if (n.EndsWith(".mdp")) _mdp.TryAdd(Hash.Str24(n[..^4]), b); else if (n.EndsWith(".txp")) _txp.TryAdd(Hash.Str24(n[..^4]), b); else if (n.EndsWith(".mtar")) _mtar.TryAdd(n[..^5], b);
        if (disc != null) { foreach (var (k, b) in disc.Models) _mdp.TryAdd(k, b); foreach (var (k, b) in disc.Pictures) _txp.TryAdd(k, b); foreach (var (k, b) in disc.Motions) if (k == "enemy" || k == "researcher" && !Calm(_mtar.GetValueOrDefault(k))) _mtar[k] = b; else _mtar.TryAdd(k, b); }
    }

    const uint Idle = 0x23A919;
    /// <summary>Some stages bring the motions of scientists without the one for standing.</summary>
    static bool Calm(byte[]? b) { try { return b != null && new Mtar(b).Find(Idle) >= 0; } catch (Exception e) when (e is FormatException or IndexOutOfRangeException or ArgumentException) { return false; } }

    Mtar? Motions(string n) { if (!_motions.TryGetValue(n, out var m)) { m = null; try { if (_mtar.TryGetValue(n, out var b)) m = new Mtar(b); } catch (Exception e) when (e is FormatException or IndexOutOfRangeException or ArgumentException) { } _motions[n] = m; } return m; }
    Figure? Make(string key, Func<Figure?> make) { if (!_made.TryGetValue(key, out var f)) { try { f = make(); } catch (Exception e) when (e is FormatException or IndexOutOfRangeException or ArgumentException or OverflowException) { f = null; } _made[key] = f; } return f; }

    /// <summary>A man: look = which of the heads of his model, motions = file of his motions, arm = item in his right hand.</summary>
    Figure? Man(string model, int look, string motions, int arm, string more = "", bool shield = false, uint body = 0) => Make($"{model}/{body}/{look}/{motions}/{arm}/{shield}", () =>
    {
        if (!_mdp.TryGetValue(body != 0 ? body : Hash.Str24(model), out var b)) return null; var f = new Figure(Motions(motions)); f.Add(new Mdp(b), _txp, look); if (more.Length > 0 && _mdp.TryGetValue(Hash.Str24(more), out var e)) f.Add(new Mdp(e), _txp, 0, stay: true);
        if (Arms.Model(arm) is > 0 and var h && _mdp.TryGetValue(h, out var w)) f.Add(new Mdp(w), _txp, 0, Arms.Hand, Arms.Grip(arm));
        if (motions == "grd") f.Acts((0xC4B117, 0), (0xC41063, 0), (0xC41063, 0)); else if (motions == "researcher") f.Acts((Idle, 0), (0, 0), (0, 0)); else if (motions == "enemy") { var (idle, walk, slow) = shield ? ((0xCD3387, 0x5AD092), (0x8A3509, 0xB30973), (0x9B3B17, 0x2CAAC9)) : Holds(arm); f.Acts(idle, walk, slow); } return f;
    });

    /// <summary>How calm soldiers stand, walk and take stairs with an item, as seen in the running game: a motion for the body and one for the arms.</summary>
    static ((uint, uint) idle, (uint, uint) walk, (uint, uint) slow) Holds(int item)
    {
        const uint Stand = 0xCD3387, Walk = 0x8A3509, Steps = 0x9B3B17; return item switch
        {
            6 or 7 or 8 or 9 => ((Stand, 0x4A0F7B), (0x6945D1, 0x4A0F7B), (Steps, 0x87AE8C)), 12 or 13 => ((Stand, 0x040F60), (Walk, 0xA43F97), (Steps, 0xC7BCC1)), 14 => ((Stand, 0x3244AE), (0x740920, 0x3244AE), (Steps, 0x8A7B38)),
            4 or 5 or 18 => ((Stand, 0xA1A233), (Walk, 0xBD4000), (Steps, 0x47F14E)), _ => ((Stand, 0), (Walk, 0), (Steps, 0)),
        };
    }

    public Figure? Of(GuardObj g) => g.Star is { Body.Length: > 0 } s && Stars.All.FirstOrDefault(x => x.Key == s.Body) is { Key: not null } who && Man(who.Key, 0, "enemy", g.Weapon == Stars.Pistol ? who.Arm : Arms.Item(g.Weapon), body: who.Near) is { } him ? him : Troops.Model(_game, g.Unit) is { Length: > 0 } m ? Man(m + "_def", g.Look, g.Weapon == 0 ? "researcher" : "enemy", Arms.Item(g.Weapon), shield: g.Weapon == Arsenal.WithShield) : null;
    public Figure? Of(Inmate? w) => w is { Near: not 0 } ? Man("inmate" + w.Id, w.Look, "researcher", 0, body: w.Near) : null;
    public Figure? Player => Man("sna_def", 0, "snake", 0);

    public Figure? Of(ThingObj t) => t.Kind switch
    {
        ThingKind.Start => Player, ThingKind.Dog => Man("grd_def", 0, "grd", 0), ThingKind.GunCamera => Thing(Hash.Str24("gun_camera")), ThingKind.Camera => Thing(Hash.Str24("sv_camera")), ThingKind.Claymore => Thing(Hash.Str24("mon50")), ThingKind.Barrel => Thing(Mission.BarrelModel), ThingKind.Kerotan => Thing(Hash.Str24("kerotan")), ThingKind.Loot => Thing((t.Loot.Select(Good.Of).FirstOrDefault(g => g != null) ?? Good.All[0]).Shape),
        ThingKind.Boss => t.Info switch { "Python" => Man("pyt_def", 0, "python", 0), "Null" => Man("nul_def", 0, "null", 0), "Gene" => Man("nen_def", 0, "gene", 0), "Cunningham" => Man("cun_def", 0, "cun", 0, "fph"), "Metal Gear" => Man("metalgear_MPO", 0, "metalgear", 0), _ => null },
        ThingKind.Goal or ThingKind.Mine or ThingKind.Marker or ThingKind.Solid => null, _ => t.Word != 0 ? Thing(t.Word) : null,
    };
    Figure? Thing(uint model) => Make("thing/" + model, () => { if (!_mdp.TryGetValue(model, out var b)) return null; var f = new Figure(null); f.Add(new Mdp(b), _txp, 0); return f; });
}

/// <summary>A model that is ready to be drawn: its parts, the pictures they use and its motions.</summary>
public sealed class Figure(Mtar? motions)
{
    sealed record Part(Mdp Model, int From, int[] Tris, uint Joint, Matrix4x4 Hold, bool Stay);
    readonly List<Part> _parts = [];
    /// <summary>All parts at rest; <see cref="Pose"/> gives the corners in a motion.</summary>
    public readonly Soup Faces = new(); public readonly Dictionary<uint, Picture> Pictures = []; public Mtar? Motions => motions; readonly Dictionary<int, Mtar.Motion?> _m = [];
    public Mtar.Motion? Motion(int i) { if (motions == null) return null; if (!_m.TryGetValue(i, out var m)) _m[i] = m = motions.Get(i); return m; }
    /// <summary>Numbers of the motions for standing, walking and walking on stairs; frames to the second as measured in the game.</summary>
    public int Idle { get; private set; } public int Walk { get; private set; } = -1; public int Slow { get; private set; } = -1; public const double Rate = 60;
    public void Acts((uint, uint) idle, (uint, uint) walk, (uint, uint) slow)
    {
        if (motions == null) return; int Set((uint body, uint arms) a) { int i = a.body == 0 ? -1 : motions.Find(a.body); if (i >= 0 && a.arms != 0 && motions.Find(a.arms) is >= 0 and var j) _over[i] = j; return i; } Idle = Math.Max(0, Set(idle)); Walk = Set(walk); Slow = Set(slow);
    }
    readonly Dictionary<int, int> _over = [];
    /// <summary>The motion of the arms that goes with a motion of the body.</summary>
    public Mtar.Motion? Over(int i) => _over.TryGetValue(i, out int j) ? Motion(j) : null;
    /// <summary>Way of a motion in one second.</summary>
    public double Speed(int i) => Motion(i) is { Root.Length: > 1 } m ? Math.Abs(Mtar.At(m.Root, m.Frames).Z - Mtar.At(m.Root, 0).Z) * Puppet.Unit / m.Frames * Rate : 0;
    public bool Moves => motions is { Count: > 0 } && _parts.Count > 0 && _parts[0].Model.Skin.Count > 0;

    // heads, eyes and shoes that stand for each other: only one of a row is shown
    static readonly uint[] Rows = [0x777614, 0x5B80F2, 0x9DE57D, 0x761976, 0x799614];
    static readonly HashSet<uint> Off = [0xACFB35, 0x1EB612];

    static int[] Shown(Mdp m, int look)
    {
        var names = m.Meshes.Select(x => x.Name & 0xFFFFFF).ToHashSet(); var hide = new HashSet<uint>(Off.Where(n => names.Contains(n) && (n == 0xACFB35 ? names.Contains(0x307DA4) : names.Contains(0xD6C286))));
        foreach (uint r in Rows) { int n = Enumerable.Range(0, 3).Count(k => names.Contains(r + (uint)k)); if (n < 2) continue; int take = look % n; for (int k = 0; k < 3; k++) if (k != take) hide.Add(r + (uint)k); }
        // of open and shut eyes the open ones use one picture more
        int Pics(uint n) => Enumerable.Range(0, m.Faces.Count).Where(t => (m.Meshes[m.MeshOf[t]].Name & 0xFFFFFF) == n).Select(t => m.Faces.Tex[t]).Distinct().Count();
        void Shut(uint a, uint b) { if (names.Contains(a) && names.Contains(b)) hide.Add(Pics(a) >= Pics(b) ? b : a); } for (uint k = 0; k < 3; k++) Shut(0x5B80F2 + k, 0x9DE57D + k); Shut(0x4F2776, 0x2C56DD);
        return [.. Enumerable.Range(0, m.Faces.Count).Where(t => m.Faces.Tex[t] != 0 && !hide.Contains(m.Meshes[m.MeshOf[t]].Name & 0xFFFFFF))];
    }

    public void Add(Mdp m, IReadOnlyDictionary<uint, byte[]> pictures, int look, uint joint = 0, Matrix4x4? hold = null, bool stay = false)
    {
        var l = Shown(m, look); int from = Faces.Count; foreach (int t in l) Faces.AddFrom(m.Faces, t); _parts.Add(new(m, from, l, joint, hold ?? Matrix4x4.Identity, stay));
        if (pictures.TryGetValue(m.NameHash, out var b)) foreach (var (c, p) in Txp.Read(b)) Pictures.TryAdd(c, p);
    }

    public Actor Make() { var a = new Actor(this); foreach (var p in _parts) a.Add(p.Joint == 0 && !p.Stay && p.Model.Skin.Count > 0 && p.Model.Bones.Count > 1 ? new Puppet(p.Model, motions) : null); return a; }

    /// <summary>One man of this kind: he has corners of his own.</summary>
    public sealed class Actor
    {
        readonly Figure _f; readonly List<Puppet?> _p = []; public Figure Figure => _f; public readonly Vector3[] P, N; (int m, float t) _now = (-1, 0);
        internal Actor(Figure f) { _f = f; P = [.. f.Faces.P.AsSpan(0, 3 * f.Faces.Count)]; N = [.. f.Faces.N.AsSpan(0, 3 * f.Faces.Count)]; }
        internal void Add(Puppet? p) => _p.Add(p);

        /// <summary>A camera: its foot stays on the wall, its head turns and looks down, in degrees.</summary>
        public bool Head(double turn, double down)
        {
            if (_p.Count == 0 || _p[0] is not { } body || _now == (-2 - (int)Math.Round(down * 10), (float)turn)) return false; _now = (-2 - (int)Math.Round(down * 10), (float)turn);
            body.Pose(null, 0, Quaternion.CreateFromAxisAngle(Vector3.UnitY, (float)(turn * Math.PI / 180)) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, (float)(down * Math.PI / 180))); int at = 0; foreach (int t in _f._parts[0].Tris) for (int c = 0; c < 3; c++, at++) { P[at] = body.P[3 * t + c]; N[at] = body.N[3 * t + c]; } return true;
        }

        /// <summary>True when the corners changed. The way that a motion goes is taken out: whoever draws moves the man.</summary>
        public bool Pose(int motion, float frame)
        {
            if (_p.Count == 0 || _p[0] is not { } body || _now == (motion, frame)) return false; _now = (motion, frame); body.Pose(_f.Motion(motion), frame, null, _f.Over(motion));
            for (int k = 0; k < _p.Count; k++)
            {
                var part = _f._parts[k]; int at = 3 * part.From;
                if (_p[k] is { } u) { if (k > 0) u.Pose(_f.Motion(motion), frame, null, _f.Over(motion)); foreach (int t in part.Tris) for (int c = 0; c < 3; c++, at++) { P[at] = u.P[3 * t + c]; N[at] = u.N[3 * t + c]; } }
                else if (part.Joint != 0 && body.Joint(part.Joint) is { } j) { var m = part.Hold * Matrix4x4.CreateFromQuaternion(j.turn) * Matrix4x4.CreateTranslation(j.at); var f = part.Model.Faces; foreach (int t in part.Tris) for (int c = 0; c < 3; c++, at++) { P[at] = Vector3.Transform(f.P[3 * t + c], m); N[at] = Vector3.TransformNormal(f.N[3 * t + c], m); } }
            }
            return true;
        }
    }
}

/// <summary>Where somebody is on his route after a time. The game finds its own way between the stops, here it is the straight line.</summary>
public static class Patrol
{
    /// <summary>Gone: length of the way since the start of this leg.</summary>
    public readonly record struct Spot(V3 At, double Way, bool Walks, bool Steep, double Gone, int Stop);
    /// <summary>Speeds as measured in the game: on flat ground, on stairs and slopes.</summary>
    public const double Flat = 1198, Stairs = 468; const double Turning = 240;

    static double Face(V3 v) => Math.Atan2(v.X, v.Z) * 180 / Math.PI;
    static double Long(V3 v) => Math.Sqrt(v.X * v.X + v.Z * v.Z);
    static bool Steep(V3 v) => Math.Abs(v.Y) > .15 * Long(v);
    static double Go(V3 v) => Long(v) / (Steep(v) ? Stairs : Flat);
    static double Stay(ColStop s) => Math.Max(0, (int)s.Time) / 60.0;

    /// <summary>Seconds of one round.</summary>
    public static double Round(ColRoute r) { double t = 0; int n = r.Stops.Count; for (int i = 0; i < n; i++) t += Stay(r.Stops[i]) + Go(r.Stops[(i + 1) % n].Pos - r.Stops[i].Pos); return t; }

    public static Spot At(ColRoute r, double seconds)
    {
        int n = r.Stops.Count; if (n == 0) return default; double all = Round(r), t = all > 0 ? seconds % all : 0;
        for (int i = 0; i < n; i++)
        {
            var s = r.Stops[i]; var way = r.Stops[(i + 1) % n].Pos - s.Pos; double look = Face(s.Look - s.Pos), stay = Stay(s), go = Go(way);
            if (t < stay || all <= 0) { var came = s.Pos - r.Stops[(i + n - 1) % n].Pos; return new(s.Pos, Towards(Long(came) > 1 ? Face(came) : look, look, t * Turning), false, false, 0, i); }
            t -= stay; if (t < go) return new(s.Pos + way * (t / go), Towards(stay > 0 ? look : Face(way), Face(way), t * Turning), true, Steep(way), Long(way) * t / go, i); t -= go;
        }
        return new(r.Stops[0].Pos, Face(r.Stops[0].Look - r.Stops[0].Pos), false, false, 0, 0);
    }
    static double Towards(double a, double b, double most) { double d = Item.Wrap(b - a + 180) - 180; return Item.Wrap(a + Math.Clamp(d, -most, most)); }
}
