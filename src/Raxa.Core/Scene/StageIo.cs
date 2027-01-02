// SPDX-License-Identifier: GPL-2.0-or-later
using System.Numerics;
using Raxa.Core.Formats;

namespace Raxa.Core.Scene;

/// <summary>Stage folder to document and back.</summary>
public static class StageIo
{
    const string LevelKey = "Level", ColKey = "Collision";

    /// <summary>A dome round the map, not a gate or a far hill that is drawn the same way.</summary>
    static bool IsSky(string name, Soup s) { if (name.Contains("sky", StringComparison.OrdinalIgnoreCase)) return true; var b = s.Bounds().Size; return b.X > 60000 && b.Z > 60000 && b.Y > 15000; }
    public static MapDoc Open(string dir, List<string> notes) => Load(Stage.Open(dir), notes);

    public static MapDoc Load(Stage st, List<string> notes)
    {
        var d = new MapDoc { Base = st, Title = st.Name }; bool Try(string what, Action a) { try { a(); return true; } catch (Exception e) when (e is FormatException or ArgumentException or IndexOutOfRangeException or InvalidDataException or OverflowException) { notes.Add($"{what}: {Tr.Why(e)}"); return false; } }
        foreach (var (n, b) in st.All()) if (n.EndsWith(".txp")) Try(n, () => { foreach (var (c, p) in Txp.Read(b)) d.Textures.TryAdd(c, new TexEntry { Code = c, Pic = p, Name = c.ToString("x6"), File = n, Colors = Colours(p) }); });
        if (st.LevelName is { } lv) Try(lv, () => { var m = new Mdp(st.Get(lv)!); d.Load(new MeshObj { Name = LevelKey, Mesh = m.Faces, Role = Role.Level, Original = true, Collide = ColMode.None, Model = lv[..^4] }); });
        if (st.LightName is { } lt) Try(lt, () => { var s = LightSet.Read(st.Get(lt)!); d.Sun = new LightSet { SunDir = s.SunDir, Sun = s.Sun, Ambient = s.Ambient }; int k = 0; foreach (var l in s.Lights) d.Load(new LightObj { L = l, Name = $"{l.Kind} {++k}" }); });
        StageScript? sc = null; foreach (var n in st.Scripts) if (Try(n, () => { var x = new StageScript(st.Files[n]); if (x.G.ReadOnly) throw new MapError("only a part of this script can be read"); sc = x; })) break;
        if (sc != null)
        {
            Try("look", () => d.Look = sc.ReadLook()); int r = -1; var models = st.All().Where(f => f.name.EndsWith(".mdp")).GroupBy(f => Hash.Str24(f.name[..^4])).ToDictionary(g => g.Key, g => g.First()); var cache = new Dictionary<uint, Soup>();
            foreach (var p in sc.Props())
            {
                r++; if (!models.TryGetValue(p.Model, out var f)) { notes.Add(Tr.T("scenery: model {0} is not in the stage", p.Model.ToString("x6"))); d.Load(new MeshObj { Name = p.Model.ToString("x6"), Role = Role.Prop, Behind = p.Sky, Hidden = !p.Runs, Record = r, Pos = p.Pos, Rot = MeshObj.FromEuler(p.Rot), Scale = p.Scale, Rotor = p.Rotor, Shared = p.Shared }); continue; }
                Try(f.name, () => { if (!cache.TryGetValue(p.Model, out var s)) cache[p.Model] = s = new Mdp(f.data).Faces; d.Load(new MeshObj { Name = f.name[..^4], Mesh = s, Role = p.Sky && IsSky(f.name, s) ? Role.Sky : Role.Prop, Behind = p.Sky, Model = f.name[..^4], Hidden = !p.Runs, Record = r, Pos = p.Pos, Rot = MeshObj.FromEuler(p.Rot), Scale = p.Scale, Rotor = p.Rotor, Shared = p.Shared, Lamp = st.LightName is { } ln && Hash.Str24(ln[..^4]) == p.Lamp ? 0 : p.Lamp }); });
            }
            foreach (var (file, at) in st.LevelParts) Try(file, () => d.Load(new MeshObj { Name = file[..^4], Mesh = new Mdp(st.Get(file)!).Faces, Role = Role.Prop, Model = file[..^4], Record = -3, Locked = true, Pos = at.F }));
            foreach (var p in sc.MovingPictures()) if (models.TryGetValue(p.Model, out var f) && !Own(f.name)) Try(f.name, () => d.Load(new MeshObj { Name = f.name[..^4], Mesh = new Mdp(f.data).Faces, Role = Role.Prop, Model = f.name[..^4], Record = -2, Pos = p.Pos, Drift = new Drift { U = p.U, V = p.V } }));
            d.Fx = new Fx { Weather = Effects.HasWeather(st) ? new Weather() : null, Breath = Effects.HasBreath(st) ? new Breath() : null, Haze = Effects.ReadHaze(sc.G), Tint = Effects.ReadTint(sc.G), Mist = Effects.HasMist(st) ? new Mist() : null };
        }
        if (st.GeomName is { } gn) Try(gn, () => LoadGeom(d, new Geom(st.Files[gn]), sc)); if (sc != null && d.Mission == null) Try("things", () => Fixtures.Read(d, sc.G, st)); d.SavedRev = d.Rev; return d;
    }

