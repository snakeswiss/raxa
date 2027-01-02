// SPDX-License-Identifier: GPL-2.0-or-later
using System.Numerics;
using Raxa.Core.Formats;

namespace Raxa.Core.Scene;

public enum Grade { Good, Info, Warning, Error }

public sealed record Finding(Grade Grade, string Text, int Item = 0, V3? Where = null);

/// <summary>Sizes of the stage files against the ones that maps in service prove.</summary>
public sealed record Budget(string Name, long Used, long Limit) { public double Share => (double)Used / Limit; }

public sealed class Report { public readonly List<Finding> Findings = []; public readonly List<Budget> Budgets = []; public Finder? Finder; public Memory? Memory; public int Errors => Findings.Count(f => f.Grade == Grade.Error); public int Warnings => Findings.Count(f => f.Grade == Grade.Warning); }

/// <summary>Everything that would go wrong in the game, as far as the files tell.</summary>
public static class Checks
{
    // a little over the fullest maps in service
    public const int MaxModel = 1_550_000, MaxGeom = 1_310_720, MaxMeshes = 600, MaxStrips = 9000, FastFaces = 2500;

    public static Report Run(MapDoc d, CancellationToken stop = default)
    {
        var r = new Report(); void Add(Grade g, string t, int item = 0, V3? at = null) => r.Findings.Add(new(g, t, item, at));
        var level = d.All<MeshObj>().Where(m => m.Role == Role.Level && m.Mesh.Count > 0).ToList(); var cols = d.All<ColObj>().Where(c => c.From >= 0).ToList(); int nf = cols.Sum(c => c.Faces.Count);
        if (level.Count == 0) Add(Grade.Error, Tr.T("The map has no level model yet.")); if (nf == 0) Add(Grade.Error, Tr.T("The map has no collision: players would fall. Make it in the Collision step.")); if (d.Base == null) Add(Grade.Warning, Tr.T("There is no base stage: the files can be made, but the game needs the script, the sounds and the program module of a stage."));
        if (d.Base is { Module: { } module } bs)
        {
            if (!Effects.CanMove(bs) && (d.Fx.Weather != null || d.Fx.Breath != null)) Add(Grade.Warning, Tr.T("This base stage cannot move things with the soldier: snow, rain and breath do not show here. Choose another base stage for them."));
            if (d.Fx.Mist != null && !Effects.CanMist(bs)) Add(Grade.Warning, Tr.T("This base stage has nothing that could show the mist. Choose another one."));
            if (!Bases.Places(Memory.GameOf(bs), module) && d.All<MeshObj>().FirstOrDefault(m => m.Role is Role.Prop or Role.Sky && m.Record < 0) is { } lost) Add(Grade.Warning, Tr.T("The program of this base stage cannot place objects or a sky: {0} does not show. Choose another base stage.", lost.Name), lost.Id);
        }
        if (d.Mission is { Kind: Mission.Rescue } rescue && rescue.Gears.Exists(g => g.Kind == ThingKind.Prisoner) && !d.All<ThingObj>().Any(t => t.Kind == ThingKind.Prisoner)) Add(Grade.Warning, Tr.T("Nobody can be freed: the mission is a rescue, but the prisoner has no place on the map. Place him in the Mission step."));
        // pictures
        var used = new Dictionary<uint, int>(); foreach (var m in level) for (int t = 0; t < m.Mesh.Count; t++) used.TryAdd(m.Mesh.Tex[t], m.Id); foreach (var (c, id) in used) { if (!d.Textures.TryGetValue(c, out var e)) Add(Grade.Warning, Tr.T("Picture {0} is missing: these faces stay plain in the game.", c.ToString("x6")), id); else if (Math.Max(e.Pic.W, e.Pic.H) > 256) Add(Grade.Info, Tr.T("Picture {0} is {1} x {2}: 128 is enough on a PSP and saves memory.", e.Name, e.Pic.W, e.Pic.H), id); }
        stop.ThrowIfCancellationRequested();
        // where players get to
        if (nf > 0)
        {
            var f = r.Finder = new Finder(d, stop); var hold = Solid.Of(cols.SelectMany(c => c.Faces), Surface.Holds); var col = new List<(float y, int tri)>(); int cut = 0;
            if (d.Mission is { } mi) Solo(d, mi, f, hold, col, Add);
            else foreach (var p in d.All<PlaceObj>())
            {
                if (!PlaceNames.Find(p.P.Name, out int l, out _)) continue; var n = PlaceNames.Lists[l].list; if (n is "CAMERA" or "TARGET") continue; var at = p.P.Pos.F; float? floor = Under(hold, col, at);
                if (floor == null || at.Y - floor > 3000) { Add(Grade.Error, Tr.T("{0}: there is no floor under it.", p.Name), p.Id, p.P.Pos); continue; } if (at.Y - floor > 1100) Add(Grade.Warning, Tr.T("{0}: it stands {1} m over the floor.", p.Name, Math.Round((at.Y - floor.Value) / 1000, 1)), p.Id, p.P.Pos);
                if (PlaceNames.IsSpawn(l)) { if (hold.Blocked(at + new Vector3(0, 300, 0), at + new Vector3(0, 1600, 0))) Add(Grade.Warning, Tr.T("{0}: something is in the way of a standing player.", p.Name), p.Id, p.P.Pos); } else if (!f.Near(at with { Y = floor.Value }, 500)) { cut++; Add(Grade.Warning, Tr.T("{0}: no player gets there.", p.Name), p.Id, p.P.Pos); }
            }
            // spawns that cannot reach the others
            var sp = d.All<PlaceObj>().Where(p => PlaceNames.Find(p.P.Name, out int l, out _) && l == 0).ToList(); if (sp.Count > 1 && d.Mission == null) { var one = MapWith(d, sp[0]); var g = new Finder(one, stop); foreach (var p in sp.Skip(1)) if (!g.Near(p.P.Pos.F with { Y = FloorUnder(hold, col, p.P.Pos.F) }, 500)) Add(Grade.Warning, Tr.T("{0}: it is cut off from {1}.", p.Name, sp[0].Name), p.Id, p.P.Pos); }
            if (nf > FastFaces) Add(Grade.Info, Tr.T("{0} collision faces. The game opens the first {1} at load, the others work but cost more time.", nf, FastFaces));
        }
        // names
        foreach (var g in d.All<CornerObj>().GroupBy(c => c.C.Id).Where(g => g.Count() > 1).Take(5)) Add(Grade.Warning, Tr.T("Two wall corners have the number {0}.", g.Key.ToString("x")), g.First().Id, g.First().Position);
        var lad = d.All<LadderObj>().ToList(); if (lad.Count > StageScript.MaxLadders) Add(Grade.Error, Tr.T("There are {0} ladders, the game takes {1}.", lad.Count, StageScript.MaxLadders)); if (lad.Count(l => l.OnMap) > StageScript.MaxMarks) Add(Grade.Warning, Tr.T("The mini map shows {0} ladders at most.", StageScript.MaxMarks));
        foreach (var l in lad) { if (l.Height < 3000) Add(Grade.Error, Tr.T("{0}: a ladder is 3 m high or more.", l.Name), l.Id, l.Base); else if (l.Height % 500 != 0) Add(Grade.Info, Tr.T("{0}: the height should be a multiple of 0.5 m.", l.Name), l.Id, l.Base); }
        foreach (var c in d.All<CatchObj>()) if (c.Length < 500) Add(Grade.Warning, Tr.T("{0}: the line is too short to hang from.", c.Name), c.Id, c.Position);
        StageScript? sc = null; if (d.Base != null) foreach (var n in d.Base.Scripts) { try { sc = new StageScript(d.Base.Files[n]); if (sc.G.ReadOnly) sc = null; } catch (Exception e) when (e is FormatException or IndexOutOfRangeException or ArgumentException) { } if (sc != null) break; }
        if (sc != null)
        {
            if (!sc.CanCatch && d.All<CatchObj>().Any()) Add(BossMake.Of(d) != null ? Grade.Warning : Grade.Error, Tr.T("The script of this stage has no railing routine: the railings and ledges cannot be saved. Use a stage of the n01kai kind as the base.")); if (!sc.CanLadder && lad.Count > 0) Add(BossMake.Of(d) != null ? Grade.Warning : Grade.Error, Tr.T("The script of this stage has no ladder routine."));
            if (d.Mission == null && !Mission.IsSolo(sc.G) && Mission.Breaks(d) && !Mission.CanBarrel(d.Base!)) Add(Grade.Error, Tr.T("Explosive barrels work online only on SOVIET PATROL BASE (n02kai, in MPO n02). On another base stage the game of the second player stops when he joins."));
            if (!Water.CanKill(sc) && d.All<ZoneObj>().FirstOrDefault(Water.IsDeadly) is { } deadly) Add(Grade.Warning, Tr.T("{0}: nobody dies in it with this base stage. Take RAVINE (n13kai) as the base.", deadly.Name), deadly.Id, deadly.Position);
        }
        stop.ThrowIfCancellationRequested();
        // sizes, from a trial build
        if (level.Count > 0)
        {
            var notes = new List<string>(); var opt = new StageIo.SaveOptions(); opt.Collision.MaxSize = int.MaxValue;
            try
            {
                var st = StageIo.Apply(d, opt, notes); var m = st.Get(st.LevelName!)!; var mb = st.Get(st.LevelName + "b"); long geom = st.GeomName is { } g ? st.Files[g].Length : 0; var md = new Mdp(m); int strips = md.Meshes.Sum(x => x.Strips);
                r.Memory = Memory.Of(d, st);
                if (r.Memory.Grade == Grade.Error) Add(Grade.Error, Tr.T("Memory: only {0} KB stay free, the game needs {1} KB in play. It would stop while loading or during the game.", r.Memory.Free / 1024, r.Memory.Wanted / 1024));
                else if (r.Memory.Grade == Grade.Warning) Add(Grade.Warning, Tr.T("Memory: {0} KB stay free, {1} KB are safe. When much happens at once the game could stop.", r.Memory.Free / 1024, r.Memory.Wanted / 1024));
                r.Budgets.Add(new(Tr.T("Memory on a PSP"), r.Memory.Used, r.Memory.Heap - r.Memory.Wanted)); r.Budgets.Add(new(Tr.T("Level model"), m.Length + (mb?.Length ?? 0), MaxModel)); r.Budgets.Add(new(Tr.T("Collision file"), geom, MaxGeom)); r.Budgets.Add(new(Tr.T("Meshes"), md.Meshes.Count, MaxMeshes)); r.Budgets.Add(new(Tr.T("Strips"), strips, MaxStrips));
                var ls = d.Lights(); int full = 0; V3 fa = default; foreach (var x in md.Meshes) { int b = ls.Load(new Box(x.Lo + x.Pos, x.Hi + x.Pos)); if (b > full) { full = b; fa = (x.Hi + x.Lo) / 2 + x.Pos; } } r.Budgets.Add(new(Tr.T("Lamps on one mesh"), full, LightSet.StockMeshBytes));
                if (full > LightSet.StockMeshBytes) Add(Grade.Error, Tr.T("Too many lamps reach one spot: the game can crash there. Shorten their reach or take some away."), 0, fa); foreach (var b in r.Budgets.Skip(1).SkipLast(1)) if (b.Share > 1) Add(b.Name == Tr.T("Collision file") ? Grade.Error : Grade.Warning, Tr.T("{0}: {1} of {2}. Maps in service stay under that, a PSP-1000 can run out of memory.", b.Name, b.Used, b.Limit));
            }
            catch (Exception e) when (e is FormatException or ArgumentException or InvalidOperationException) { Add(Grade.Error, Tr.Why(e)); }
        }
        if (r.Errors + r.Warnings == 0) Add(Grade.Good, Tr.T("Nothing is wrong. The map is ready to be exported and tried in the game.")); r.Findings.Sort((a, b) => b.Grade.CompareTo(a.Grade)); return r;
    }