    static bool Own(string file) => file.StartsWith("snow_") || file.StartsWith("breath");
    static int Colours(Picture p) { var s = new HashSet<uint>(); for (int i = 0; i < p.Rgba.Length && s.Count <= 16; i += 4) s.Add(BitConverter.ToUInt32(p.Rgba, i)); return s.Count <= 16 ? 16 : 256; }

    public static void LoadGeom(MapDoc d, Geom g, StageScript? sc)
    {
        d.Sounds = [.. g.Sounds]; if (d.Sounds.Count == 0) d.Sounds.Add(Hash.Str24("CONC_A")); var zones = g.Zones.ToList(); var lines = g.Lines.ToList(); var faces = g.Faces.ToList(); int k = 0;
        ColZone? Take(uint id) { int i = zones.FindIndex(z => (z.Id & 0xFFFFFF) == id); if (i < 0) return null; var z = zones[i]; zones.RemoveAt(i); return z; }
        var items = new List<Item>();
        if (sc != null)
        {
            var done = new HashSet<uint>();
            foreach (var h in sc.Catches())
            {
                var l = lines.Find(x => (x.Id & 0xFFFFFF) == h.Line); if (l == null || l.Points.Count < 2 || !done.Add(h.Line) || h.Kind is not (0 or 3) || !zones.Any(z => (z.Id & 0xFFFFFF) == h.Zone)) continue;
                var a = (l.Points[0].a + l.Points[0].b) / 2; var b = (l.Points[^1].a + l.Points[^1].b) / 2; var c = new CatchObj { Kind = (CatchKind)h.Kind, A = a, B = b, Zone = h.Zone, Line = h.Line, Steps = h.Steps, OldCall = (h.Kind, h.Yaw, h.Steps), Name = $"{(CatchKind)h.Kind} {++k}" }; if (c.Out.Dot(Item.Way(h.Yaw)) < .9) continue;
                lines.Remove(l); c.OldLine = l; c.OldZone = Take(h.Zone); if (c.Kind == CatchKind.Ledge) { c.Rim = faces.Where(f => (f.Mat & 0xFFFFFF) == Surface.Rim && f.V.All(p => Math.Abs((p - a).Dot(c.Out)) < 30 && p.Y > a.Y - 30 && p.Y < a.Y + 2100 && (p - a).Dot((b - a).Unit) > -30 && (p - a).Dot((b - a).Unit) < c.Length + 30)).ToList(); faces.RemoveAll(c.Rim.Contains); }
                items.Add(c);
            }
            var marks = sc.Marks(); k = 0;
            foreach (var r in sc.Ladders()) items.Add(new LadderObj { Name = $"Ladder {++k}", Base = r.Base, Height = r.Height, Turn16 = r.Yaw, Key = r.Key, FootZone = r.Foot, TopZone = r.Top, OldFoot = Take(r.Foot), OldTop = Take(r.Top), OnMap = marks.Any(m => Math.Abs(m.Foot.X - r.Base.X) < 1200 && Math.Abs(m.Foot.Z - r.Base.Z) < 1200) });
        }
        if (faces.Count > 0) d.Load(new ColObj { Name = ColKey, Faces = faces }); if (g.ObjectFaces.Count > 0) d.Load(new ColObj { Name = "Moving parts", Faces = g.ObjectFaces, Locked = true, From = -1 }); k = 0;
        foreach (var z in zones) d.Load(new ZoneObj { Z = z, Name = $"Zone {++k}" }); k = 0; foreach (var c in g.Corners) d.Load(new CornerObj { C = c, Name = $"Corner {++k}" });
        foreach (var i in items) { d.Load(i); } d.Lines = lines;
        foreach (var p in g.Places) { bool known = PlaceNames.Find(p.Name, out int l, out int n); d.Load(new PlaceObj { P = p, Name = known ? $"{PlaceNames.Lists[l].list} {n}" : p.Name.ToString("x6"), Hidden = !known }); }
        if (sc != null) Mission.Read(d, sc, g);
    }

    // ---------------------------------------------------------------- saving
    public sealed class SaveOptions { public MdpWriter.Options Level = new(); public Geom.BuildOptions Collision = new(); }

    static ColZone ZoneAround(uint id, V3 a, V3 b, V3 o)
    {
        var r = new V3(o.Z, 0, -o.X); double al = (b - a).Length / 2 + 300; var z = new ColZone { Id = id, Center = (a + b) / 2, Half = new(al, 2000, 1000) };
        if (Math.Min(Math.Abs(o.X), Math.Abs(o.Z)) < 1e-3) { if (Math.Abs(o.Z) < .5) z.Half = new(1000, 2000, al); } else z.Rot = [r, V3.Up, new(-r.Z, 0, r.X)];
        return z;
    }

    public static (ColZone zone, ColLine line, List<ColFace> rim) Dress(CatchObj c)
    {
        if (c.OldZone != null && c.OldLine != null) return (c.OldZone, c.OldLine, c.Rim);
        var o = c.Out; var a = new V3(c.A.X, c.A.Y, c.A.Z); var b = new V3(c.B.X, c.A.Y, c.B.Z); int n = Math.Max(1, (int)Math.Ceiling((b - a).Length / 7000)); var h = (b - a) / n / 3; var l = new ColLine { Id = c.Line | 0x02000000 };
        for (int i = 0; i <= n; i++) { var p = a + (b - a) * i / n; l.Points.Add((p - h, p + h)); }
        var rim = new List<ColFace>(); if (c.Kind == CatchKind.Ledge) { V3[] v = [a, b, b + new V3(0, 2000, 0), a + new V3(0, 2000, 0)]; if (V3.Newell(v).Dot(o) < 0) Array.Reverse(v); rim.Add(new ColFace { V = v, Mat = 0x12020030 }); }
        return (ZoneAround(c.Zone, a, b, o), l, rim);
    }

    public static (ColZone foot, ColZone top) Dress(LadderObj l)
    {
        var f = Item.Way(l.Yaw!.Value); var h = new V3(500, 1000, 500); return (l.OldFoot ?? new ColZone { Id = l.FootZone, Center = l.Base - f * 500 + new V3(0, 1000, 0), Half = h }, l.OldTop ?? new ColZone { Id = l.TopZone, Center = l.Base + f * 500 + new V3(0, l.Height + 1000, 0), Half = h });
    }