    /// <summary>Highest floor under a point or just beside it.</summary>
    /// <summary>Player, soldiers and truck of a single player stage.</summary>
    static void Solo(MapDoc d, MissionInfo m, Finder f, Solid hold, List<(float y, int tri)> col, Action<Grade, string, int, V3?> add)
    {
        void Stand(string name, int id, V3 at) { var floor = Under(hold, col, at.F); if (floor == null || at.Y - floor > 3000) add(Grade.Error, Tr.T("{0}: there is no floor under it.", name), id, at); else if (at.Y - floor > 1100) add(Grade.Warning, Tr.T("{0}: it stands {1} m over the floor.", name, Math.Round((at.Y - floor.Value) / 1000, 1)), id, at); else if (hold.Blocked(at.F + new Vector3(0, 300, 0), at.F + new Vector3(0, 1600, 0))) add(Grade.Warning, Tr.T("{0}: something is in the way of a standing player.", name), id, at); }
        foreach (var p in d.All<PlaceObj>()) if (p.P.Name == m.Start && m.Start != 0) Stand(p.Name, p.Id, p.P.Pos); foreach (var t in d.All<ThingObj>()) if (t.Kind == ThingKind.Start) Stand(t.Name, t.Id, t.Pos);
        var men = d.All<GuardObj>().ToList(); if (men.Count == 0) add(Grade.Info, Tr.T("There are no soldiers on the map."), 0, null); if (men.Count > Mission.MaxSoldiers) add(Grade.Error, Tr.T("There are {0} soldiers, the game takes {1}.", men.Count, Mission.MaxSoldiers), 0, null);
        int game = Memory.GameOf(d.Base) is > 0 and var gm ? gm : 2; var (bodies, arms) = m.Own && d.Base != null ? Arsenal.Short(d.Base, game, men) : ([], []); int kinds = men.Select(g => Arms.Item(g.Weapon)).Where(i => i > 0).Distinct().Count();
        if (m.Own && kinds > Arsenal.Most - 4) add(Grade.Warning, Tr.T("The soldiers have {0} different weapons. With those of the player there is room for {1}: some hands would stay empty.", kinds, Arsenal.Most - 4), 0, null);
        foreach (var g in men)
        {
            if (bodies.Contains(Troops.Model(game, g.Unit))) add(Grade.Error, Tr.T("{0}: the base stage does not have his model and no game disc is there to take it from. The game would stop.", g.Name), g.Id, g.At); else if (arms.Contains(g.Weapon)) add(Grade.Warning, Tr.T("{0}: the stage has no motions for his weapon and no game disc is there to take them from. He would stand with his arms out.", g.Name), g.Id, g.At); else if (m.Own && !Arsenal.Allowed(game, g.Unit).Contains(g.Weapon)) add(Grade.Warning, Tr.T("{0}: the game never gives this weapon to this soldier. Try it in the game.", g.Name), g.Id, g.At);
            var r = d.All<RouteObj>().FirstOrDefault(x => x.R.Name == g.Route); if (r == null || r.R.Stops.Count == 0) { if (!g.Hidden) add(Grade.Error, Tr.T("{0}: he has no route. He needs one stop at least.", g.Name), g.Id, g.At); continue; }
            int n = 0; foreach (var s in r.R.Stops) { n++; var floor = Under(hold, col, s.Pos.F); if (floor == null || s.Pos.Y - floor > 1500) { add(Grade.Error, Tr.T("{0}, stop {1}: there is no floor under it.", r.Name, n), r.Id, s.Pos); break; } }
        }
        foreach (var t in d.All<ThingObj>().Where(t => t.Kind == ThingKind.Truck && !t.Hidden)) { var floor = Under(hold, col, t.Pos.F); if (floor == null) add(Grade.Error, Tr.T("{0}: there is no floor under it.", t.Name), t.Id, t.Pos); else if (!Around(f, t.Pos.F with { Y = floor.Value })) add(Grade.Warning, Tr.T("{0}: no player gets there.", t.Name), t.Id, t.Pos); }
    }
    static bool Around(Finder f, Vector3 p) { for (int i = -8; i <= 8; i++) for (int j = -8; j <= 8; j++) if (f.Near(p + new Vector3(i * 500, 0, j * 500), 500)) return true; return false; }

    static float? Under(Solid s, List<(float y, int tri)> col, Vector3 p)
    {
        foreach (var (x, z) in new[] { (.3f, .3f), (90f, 0f), (-90f, 0f), (0f, 90f), (0f, -90f) }) { s.Column(p.X + x, p.Z + z, col); foreach (var (y, t) in col) if (s.N[t].Y > .5f && y < p.Y + 500) return y; }
        return null;
    }
    static float FloorUnder(Solid s, List<(float y, int tri)> col, Vector3 p) => Under(s, col, p) ?? p.Y;
    static MapDoc MapWith(MapDoc d, PlaceObj p) { var m = new MapDoc { Items = [.. d.Items.Where(i => i is ColObj or LadderObj), p] }; return m; }
}