    /// <summary>Collision file from the items of the document.</summary>
    public static byte[] BuildGeom(MapDoc d, Geom.BuildOptions opt, Stage? on = null)
    {
        opt = opt.Copy(); on ??= d.Base; var bas = on?.GeomName is { } g ? new Geom(on.Files[g]) : Geom.Blank(d.All<PlaceObj>().Select(p => p.P)); if (opt.Grid == null && d.Cells != null) { opt.Grid = d.Cells; opt.CellsKnown = true; } if (opt.Grid == null && d.Base?.GeomName is { } own) { var src = on == d.Base ? bas : new Geom(d.Base.Files[own]); if (src.Faces.Count > 0 && src.Cells.N.Aggregate(1L, (a, b) => a * b) < 40000) { opt.Grid = src.Cells; opt.CellsKnown = src != bas; } }
        var faces = d.All<ColObj>().Where(c => c.From >= 0).SelectMany(c => c.Faces).ToList(); var zones = d.All<ZoneObj>().Select(z => z.Z).ToList(); var lines = d.Lines.ToList();
        foreach (var c in d.All<CatchObj>()) { var (z, l, rim) = Dress(c); zones.Add(z); lines.Add(l); faces.AddRange(rim); }
        foreach (var l in d.All<LadderObj>()) { var (f, t) = Dress(l); zones.Add(f); zones.Add(t); }
        if (d.Fx.Breath != null && d.Fx.BreathNew) { zones.RemoveAll(z => (z.Id & 0xFFFFFF) == Effects.BreathZone); zones.AddRange(Effects.BreathZones(new Finder(d).Reach, bas.GridFor(faces, opt))); }
        static bool Air(ColZone z) => (z.Id & 0xFFFFFF) == Effects.AirZone; bool air = d.Fx.Mist != null || d.Fx.Tint != null && d.Mission == null; if (d.Fx.MistNew || d.Fx.TintNew || on != d.Base && air && !zones.Exists(Air)) { zones.RemoveAll(Air); if (air) zones.AddRange(Effects.AirZones(new Finder(d).Reach, bas.GridFor(faces, opt))); }
        static bool Sky(ColZone z) => (z.Id & 0xFFFFFF) is var i && (i == Effects.FallZone || i == Effects.RoofZone); if (d.Fx.WeatherNew || on != d.Base && d.Fx.Weather != null && !zones.Exists(Sky)) { zones.RemoveAll(Sky); if (d.Fx.Weather != null) zones.AddRange(Effects.WeatherZones(new Finder(d).Reach, bas.GridFor(faces, opt), d.LevelSoup())); }
        if (d.All<RouteObj>().Any()) opt.Paths = d.All<RouteObj>().Select(r => r.R).ToList();
        return bas.Build(faces, zones, d.All<CornerObj>().Select(c => c.C).ToList(), lines, d.Sounds, d.All<PlaceObj>().Select(p => p.P).ToList(), opt);
    }

    static List<StageScript.Hold> Holds(MapDoc d) => d.All<CatchObj>().Select(c => c.OldZone != null && c.OldCall is { } o && o.Kind == (int)c.Kind && o.Steps == c.Steps ? new StageScript.Hold(o.Kind, o.Yaw, c.Zone, c.Line, o.Steps) : new StageScript.Hold((int)c.Kind, (int)Math.Round(c.Yaw!.Value) % 360, c.Zone, c.Line, c.Kind == CatchKind.Railing ? Math.Max(c.Steps, 1) : c.Steps)).ToList();

    /// <summary>For models that did not come from the game. Its own maps have edges of 6 m where people walk and up to 35 m far away.</summary>
    const float LongestEdge = 24000;

    /// <summary>Puts the map into the files of a stage (not on disk yet). target: another stage of the same or the other game, that takes over the whole map; null = the map's own stage, only what changed.</summary>
    public static Stage Apply(MapDoc d, SaveOptions opt, List<string> notes, Stage? target = null)
    {
        bool foreign = target != null, fresh = target == null && d.Base == null; var st = target?.Copy() ?? d.Base?.Copy() ?? new Stage { Name = d.Title }; var dirty = fresh || foreign ? (Part)0xFF : d.Dirty; var used = new HashSet<uint>(); foreach (var m in d.All<MeshObj>()) if (m.Role == Role.Level) for (int t = 0; t < m.Mesh.Count; t++) used.Add(m.Mesh.Tex[t]);
        string level = st.LevelName ?? "level_ground01.mdp"; uint nameHash = st.Get(level) is { } old ? new Mdp(old).NameHash : Hash.Str24("level_ground01"); bool model = (dirty & Part.Model) != 0;
        if (model) { var s = new Soup(); foreach (var m in d.All<MeshObj>().Where(m => m.Role == Role.Level)) s.AddAll(m.Original ? m.World() : m.World().CutLong(LongestEdge)); if (s.Count == 0) throw new MapError("the map has no level model yet"); var r = MdpWriter.Write(s, nameHash, opt.Level); st.Put(level, r.Mdp); st.Put(level + "b", r.Mdpb); notes.Add(level + ": " + Tr.T("{0} faces, {1} meshes, {2} strips, {3} bytes", s.Count, r.Meshes, r.Strips, r.Mdp.Length + r.Mdpb.Length)); }
        if (model || (dirty & Part.Textures) != 0)
        {
            string own = d.Base?.TexturesOf(d.Base.LevelName is { } bl && d.Base.Get(bl) is { } bm ? new Mdp(bm).NameHash : 0) ?? "", home = st.TexturesOf(nameHash) ?? "level_ground01.txp"; string? At(TexEntry t) => foreign && t.File == own ? home : foreign ? null : t.File;
            var files = d.Textures.Values.Where(t => t.Changed && At(t) != null).Select(t => At(t)!).ToHashSet(); var have = d.Textures.Values.Where(t => At(t) == home).Select(t => t.Code).ToHashSet(); if (fresh || foreign || used.Any(u => d.Textures.ContainsKey(u) && !have.Contains(u))) files.Add(home);
            // pictures that other models or the script use stay
            var others = new HashSet<uint>(); if (!foreign) { foreach (var (n, b) in st.All()) if (n.EndsWith(".mdp") && n != level && Mdp.Is(b)) foreach (uint c in new Mdp(b).Pictures) others.Add(c); foreach (var n in st.Scripts) try { others.UnionWith(new StageScript(st.Files[n]).AllNames()); } catch (FormatException) { } }
            else foreach (var m in d.All<MeshObj>().Where(m => m.Role is Role.Prop or Role.Sky)) others.UnionWith(m.Mesh.Tex.Take(m.Mesh.Count));
            foreach (var f in files)
            {
                var l = d.Textures.Values.Where(t => f == home ? used.Contains(t.Code) || At(t) == home && (!model || others.Contains(t.Code)) : At(t) == f).OrderBy(t => t.Code).ToList(); if (l.Count == 0) continue;
                var data = Txp.Write(l.ConvertAll(Fit)); st.Put(f, data); notes.Add(f + ": " + Tr.T("{0} pictures, {1} bytes", l.Count, data.Length));
            }
        }
        if ((dirty & Part.Light) != 0) { string n = st.LightName ?? "level_d.lt2"; var b = d.Lights().Write(); st.Put(n, b); if (foreign) foreach (var other in st.All().Select(f => f.name).Where(f => f.EndsWith(".lt2") && f != n && !f.Contains("sky")).ToList()) st.Put(other, b); notes.Add(n + ": " + Tr.T("{0} lights, {1} bytes", d.All<LightObj>().Count(), b.Length)); }
        if ((dirty & Part.Collision) != 0 || d.Fx.BreathNew || d.Fx.WeatherNew || d.Fx.MistNew || d.Fx.TintNew) { string n = st.GeomName ?? "n01kai.geom"; var b = BuildGeom(d, opt.Collision, foreign ? target : d.Base); st.Put(n, b); notes.Add(n + ": " + opt.Collision.Log[^1]); if (d.Mission != null && (dirty & Part.Collision) != 0) PathNet.Write(d, st, notes); }
        else if ((dirty & Part.Places) != 0 && st.GeomName is { } g) { st.Put(g, new Geom(st.Files[g]).WithPlaces(d.All<PlaceObj>().Select(p => p.P).ToList(), d.All<RouteObj>().Any() ? d.All<RouteObj>().Select(r => r.R).ToList() : null)); notes.Add(g + ": " + Tr.T("places moved")); }
        // models that the scripts place
        var props = d.All<MeshObj>().Where(m => m.Role is Role.Prop or Role.Sky && m.Model != null).ToList();
        if (foreign && d.Base != null) { foreach (var m in props.Select(m => m.Model!).Distinct()) st.Take(d.Base, m); st.Drop(level[..^4] + ".eft"); if (d.Base.LevelName is { } bn && d.Base.Get(bn[..^4] + ".eft") is { } eft) st.Put(level[..^4] + ".eft", eft); }
        foreach (var m in props.Where(m => m.Mesh.Count > 0 && (!st.Has(m.Model + ".mdp") || foreign && d.Base?.Has(m.Model + ".mdp") != true && m.Model + ".mdp" != level)).GroupBy(m => m.Model).Select(x => x.First()))
        {
            var s = m.Mesh; if (m.Shared || m.Role == Role.Sky) { s = s.Clone(); if (m.Glow == null) s.C ??= Enumerable.Repeat(Vector3.One, s.P.Length).ToArray(); for (int t = 0; t < s.Count; t++) s.Mode[t] |= (m.Role == Role.Sky ? Draw.Clear : 0) | (m.Glow == null ? Draw.Unlit : 0); }
            var r = MdpWriter.Write(s, Hash.Str24(m.Model!)); st.Put(m.Model + ".mdp", r.Mdp); st.Put(m.Model + ".mdpb", r.Mdpb); var codes = Enumerable.Range(0, m.Mesh.Count).Select(t => m.Mesh.Tex[t]).Distinct().Where(d.Textures.ContainsKey).ToList(); if (codes.Count > 0) st.Put(m.Model + ".txp", Txp.Write(codes.ConvertAll(c => Fit(d.Textures[c])))); notes.Add(m.Model + ".mdp: " + Tr.T("{0} faces", m.Mesh.Count));
        }
        foreach (var m in props) if (m.Glow is { } glow) st.Put(m.Model + ".lt2", glow); uint LampOf(MeshObj m) => m.Glow != null ? Hash.Str24(m.Model!) : Lamp(m.Lamp);
        uint Lamp(uint h) { if (h == 0) return 0; if (foreign && d.Base?.All().FirstOrDefault(f => f.name.EndsWith(".lt2") && Hash.Str24(f.name[..^4]) == h) is { data: { } b } own && own.name != st.LightName) st.Put(own.name, b); return st.All().Any(f => f.name.EndsWith(".lt2") && Hash.Str24(f.name[..^4]) == h) ? h : 0; }
        bool fx = d.Fx.HazeNew || foreign || d.Fx.TintNew || d.Fx.MistNew || d.Fx.WeatherNew || d.Fx.BreathNew || d.Fx.MapNew || d.Fx.Commands.Length > 0 || foreign && (d.Fx.Weather != null || d.Fx.Breath != null);
        if (!fresh && ((dirty & (Part.Script | Part.Look)) != 0 || d.Texts.Count > 0 || fx))
        {
            var list = new List<(string name, StageScript s)>(); var placed = new HashSet<uint>();
            foreach (var n in st.Scripts)
            {
                StageScript s; try { s = new StageScript(st.Files[n]); if (s.G.ReadOnly) throw new MapError("only a part of this script can be read"); } catch (FormatException e) { notes.Add(n + ": " + Tr.Why(e)); continue; }
                if (d.Texts.TryGetValue(n, out var text) && !foreign) { Gcl.Apply(s.G, text); s = new StageScript(s.G.Write()); }
                if ((dirty & Part.Script) != 0)
                {
                    foreach (var p in s.Props()) placed.Add(p.Model);
                    s.SetProps(props.Where(m => m.Drift == null && (foreign || m.Record is not (-3 or Fixtures.Mark))).Select(m => (foreign ? -1 : m.Record == -2 ? -1 : m.Record, new StageScript.Placed(Hash.Str24(m.Model!), m.Role == Role.Sky || m.Behind, m.Pos, Snap(MeshObj.Euler(m.Rot)), m.Scale, m.Rotor, m.Shared) { Lamp = LampOf(m) })).ToList(), st.LightName is { } ln ? Hash.Str24(ln[..^4]) : 0, foreign ? [] : d.All<MeshObj>().Where(m => m.Model == null && m.Record >= 0).Select(m => m.Record).ToHashSet());
                    s.SetMovingPictures(props.Where(m => m.Drift != null).Select(m => new StageScript.MovingPicture(Hash.Str24(m.Model!), m.Pos, m.Drift!.U, m.Drift.V)).ToList(), h => FallCodes.Contains(h));
                    Part2(d, s, n, foreign, notes); if (d.Mission == null && (!foreign || !Mission.IsSolo(s.G))) Fixtures.Write(d, s.G, foreign || d.Fx.Bare); if (!foreign) Mission.Write(d, s.G, notes);
                }
                if ((dirty & Part.Look) != 0) s.WriteLook(s.ReadLook(), d.Look); list.Add((n, s));
            }
            if (!foreign && d.Mission is { Own: true } && Memory.GameOf(st) is var game and > 0) { var men = d.All<GuardObj>().ToList(); Arsenal.Undress(st, game, men.ConvertAll(o => o.Unit), h => list.Exists(l => l.s.Names(h)), notes); Arsenal.Dress(st, game, men.Select(o => o.Unit), notes); var all = list.ConvertAll(l => l.s.G); if (men.Exists(o => o.Star != null)) { Stars.Kit(st, d.Mission.Kit, notes); Stars.Dress(d, st, all, notes); } Arsenal.Fill(st, game, [.. men.Select(o => o.Weapon), .. men.Exists(o => o.Star is { Body.Length: > 0 } && o.Weapon == Stars.Pistol) ? new[] { 18 } : []], notes); Voices.Fit(st, all, game, [.. all.SelectMany(Mission.TypesOf).Distinct()], false, notes); }
            var gs = list.ConvertAll(l => (l.name, l.s.G)); if (d.Fx.WeatherNew || foreign && d.Fx.Weather != null) Effects.SetWeather(st, d, d.Fx.Weather, gs); if (d.Fx.HazeNew || foreign) foreach (var (_, x) in gs) Effects.SetHaze(x, d.Fx.Haze); if (d.Fx.TintNew || foreign && d.Fx.Tint != null) foreach (var (_, x) in gs) Effects.SetTint(x, d.Fx.Tint); if (d.Fx.MistNew || foreign && d.Fx.Mist != null) Effects.SetMist(st, d.Fx.Mist, gs, () => new Finder(d).Reach); if (d.Fx.BreathNew || foreign && d.Fx.Breath != null) Effects.SetBreath(st, d.Fx.Breath, gs);
            if (d.Fx.MapNew && d.Fx.Map != null && MiniMap.Keys(st).Count > 0) { var keys = MiniMap.Keys(st); var plan = d.Fx.Map; if (plan.Storeys.Exists(x => !keys.Contains(x.Key))) { var l = plan.Storeys.Where(x => keys.Contains(x.Key)).ToList(); if (l.Count == 0) l = [new(keys[0], -100000)]; plan = plan with { Storeys = l }; } var mm = MiniMap.Make(d, plan, new Finder(d).Reach); mm.Put(st, gs.Select(x => x.G)); notes.Add(Tr.T("mini map: {0} x {1}, {2} storeys", mm.W, mm.H, mm.Storeys.Count)); }
            if (d.Fx.Commands.Trim().Length > 0) foreach (var (_, x) in gs) Effects.AddText(x, d.Fx.Commands);
            if (d.Mission == null && Mission.Breaks(d) && gs.Count > 0 && !Mission.IsSolo(gs[0].G)) Mission.LinkBarrels(st);
            if (!foreign && Memory.GameOf(st) is var disc and > 0 && list.Exists(l => l.s.Names(Mission.BarrelModel))) Arsenal.Barrels(st, disc);
            if (!foreign && Memory.GameOf(st) is var disk and > 0 && d.All<ThingObj>().Any(t => t.Kind == ThingKind.Kerotan && t.Loot.Count > 0) && !Arsenal.Kerotans(st, disk)) notes.Add(Tr.T("The Kerotan comes from your game disc: add it, or nobody sees him."));
            // models that no script names any more
            foreach (var f in st.All().Where(f => f.name.EndsWith(".mdp") && placed.Contains(Hash.Str24(f.name[..^4]))).ToList())
            {
                uint h = Hash.Str24(f.name[..^4]); if (f.name == level || list.Exists(l => l.s.Names(h))) continue; var tx = st.TexturesOf(new Mdp(f.data).NameHash); st.Drop(f.name); st.Drop(f.name + "b"); if (tx != null && !st.All().Any(q => q.name.EndsWith(".mdp") && Mdp.Is(q.data) && new Bin(q.data).U32(16) == Hash.Str24(tx[..^4]))) st.Drop(tx);
            }
            foreach (var (n, s) in list) { var b = s.G.Write(); if (!b.AsSpan().SequenceEqual(st.Files[n])) { st.Put(n, b); notes.Add(n + ": " + Tr.T("{0} bytes", b.Length)); } }
        }
        Music.Put(d, st, notes); return st;
    }
    static readonly HashSet<uint> FallCodes = [Hash.Str24("snow_a"), Hash.Str24("snow_b")];

    static Txp.Item Fit(TexEntry t)
    {
        int bpp = t.Colors > 16 ? 8 : 4; bool ok = BitOperations.IsPow2(t.Pic.W) && BitOperations.IsPow2(t.Pic.H) && t.Pic.W >= (bpp == 4 ? 32 : 16) && t.Pic.H >= 8 && Math.Max(t.Pic.W, t.Pic.H) <= 512; var (w, h) = ok ? (t.Pic.W, t.Pic.H) : Txp.Fit(t.Pic.W, t.Pic.H, Math.Clamp(Math.Max(t.Pic.W, t.Pic.H), 32, 256), bpp); var p = t.Pic.Resized(w, h); p.Tiles = t.Pic.Tiles; return new(t.Code, p, bpp);
    }

    /// <summary>Railings, ledges and ladders of one script.</summary>
    static void Part2(MapDoc d, StageScript s, string n, bool foreign, List<string> notes)
    {
        try { if (s.CanCatch || d.All<CatchObj>().Any()) { var want = Holds(d); var lines = foreign || d.Base?.GeomName is not { } gn ? [] : new Geom(d.Base.Files[gn]).Lines.Select(l => l.Id & 0xFFFFFF).ToHashSet(); var other = s.Catches().Where(h => !want.Exists(w => w.Zone == h.Zone && w.Line == h.Line) && !foreign && (d.Lines.Exists(l => (l.Id & 0xFFFFFF) == h.Line) || !lines.Contains(h.Line) || d.All<CatchObj>().Any(c => c.OldLine != null && c.Line == h.Line))); s.SetCatches([.. want, .. other], d.Base?.LightName is { } light ? Hash.Str24(light[..^4]) : 0); } } catch (MapError e) when (foreign || d.Mission != null) { notes.Add(n + ": " + e.Message); }
        try { var lad = d.All<LadderObj>().ToList(); if (s.CanLadder || lad.Count > 0) s.SetLadders(lad.Select(l => new StageScript.Rung(l.Key, l.FootZone, l.TopZone, l.Base, l.Height, l.Turn16)).ToList(), foreign || d.Fx.MapNew || lad.Any(l => l.OldFoot == null) || lad.Count == 0 ? lad.Where(l => l.OnMap).Take(StageScript.MaxMarks).Select(l => new StageScript.MarkAt(l.Base, l.Height)).ToList() : null); } catch (MapError e) when (foreign || d.Mission != null) { notes.Add(n + ": " + e.Message); }
    }

    static Vector3 Snap(Vector3 v) { float F(float x) { x = MathF.Round(x); return x < 0 ? x + 360 : x; } return new(F(v.X), F(v.Y), F(v.Z)); }

    /// <summary>Saves into a folder; the document then stands on the new files.</summary>
    public static List<string> Save(MapDoc d, string dir, SaveOptions? opt = null)
    {
        var notes = new List<string>(); var st = Apply(d, opt ?? new(), notes); var files = st.Save(dir); foreach (var f in files) notes.Add(Tr.T("written: {0}", f));
        return notes;
    }

    /// <summary>A new map on the files of a stage: everything that belongs to the old map is taken out, places, sounds and script stay.</summary>
    public static MapDoc NewFrom(Stage st, string title, List<string> notes)
    {
        var d = Load(st, notes); d.Begin("new"); d.Title = title; foreach (var i in d.Items.ToList()) if (i is MeshObj { Role: Role.Level } or ColObj or ZoneObj or CornerObj or CatchObj or LadderObj or LightObj || i is MeshObj { Role: Role.Prop }) d.Remove(i.Id);
        d.Lines = []; d.Sun = new LightSet(); if (d.Mission != null) Mission.Strip(d); d.Fx = new Fx { HazeNew = true, Bare = d.Mission == null, WeatherNew = d.Fx.Weather != null, BreathNew = d.Fx.Breath != null }; d.Dirty |= Part.Model | Part.Collision | Part.Light | Part.Script; d.ClearHistory(); return d;
    }

    /// <summary>A map without a base stage: standard places in a ring, nothing else.</summary>
    public static MapDoc Empty(string title)
    {
        var d = new MapDoc { Title = title };
        for (int l = 0; l < PlaceNames.Lists.Length; l++) for (int k = 1; k <= PlaceNames.Lists[l].count; k++) { var (n, _, c, t) = PlaceNames.Lists[l]; double a = 360.0 * (k - 1) / c + 13 * l, r = PlaceNames.IsSpawn(l) ? 6000 : 4000; d.Load(new PlaceObj { Name = $"{n} {k}", P = new ColPlace { Name = PlaceNames.Code(l, k), Pos = Item.Way(a) * r, Yaw = (int)(Item.Wrap(a + 180) / 360 * 65536) & 0xFFFF } }); }
        d.SavedRev = d.Rev; return d;
    }
}
