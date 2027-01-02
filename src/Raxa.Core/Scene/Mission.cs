// SPDX-License-Identifier: GPL-2.0-or-later
using System.Numerics;
using Raxa.Core.Formats;

namespace Raxa.Core.Scene;

/// <summary>Route of a soldier (single player stages).</summary>
public sealed class RouteObj : Item
{
    public ColRoute R = new();
    /// <summary>Chosen stop, -1 = the whole route.</summary>
    public int At = -1;
    public override Part Part => Part.Places;
    public override V3 Position
    {
        get => At >= 0 && At < R.Stops.Count ? R.Stops[At].Pos : R.Stops.Count > 0 ? R.Stops[0].Pos : V3.Zero;
        set { var d = value - Position; for (int i = 0; i < R.Stops.Count; i++) if (At < 0 || At == i) R.Stops[i] = R.Stops[i] with { Pos = R.Stops[i].Pos + d, Look = R.Stops[i].Look + d }; }
    }
    public override void Turn(V3 pivot, double deg)
    {
        for (int i = 0; i < R.Stops.Count; i++) if (At < 0 || At == i) { var s = R.Stops[i]; var c = At == i ? s.Pos : pivot; R.Stops[i] = s with { Pos = c + Spin(s.Pos - c, deg), Look = c + Spin(s.Look - c, deg), Turn = (short)(s.Turn + deg / 360 * 65536) }; }
    }
    public override Item Copy() { var c = (RouteObj)MemberwiseClone(); c.R = R.Clone(); return c; }
    public override Box Bounds() { var b = Box.Empty; if (At >= 0 && At < R.Stops.Count) { b.Add(R.Stops[At].Pos); } else foreach (var s in R.Stops) b.Add(s.Pos); if (b.IsEmpty) b.Add(V3.Zero); b.Hi += new V3(0, 1700, 0); return b; }
}

/// <summary>A soldier the script puts on a route.</summary>
public sealed class GuardObj : Item
{
    /// <summary>Name word and number in the script.</summary>
    public uint Word; public int No;
    /// <summary>Unit, body and weapon as the numbers of the game's own routine.</summary>
    public int Unit, Type, Weapon;
    /// <summary>Which head of his model he shows; the scripts draw one of three.</summary>
    public int Look;
    public uint Route; public int Start;
    /// <summary>He is the boss of the stage.</summary>
    public Star? Star;
    public V3 At; public double Way;
    public override Part Part => Part.Script;
    public override V3 Position { get => At; set => At = value; }
    public override double? Yaw { get => Way; set => Way = value ?? 0; }
    public override Box Bounds() => new(At - new V3(300, 0, 300), At + new V3(300, 1800, 300));
}

public enum ThingKind { Start, Truck, Door, Crate, Pickup, Actor, Solid, Marker, Other, Goal, Mine, Claymore, Camera, GunCamera, Dog, Boss, Barrel, Loot, Kerotan, Prisoner }

/// <summary>Something the script makes at a place: truck, door, item ...</summary>
public sealed class ThingObj : Item
{
    public ThingKind Kind;
    /// <summary>Keys of the statements that make it, see <see cref="Mission.Keys"/>.</summary>
    public List<string> Runs = [];
    /// <summary>Model or thing word.</summary>
    public uint Word; public string Info = "";
    public V3 Pos; public double Way;
    /// <summary>Cameras: how far they turn to the left and to the right, in degrees.</summary>
    public double Left, Right;
    /// <summary>Place and turn in the script as it was read.</summary>
    public V3 From; public double FromWay;
    /// <summary>The place stands as a number in the script, so it can be moved.</summary>
    public bool Free, Turns;
    /// <summary>Named place or route it stands on, 0 = none, and its number among its kind.</summary>
    public uint Seat; public bool OnRoute; public int No;
    /// <summary>Bosses: the route they walk, and the field x0 z0 x1 z1 that one of them keeps to, with what the script had.</summary>
    public uint Round; public double[]? Field, OldField;
    /// <summary>Own items and Kerotans: numbers of what it can be, see <see cref="Goods"/>.</summary>
    public List<int> Loot = [];
    public override Part Part => Part.Script;
    public override V3 Position { get => Pos; set { if (Free) Move(value - Pos); } }
    public override double? Yaw { get => Turns ? Way : null; set { if (Turns) Way = Wrap(value ?? 0); } }
    public override void Move(V3 d) { if (!Free) return; Pos += d; if (Field is { } f) Field = [f[0] + d.X, f[1] + d.Z, f[2] + d.X, f[3] + d.Z]; }
    public override void Turn(V3 pivot, double deg) { if (Free) Pos = pivot + Spin(Pos - pivot, deg); if (Turns) Way = Wrap(Way + deg); }
    public override Box Bounds() => new(Pos - new V3(400, 0, 400), Pos + new V3(400, Kind is ThingKind.Start or ThingKind.Boss or ThingKind.Prisoner ? 1900 : 1200, 400));
}

/// <summary>The single player side of a stage: soldiers, routes, player start, truck and the things the script makes.</summary>
public static partial class Mission
{
    public const int MaxSoldiers = 20;

    public const uint SoldierClass = 0x6539FC, PlayerClass = 0x128946, UnitClass = 0x0A06C7, EnemyClass = 0x30CA90, ActorClass = 0x7A8EC1, SolidClass = 0xBD8D95, DoorClass = 0x55B942, SwingClass = 0x5BC599, CrateClass = 0x7267B7, PickupClass = 0xDF4CAE, PlaceClass = 0x741BE8, StartClass = 0x5EB452;
    public const uint Watcher = 0xF7F777, Attacker = 0xBF2379;
    /// <summary>Word of the routes that the program makes.</summary>
    public const uint NewRoute = 0x52A000;

    /// <summary>The script brings a player and soldiers of its own.</summary>
    public static bool IsSolo(Gcx g) => g.Blocks().Any(b => b.Any(t => t.Kind == 0x60 && t.Cmd == GclRun.Chara && t.Args.Count > 0 && t.Args[0].Kind == 6 && t.Args[0].Hash == PlayerClass));

    // ------------------------------------------------ reading
    public static void Read(MapDoc d, StageScript sc, Geom g)
    {
        int k = 0; var routes = new Dictionary<uint, ColRoute>(); foreach (var r in g.Paths) { routes.TryAdd(r.Name, r); d.Load(new RouteObj { R = r.Clone(), Name = Tr.T("Route {0}", ++k) }); }
        if (!IsSolo(sc.G)) { ReadBarrels(d, sc.G, g); return; } var was = d.Mission; var sg = sc.G; int way = was?.Kind ?? (Unmanned(sg) && d.Base?.Module?.EndsWith("03") == true ? 7 : -1); if (way >= 0) { sg = new Gcx(sg.Write()); WriteRules(sg, new MissionInfo { Kind = way, StockKind = was?.StockKind ?? way, Seconds = was?.Seconds ?? 0 }); } var run = new GclRun(sg, d.Cases); if (d.Base?.Module?.StartsWith("bossrush") == true && run.Cases.Keys.FirstOrDefault(k => GclRun.KeyName(k) == "save_050") is var story and not 0 && !d.Cases.ContainsKey(story)) { d.Cases = new(d.Cases) { [story] = 30 }; run = new GclRun(sg, d.Cases); } d.Mission = new MissionInfo { Cases = run.Cases.Where(c => c.Value.Count > 0 && GclRun.Saved(c.Key)).ToDictionary(c => c.Key, c => c.Value.ToArray()) }; var geomPlaces = g.Places.GroupBy(p => p.Name).ToDictionary(x => x.Key, x => x.First());
        var seen = new HashSet<string>(); k = 0;
        foreach (var a in run.All.Where(a => a.Class == SoldierClass && a.Cmd == GclRun.Chara && a.Args.Count > 1))
        {
            if (a.Opt('r') is not { Count: > 1 } r || !r[0].Known || !seen.Add($"{a.Args[1].N} {r[0].N} {r[1].N}")) continue; var (unit, type, weapon) = Kit(a, run);
            var o = new GuardObj { Word = a.Args[1].Name, No = a.Args[1].Number, Unit = unit, Type = type, Weapon = weapon, Route = r[0].Name, Start = r[1].N, Look = Troops.Look(a.Opt('s') is { Count: > 0 } sv && sv[0].Known ? sv[0].N : 0), Name = Tr.T("Soldier {0}", ++k) }; Seat(o, routes.GetValueOrDefault(o.Route)); d.Load(o);
        }
        d.Mission = d.Mission with { Stock = d.All<GuardObj>().Count(), Kits = d.All<GuardObj>().Where(g => g.Type >= 0).Select(g => new Kit(g.Word, g.Unit, g.Type, g.Weapon)).Distinct().ToList() };
        if (was != null) { d.Mission.Kits.AddRange(was.Kits.Except(d.Mission.Kits)); } else MoreKits(sg, run, d.Mission, geomPlaces, routes);
        // the player start: a named place or numbers
        var start = run.All.Where(a => a.Class == StartClass && a.Opt('p') is { Count: > 2 } p && p[0].Known).ToList(); if (start.Find(a => a.Opt('p')![0].Kind == Val.Kinds.Place) is { } sp) d.Mission.Start = sp.Opt('p')![0].Name; Things(d, run, geomPlaces, routes); ReadLoot(d, sc.G); ReadCaptive(d, sc.G, way, routes);
        var (kinds, sec) = Rules(sc.G, n => d.Base?.Get(n) != null); if (was is { Kind: >= 0 }) kinds = was.Kinds; d.Mission = d.Mission with { Gears = [.. d.Mission.Gears, .. (was?.Gears ?? []).Where(x => !d.Mission.Gears.Exists(y => y.Kind == x.Kind))], Kinds = kinds, StockSeconds = was?.StockSeconds > 0 ? was.StockSeconds : sec, Kind = way, StockKind = was?.StockKind ?? way, Seconds = was?.Seconds ?? 0, Captive = was?.Captive ?? -1 };
        foreach (var p in d.Items.OfType<PlaceObj>()) if (PlaceNames.Find(p.P.Name, out _, out _)) p.Hidden = true;
        foreach (var p in d.Items.OfType<PlaceObj>()) if (p.P.Name == d.Mission.Start && p.P.Name != 0) { p.Hidden = false; p.Name = Tr.T("Player start"); } else if (run.Places.Contains(p.P.Name) && !PlaceNames.Find(p.P.Name, out _, out _)) { p.Hidden = false; p.Name = Tr.T("Script place {0}", Names.Show(p.P.Name)); }
        // zones the script listens to
        var hears = run.All.Where(a => a.Cmd is GclRun.Trap or GclRun.Zone && a.Args.Count > 0 && a.Args[0].Kind == Val.Kinds.Name).Select(a => a.Args[0].Name).ToHashSet(); int z = 0; foreach (var o in d.Items.OfType<ZoneObj>().Where(o => hears.Contains(o.Z.Id & 0xFFFFFF))) o.Name = Tr.T("Event zone {0}", ++z);
    }

    /// <summary>Reads soldiers and things again, after another case was chosen.</summary>
    public static void Again(MapDoc d)
    {
        if (d.Base?.GeomName is not { } gn) return; var held = d.All<ThingObj>().FirstOrDefault(t => t.Kind == ThingKind.Prisoner && t.Seat >> 12 == NewRoute >> 12); d.Items.RemoveAll(i => i is GuardObj or ThingObj); var g = new Geom(d.Base.Files[gn]); var keep = d.All<RouteObj>().ToList(); g.Paths.Clear(); foreach (var r in keep) g.Paths.Add(r.R); d.Items.RemoveAll(i => i is RouteObj);
        foreach (var n in d.Base.Scripts) { StageScript s; try { s = new StageScript(d.Base.Files[n]); if (d.Texts.TryGetValue(n, out var t)) Gcl.Apply(s.G, t); } catch (FormatException) { continue; } Read(d, s, g); break; }
        if (held != null && d.Mission?.Kind == Rescue) { foreach (var t in d.All<ThingObj>().Where(t => t.Kind == ThingKind.Prisoner).ToList()) d.Items.Remove(t); held.Id = 0; d.Load(held); }
    }

    public static void Seat(GuardObj o, ColRoute? r) { if (r == null || r.Stops.Count == 0) { o.Hidden = true; return; } var s = r.Stops[Math.Clamp(o.Start, 0, r.Stops.Count - 1)]; o.At = s.Pos; o.Way = Item.Wrap(Math.Atan2(s.Look.X - s.Pos.X, s.Look.Z - s.Pos.Z) * 180 / Math.PI); }

    /// <summary>The call that names soldier, unit, body, weapon and route: the numbers stand between the name and the route.</summary>
    static (int, int, int) Kit(Ran a, GclRun run)
    {
        uint route = a.Opt('r')![0].Name;
        foreach (var l in a.Path.Select(p => p.Args).Concat(run.Calls.TryGetValue(a, out var near) ? near : [])) { int i = l.FindIndex(v => v.Kind == Val.Kinds.Name && v.N == a.Args[1].N), j = l.FindIndex(v => v.Kind == Val.Kinds.Name && v.Name == route); if (i >= 0 && j == i + 4 && l[i + 1].Known && l[i + 2].Known && l[i + 3].Known) return (l[i + 1].N, l[i + 2].N, l[i + 3].N); }
        return (-1, -1, -1);
    }

    /// <summary>Key of every statement of a run: class, name and which one of these it is. It stays when other lines come or go.</summary>
    public static string[] Keys(GclRun run)
    {
        var n = new Dictionary<string, int>(); return run.All.Select(a => { var k = $"{a.Class:x6}/{(a.Args.Count > 1 ? a.Args[1].N : 0):x}"; n[k] = n.GetValueOrDefault(k) + 1; return $"{k}/{n[k]}"; }).ToArray();
    }

    static V3? At(List<Val>? p, IReadOnlyDictionary<uint, ColPlace> places)
    {
        if (p == null || p.Count < 3 || !p[0].Known || !p[1].Known || !p[2].Known) return null; double F(Val v, int i) => v.Kind == Val.Kinds.Place ? places.TryGetValue(v.Name, out var q) ? (i == 0 ? q.Pos.X : i == 1 ? q.Pos.Y : q.Pos.Z) : double.NaN : v.N;
        var r = new V3(F(p[0], 0), F(p[1], 1), F(p[2], 2)); return double.IsNaN(r.X + r.Y + r.Z) ? null : r;
    }

    static void Things(MapDoc d, GclRun run, IReadOnlyDictionary<uint, ColPlace> places, IReadOnlyDictionary<uint, ColRoute> routes)
    {
        var keys = Keys(run); var made = new Dictionary<string, ThingObj>(); var count = new Dictionary<ThingKind, int>();
        void Seated(Ran a, ThingKind kind, string key)
        {
            uint seat = SeatOf(kind, a); if (seat == 0) return; bool ride = Rides(kind); var p = places.GetValueOrDefault(seat); var r = routes.GetValueOrDefault(seat); if (ride ? r == null || r.Stops.Count == 0 : p == null) return; if (IsGear(kind) && !d.Mission!.Gears.Exists(x => x.Kind == kind)) d.Mission.Gears.Add(kind == ThingKind.Barrel ? Barrel() : Proto(kind, a, seat));
            if (made.TryGetValue($"{kind} {seat:x}", out var old)) { old.Runs.Add(key); return; } int no = a.Args.Count > 1 ? a.Args[1].Number : 0; no = no / 16 * 10 + no % 16; if (no == 0) no = count.GetValueOrDefault(kind) + 1; count[kind] = Math.Max(count.GetValueOrDefault(kind), no); var t = new ThingObj { Kind = kind, Word = a.Args[1].Name, Seat = seat, OnRoute = ride, No = no, Runs = [key], Free = true, Turns = ride || kind == ThingKind.Claymore, Left = Sweep(a).left, Right = Sweep(a).right, Name = Title(kind) + " " + no }; SeatThing(t, p, r); made[$"{kind} {seat:x}"] = t; d.Load(t);
        }
        for (int i = 0; i < run.All.Count; i++)
        {
            var a = run.All[i]; if (a.Cmd != GclRun.Chara && a.Class != StartClass || a.Args.Count > 1 && a.Args[1].Name is LootWord or FrogWord or DropWord) continue; uint model = (a.Opt('m') ?? a.Opt('E') ?? a.Opt('c') ?? a.Opt('k'))?.FirstOrDefault(v => v.Kind == Val.Kinds.Name).Name ?? 0;
            ThingKind? kind = a.Class switch { StartClass => ThingKind.Start, ActorClass => Names.Of(model)?.Contains("truck") == true ? ThingKind.Truck : ThingKind.Actor, SolidClass => ThingKind.Solid, DoorClass or SwingClass => ThingKind.Door, CrateClass => model == BarrelModel ? ThingKind.Barrel : ThingKind.Crate, PickupClass => ThingKind.Pickup, _ => SeatedKind(a.Class) }; if (kind == null) continue;
            if (kind is ThingKind.Goal || IsGear(kind.Value)) { Seated(a, kind.Value, keys[i]); continue; }
            var pv = a.Opt('p') ?? a.Opt('P'); var pos = At(pv, places); bool free = pos != null && pv!.Take(3).All(v => v.Src != null && v.Factor != 0); uint seat = 0; foreach (char c in a.Class == SwingClass ? "E" : "esT") if (seat == 0) seat = a.Opt(c)?.FirstOrDefault(v => v.Kind == Val.Kinds.Name).Name ?? 0; if (kind == ThingKind.Start && (pos == null || pv![0].Kind == Val.Kinds.Place)) continue;
            if (pos == null && places.TryGetValue(seat, out var pl)) pos = pl.Pos; if (pos is not { } at || at == V3.Zero && !free) continue;
            if (kind == ThingKind.Solid && made.Values.FirstOrDefault(t => (t.Pos - at).Length < 10) is { } body) { if (free) body.Runs.Add(keys[i]); continue; }
            var key = $"{a.Class:x} {model:x} {Math.Round(at.X)} {Math.Round(at.Y)} {Math.Round(at.Z)}"; if (made.TryGetValue(key, out var old)) { old.Runs.Add(keys[i]); continue; }
            double turn = kind == ThingKind.Start && a.Opt('r') is { Count: > 0 } r0 && r0[0].Kind == Val.Kinds.Number ? r0[0].N * 360.0 / 65536 : a.Opt('r') is { Count: > 2 } rv && rv[1].Known && rv[1].Kind == Val.Kinds.Number ? rv[1].N : 0; var rot = a.Opt('r'); bool turns = kind == ThingKind.Start ? rot is { Count: > 0 } && rot[0].Src != null && rot[0].Factor != 0 : (a.Class == ActorClass || Bosses.ContainsKey(a.Class)) && a.Opt('r') is { Count: > 2 } r2 && r2[1].Src != null && r2[1].Factor != 0;
            var o = new ThingObj { Kind = kind.Value, Runs = [keys[i]], Word = model, Pos = at, From = at, Way = Item.Wrap(turn), FromWay = turn, Free = free, Turns = turns, Info = Bosses.TryGetValue(a.Class, out var boss) ? boss : a.Class == PickupClass ? $"{Num(a, 'i')} x {Num(a, 'n')}" : Names.Show(model) }; made[key] = o; count[o.Kind] = count.GetValueOrDefault(o.Kind) + 1; o.Name = Tr.T(o.Kind.ToString()) + " " + count[o.Kind]; if (o.Kind == ThingKind.Boss) { o.Name = o.Info; o.Round = Word1(a.Opt('R')); if (a.Opt('b') is { Count: > 3 } f && f.Take(4).All(v => v.Known && v.Kind == Val.Kinds.Number)) o.Field = o.OldField = [f[0].N, f[1].N, f[2].N, f[3].N]; if (pv is { Count: > 3 } && pv[3] is { Known: true, Src: not null, Factor: not 0 } w4) { o.Way = Item.Wrap(w4.N * 360.0 / 65536); o.FromWay = w4.N * 360.0 / 65536; o.Turns = true; } } d.Load(o);
        }
    }
    static string Num(Ran a, char c) => a.Opt(c) is { Count: > 0 } v ? v[0].ToString() : "?";

    // ------------------------------------------------ writing
    /// <summary>Moves things and writes the list of soldiers into one script.</summary>
    public static void Write(MapDoc d, Gcx g, List<string> notes)
    {
        if (d.Mission is not { } m) { WriteBarrels(d, g); return; } if (m.Own || m.Kind != m.StockKind || m.Seconds > 0) WriteRules(g, m); WriteCaptive(g, d, m); var moved = d.All<ThingObj>().Where(t => t.Seat == 0 && t.Field != null && !t.Field.SequenceEqual(t.OldField!) || t.Seat == 0 && (t.Pos - t.From).Length > .5 || Math.Abs(Item.Wrap(t.Way - t.FromWay + 180) - 180) > .4).ToList();
        if (moved.Count > 0 || m.Gone.Count > 0)
        {
            var run = new GclRun(g, d.Cases); var at = Keys(run).Select((k, i) => (k, i)).ToDictionary(x => x.k, x => x.i); var done = new HashSet<(Tok, int)>();
            foreach (var t in moved) foreach (var key in t.Runs)
                {
                    if (!at.TryGetValue(key, out int i)) continue; var a = run.All[i]; var p = a.Opt('p') ?? a.Opt('P'); if (p is not { Count: > 2 }) continue; var by = t.Pos - t.From; double[] ds = [by.X, by.Y, by.Z];
                    for (int k = 0; k < 3; k++) if (p[k].Src is { } s && ds[k] != 0 && done.Add((s, k))) p[k].Shift(ds[k]);
                    if (t.Kind == ThingKind.Boss && a.Opt('L') is { Count: > 2 } look) for (int k = 0; k < 3; k++) if (look[k].Src is { } s && ds[k] != 0 && done.Add((s, k))) look[k].Shift(ds[k]);
                    if (t.Field is { } field && a.Opt('b') is { Count: > 3 } box) for (int k = 0; k < 4; k++) if (box[k].Src is { } s && done.Add((s, 10 + k))) box[k].Shift(Math.Round(field[k]) - box[k].N);
                    if (t.Kind == ThingKind.Boss && p.Count > 3 && p[3].Src is { } ws && t.Turns && done.Add((ws, 20))) { double w = t.Way - t.FromWay; p[3].Shift(Math.Round((w > 180 ? w - 360 : w < -180 ? w + 360 : w) * 65536 / 360)); }
                    if (t.Turns && (t.Kind != ThingKind.Boss || p.Count < 4) && a.Opt('r') is { Count: > 0 } r && (t.Kind == ThingKind.Start ? 0 : 1) is var ri && ri < r.Count && r[ri].Src is { } rs) { double turn = t.Way - t.FromWay; if (Math.Abs(turn) > .4 && done.Add((rs, 3))) r[ri].Shift(t.Kind == ThingKind.Start ? turn * 65536 / 360 : turn); }
                }
            run.Store(); var dead = new HashSet<Tok>(); foreach (var key in m.Gone) if (at.TryGetValue(key, out int i)) dead.Add(Root(run.All[i])); if (dead.Count > 0) foreach (var b in g.Blocks().ToList()) b.RemoveAll(dead.Contains);
        }
        if (!m.Own) { WriteLoot(g, d, [], notes); return; } var men = d.All<GuardObj>().ToList(); int disc = Memory.GameOf(d.Base) is > 0 and var gd ? gd : 2; var homes = Soldiers(g, disc, men, notes); if (homes.Count > 0 || BossMake.Of(d) != null) WriteGear(g, d, homes, notes); WriteLoot(g, d, homes, notes); Arsenal.Load(g, men.Select(o => o.Weapon)); if (Memory.GameOf(d.Base) is var game and > 0) Arsenal.Enrol(g, game, men.Select(o => o.Unit));
    }

    /// <summary>Keeps soldiers on their routes after a change: whoever was moved in this step leads.</summary>
    public static void Sync(MapDoc d)
    {
        Water.Sync(d); if (d.Mission == null) { Fixtures.Sync(d); return; } SyncThings(d); var routes = d.All<RouteObj>().GroupBy(r => r.R.Name).ToDictionary(g => g.Key, g => g.First());
        foreach (var g in d.All<GuardObj>().ToList())
        {
            if (!routes.TryGetValue(g.Route, out var r) || r.R.Stops.Count == 0) continue; int n = Math.Clamp(g.Start, 0, r.R.Stops.Count - 1); var by = g.At - r.R.Stops[n].Pos; if (by.Length < .5) continue;
            if (d.Fresh(g) && !d.Fresh(r)) { var q = d.Own<RouteObj>(r.Id)!; var from = q.R.Stops[n].Pos; for (int i = 0; i < q.R.Stops.Count; i++) if ((q.R.Stops[i].Pos - from).Length < 300) q.R.Stops[i] = q.R.Stops[i] with { Pos = q.R.Stops[i].Pos + by, Look = q.R.Stops[i].Look + by }; routes[g.Route] = q; }
            else { var o = d.Own<GuardObj>(g.Id)!; bool hid = o.Hidden; Seat(o, r.R); o.Hidden = hid; }
        }
    }

    /// <summary>Takes away what the script puts on the stock map and the new one does not need: doors, crates, soldiers.</summary>
    public static void Strip(MapDoc d)
    {
        bool Stays(ThingObj t) => t.Kind is ThingKind.Truck or ThingKind.Start or ThingKind.Pickup or ThingKind.Goal or ThingKind.Boss; var gone = d.All<ThingObj>().Where(t => !Stays(t)).ToList();
        d.Mission = d.Mission! with { Gone = [.. d.Mission.Gone, .. gone.Where(t => t.Seat == 0).SelectMany(t => t.Runs)], Own = d.Mission.Kits.Count + d.Mission.Gears.Count > 0 }; foreach (var t in gone) d.Remove(t.Id); foreach (var g in d.All<GuardObj>().ToList()) d.Remove(g.Id); d.Dirty |= Part.Script;
    }

    /// <summary>The outermost call whose values belong to this one thing.</summary>
    static Tok Root(Ran a)
    {
        var own = a.Opts.SelectMany(o => o.Values).Concat(a.Args).Where(v => v.Src != null).Select(v => v.Src!).ToHashSet();
        foreach (var s in a.Path) if (s.Call.Kind == 0x70 && s.Args.Any(v => v.Src != null && own.Contains(v.Src))) return s.Call;
        return a.Statement;
    }

    /// <summary>The two routines of the game that every stage holds: one notes a soldier, one makes him.</summary>
    static (int note, int make) Routines(Gcx g)
    {
        int make = 0, note = 0; Tok? name = null;
        foreach (var b in g.Body)
        {
            int p = g.ProcOf(b); if (p == 0) continue; Tok? Find(List<Tok> l) { foreach (var t in l) { if (t.Kind == 0x60 && t.Cmd == GclRun.Chara && t.Args.Count > 1 && t.Args[0].Kind == 6 && t.Args[0].Hash == SoldierClass && t.Args[1].Kind is >= 0x10 and < 0x20 && t.Opt('r') != null) return t; foreach (var x in t.Kind == 0x60 ? t.Opts : []) if (Find(x.Args) is { } f) return f; if (t.Kind == 0x80 && Find(t.Args) is { } h) return h; if (t.Kind == 0x60 && Find(t.Args) is { } j) return j; } return null; }
            if (Find(b.Args) is { } c) { make = p; name = c.Args[1]; break; }
        }
        if (name == null) throw new MapError("this script has no routine for soldiers: use a single player stage as the base");
        foreach (var b in g.Body) { int p = g.ProcOf(b); if (p == 0 || p == make) continue; if (b.Args.Any(t => t.Kind == 0x30 && Gcx.Decode(t.Raw) is [var v, { Kind: 0x41 }, { Kind: 0xB6 }, ..] && v.Raw.AsSpan().SequenceEqual(name.Raw))) { note = p; break; } }
        return note > 0 ? (note, make) : throw new MapError("this script has no routine for soldiers: use a single player stage as the base");
    }

    /// <summary>Types of all soldiers that the script can make, also of those who come after an alarm.</summary>
    public static HashSet<int> TypesOf(Gcx g)
    {
        int note; try { note = Routines(g).note; } catch (MapError) { return []; } return [.. g.Blocks().SelectMany(b => b).Where(t => t.Kind == 0x70 && t.Call == note && t.Args.Count > 3 && t.Args[2].Num is >= 0).Select(t => t.Args[2].Num!.Value)];
    }

    /// <summary>Name of the men who come after an alarm.</summary>
    const string Backup = "hbf2379:";
    static List<Tok> Soldiers(Gcx g, int game, List<GuardObj> l, List<string> notes)
    {
        // the type stands for the voices: those of the base stage are there, the others come from the disc
        var voices = Arsenal.Enrolled(g).Select(Troops.TypeOf).Where(t => t >= 0).ToHashSet(); bool Talks(int type) => voices.Count == 0 || voices.Contains(type) || Voices.Can(game, type);
        var (note, make) = l.Count > 0 ? Routines(g) : (0, 0); var homes = new List<Tok>(); var run = new GclRun(g); var units = run.All.Where(a => a.Class == UnitClass && a.Opt('u') is { Count: > 0 } u && u[0].Kind == Val.Kinds.Proc).Select(a => a.Opt('u')![0].N).Distinct().ToList(); if (units.Count == 0 && l.Count == 0) return []; if (units.Count == 0) throw new MapError("this script has no routine for soldiers: use a single player stage as the base");
        // the script draws one of several layouts. Our men stand in the first unit of each, the other units go; only the men who come after an alarm stay
        var hosts = new HashSet<int>(); var makers = run.All.Where(a => a.Class == UnitClass && a.Opt('u') is { Count: > 0 } u && u[0].Kind == Val.Kinds.Proc).SelectMany(a => a.Path.Where(x => x.Call.Kind == 0x70 && x.Args.Exists(v => v.Kind == Val.Kinds.Proc && v.N == a.Opt('u')![0].N))).Select(x => x.Call.Call).ToHashSet();
        bool Late(int p) => Gcl.Write(g.Body.Find(b => g.ProcOf(b) == p)!.Args.Where(x => x.Kind != 0)).Contains(Backup);
        foreach (var b in g.Blocks().ToList())
        {
            bool first = true; foreach (var t in b.Where(t => t.Kind == 0x70 && makers.Contains(t.Call))) if (t.Args.FindLast(x => x.Kind == 8) is { } at) { int n = at.Raw[1] | at.Raw[2] << 8; if (!g.Body.Exists(x => g.ProcOf(x) == n) || Late(n)) continue; if (!units.Contains(n)) units.Add(n); if (first) hosts.Add(n); first = false; }
        }
        if (hosts.Count == 0) hosts.Add(units[0]);
        for (int i = 0; i < units.Count; i++)
        {
            var body = g.Body.Find(b => g.ProcOf(b) == units[i])!; if (!hosts.Contains(units[i]) && Late(units[i])) continue; body.Args.Clear();
            if (hosts.Contains(units[i])) { homes.Add(body); foreach (var o in l) { body.Args.Add(CallOf(note, [new Tok { Kind = 0xD, Raw = [0xD, (byte)o.Word, (byte)(o.Word >> 8), (byte)(o.Word >> 16), (byte)o.No] }, Tok.Int(o.Unit), Tok.Int(Talks(o.Type) ? o.Type : voices.Min()), Tok.Int(o.Weapon), Tok.Str(o.Route), Tok.Int(o.Start), Tok.Int(1)])); body.Args.Add(CallOf(make, [])); } }
            body.Args.Add(Tok.End);
        }
        notes.Add(Tr.T("{0} soldiers", l.Count)); return homes;
    }
    static Tok CallOf(int proc, List<Tok> args) => new() { Kind = 0x70, Raw = [(byte)proc, (byte)(proc >> 8)], Args = [.. args, Tok.End] };
}

/// <summary>What the program knows about the mission of a single player stage.</summary>
public sealed record MissionInfo
{
    /// <summary>Saved variables that decide what the stage does, with the values the script knows.</summary>
    public Dictionary<long, int[]> Cases { get; init; } = [];
    public uint Start { get; set; }
    /// <summary>The list of soldiers is the user's own; otherwise the script decides as before.</summary>
    public bool Own { get; init; }
    /// <summary>Things taken away, as keys of statements.</summary>
    public List<string> Gone { get; init; } = [];
    /// <summary>Bodies with their weapons that the stage loads. Another body stops the game at the load.</summary>
    public List<Kit> Kits { get; init; } = [];
    /// <summary>Soldiers of the stock script at the start.</summary>
    public int Stock { get; init; }
    /// <summary>Cameras, mines and dogs that the base stage can make.</summary>
    public List<Gear> Gears { get; init; } = [];
    /// <summary>Where the original boss of the stage fights, null = as the program chooses.</summary>
    public Arena? Arena { get; init; }
    /// <summary>Folder of a stage with the voices and motions that the user made for his boss, empty = none.</summary>
    public string Kit { get; init; } = "";
    /// <summary>Kinds of mission the script knows, the chosen one (-1 = the saved game says it), the time in seconds (0 = as it was).</summary>
    public List<int> Kinds { get; init; } = []; public int Kind { get; init; } = -1; public int StockKind { get; init; } = -1; public int Seconds { get; init; } public int StockSeconds { get; init; }
    /// <summary>Rescue missions: number of the prisoner, -1 = the game draws him.</summary>
    public int Captive { get; init; } = -1;
}
/// <summary>Soldier word, unit, body and weapon that belong together.</summary>
public sealed record Kit(uint Word, int Unit, int Type, int Weapon);

/// <summary>Makes a single player stage out of any map and a stock single player stage.</summary>
public static class SoloMake
{
    /// <summary>The map of src in the stage st: script, program, sounds and soldiers come from st, everything that is seen or walked on from src.</summary>
    public static MapDoc Convert(MapDoc src, Stage st, int soldiers, List<string> notes, CancellationToken stop = default)
    {
        var d = StageIo.Load(st, notes); if (d.Mission == null) throw new MapError("this is no single player stage"); d.Title = src.Title; d.Music = Music.Fit(src.Music, st); d.Begin("single player"); Mission.Strip(d);
        foreach (var i in d.Items.Where(i => i is MeshObj or ColObj or ZoneObj or CornerObj or CatchObj or LadderObj or LightObj).ToList()) d.Remove(i.Id); d.Items.RemoveAll(i => i is ColObj);
        // background, sky and their pictures are those of the map, also where the mission has a model of the same name
        if (src.Base is { } from) { d.Base = st = st.Copy(); if (st.LevelName is { } ground) { st.Drop(ground[..^4] + ".eft"); if (from.LevelName is { } theirs && from.Get(theirs[..^4] + ".eft") is { } eft) st.Put(ground[..^4] + ".eft", eft); } foreach (var m in src.All<MeshObj>().Where(m => m.Role is Role.Prop or Role.Sky && m.Model != null && m.Record != -3).Select(m => m.Model!).Distinct()) st.Take(from, m); foreach (var (n, b) in from.All().ToList()) if (n.EndsWith(".lt2") && n != from.LightName && n != st.LightName && src.All<MeshObj>().Any(m => m.Lamp == Hash.Str24(n[..^4]))) st.Put(n, b); }
        string? Pictures(Stage? s) => s?.LevelName is { } lv ? s.TexturesOf(new Mdp(s.Get(lv)!).NameHash) : null; string home = Pictures(st) ?? "level_ground01.txp", own = Pictures(src.Base) ?? home; var used = src.All<MeshObj>().Where(m => m.Role == Role.Level).SelectMany(m => m.Mesh.Tex.Take(m.Mesh.Count)).ToHashSet();
        d.Textures = src.Textures.ToDictionary(t => t.Key, t => { var c = t.Value.Copy(); if (t.Value.File is { } at && at != own && !used.Contains(t.Key) && src.Base?.Has(at) == true && st.Has(at)) return c; c.Changed = true; c.File = home; return c; }); d.Sun = src.Sun; d.Look = src.Look; d.Sounds = [.. src.Sounds]; d.Lines = [.. src.Lines]; d.Cells = src.Cells ?? (src.Base?.GeomName is { } gn ? new Geom(src.Base.Files[gn]).Cells : null); d.Fx = src.Fx with { HazeNew = true, Bare = false, Things = [], WeatherNew = src.Fx.Weather != null, BreathNew = src.Fx.Breath != null, MapNew = src.Fx.Map != null };
        foreach (var i in src.Items.Where(i => i is MeshObj or ColObj { From: >= 0 } or ZoneObj or CornerObj or CatchObj or LadderObj or LightObj)) { var c = i.Copy(); c.Id = 0; if (c is MeshObj m) m.Record = m.Record == -2 ? -2 : -1; d.Load(c); }
        var had = src.All<PlaceObj>().GroupBy(p => p.P.Name).ToDictionary(g => g.Key, g => g.First().P); foreach (var p in d.All<PlaceObj>().ToList()) if (had.TryGetValue(p.P.Name, out var at)) { var q = d.Own<PlaceObj>(p.Id)!; q.P.Pos = at.Pos; if (at.Yaw != null && q.P.Yaw != null) q.P.Yaw = at.Yaw; }
        d.Dirty = (Part)0xFF; Layout(d, soldiers, had.Keys.ToHashSet(), stop); d.ClearHistory(); return d;
    }

    internal const string Cell = "Waiting soldiers";
    /// <summary>Puts start, truck, script places, routes and soldiers on ground that can be walked on.</summary>
    public static void Layout(MapDoc d, int soldiers, HashSet<uint> keep, CancellationToken stop = default)
    {
        if (BossMake.Of(d) != null) { BossMake.Layout(d, keep, stop); return; }
        var reach = new Finder(d, stop, true).Reach; if (reach.Count < 200) throw new MapError("there is not enough ground that players can walk on"); (int, int, int) K(Vector3 p) => ((int)MathF.Round(p.X / 250), (int)MathF.Round(p.Y / 250), (int)MathF.Round(p.Z / 250)); var set = reach.Select(K).ToHashSet();
        bool On(int x, int y, int z) { for (int h = -1; h <= 1; h++) if (set.Contains((x, y + h, z))) return true; return false; } bool Open(Vector3 p, int r) { var (x, y, z) = K(p); for (int i = -r; i <= r; i++) for (int j = -r; j <= r; j++) if (!On(x + i, y, z + j)) return false; return true; }
        var good = reach.Where(p => Open(p, 2)).ToList(); if (good.Count < 100) good = reach; var wide = good.Where(p => Open(p, 6)).ToList(); if (wide.Count == 0) wide = good; var lo = good.Aggregate(Vector3.Min); var hi = good.Aggregate(Vector3.Max); bool alongX = hi.X - lo.X >= hi.Z - lo.Z; float A(Vector3 p) => alongX ? p.X : p.Z;
        var start = wide.MinBy(A); var far = good.OrderByDescending(p => Vector3.DistanceSquared(p, start)).ToList(); double Look(Vector3 p, Vector3 at) => Item.Wrap(Math.Atan2(at.X - p.X, at.Z - p.Z) * 180 / Math.PI); var mid = good.Aggregate(Vector3.Zero, (a, b) => a + b) / good.Count;
        var spots = Spread(good, 64, start);
        // points and routes on which the soldiers search one area after the other stay in theirs
        var search = d.Base != null ? PathNet.Searches(d.Base) : []; var areas = d.Base != null && search.Count > 0 && d.Base.Files.FirstOrDefault(f => f.Key.EndsWith(".zon")).Value is { } zon ? new PathNet(Solid.Of(d.All<ColObj>().Where(c => c.From >= 0).SelectMany(c => c.Faces), Surface.Holds), reach, stop) is var net ? net.Zones(zon).sets.ToDictionary(x => x.Key, x => x.Value.ConvertAll(a => Spread(good.Where(p => a.Pieces.Exists(i => net.Pieces[i].Holds(p))).DefaultIfEmpty(good.MinBy(p => Vector3.DistanceSquared(p, a.Middle))).ToList(), 12, a.Middle))) : null : null;
        V3? Home(uint name, int no) => search.TryGetValue(name, out var home) && areas != null && areas.TryGetValue(home.set, out var those) && home.area < those.Count ? V3.From(those[home.area][no % those[home.area].Count]) : null; int points = 0;
        // the nearest open ground keeps places together that belong together
        foreach (var p in d.All<PlaceObj>().ToList()) { if (keep.Contains(p.P.Name)) continue; var q = d.Own<PlaceObj>(p.Id)!; if (Home(p.P.Name, points) is { } point) { points++; q.P.Pos = point + new V3(0, 1000, 0); if (q.P.Yaw != null) q.Yaw = Look(point.F, mid); } else if (p.P.Name == d.Mission!.Start) { q.P.Pos = V3.From(start); q.Yaw = Look(start, mid); } else q.P.Pos = V3.From(spots[(int)(p.P.Name % (uint)spots.Count)]); }
        // the boxes of the comrades stand round the start
        if (d.Base != null) { var ins = PathNet.Boxes(d.Base); var near = Spread(good.Where(p => Vector3.Distance(p, start) is > 1500 and < 9000).DefaultIfEmpty(start).ToList(), ins.Count, start); for (int i = 0; i < ins.Count; i++) foreach (var p in d.All<PlaceObj>().Where(p => p.P.Name == ins[i]).ToList()) { var q = d.Own<PlaceObj>(p.Id)!; var at = near[i % near.Count]; q.P.Pos = V3.From(at) + new V3(0, 1000, 0); if (q.P.Yaw != null) q.Yaw = Look(start, mid); } }
        var truck = wide.Where(p => Vector3.Distance(p, start) > 6000).DefaultIfEmpty(wide[^1]).MinBy(p => Vector3.Distance(p, start)); foreach (var t in d.All<ThingObj>().Where(t => t.Kind == ThingKind.Goal).OrderBy(t => t.No).ToList()) { var at = V3.From(t.No == 1 ? wide.MaxBy(p => Vector3.DistanceSquared(p, start)) : spots[t.No * 7 % spots.Count]); foreach (var p in d.All<PlaceObj>().Where(p => p.P.Name == t.Seat).ToList()) d.Own<PlaceObj>(p.Id)!.P.Pos = at; var q = d.Own<ThingObj>(t.Id)!; q.Pos = q.From = at; }
        foreach (var t in d.All<ThingObj>().Where(t => t.Free && t.Seat == 0).ToList()) { var q = d.Own<ThingObj>(t.Id)!; q.Pos = V3.From(t.Kind == ThingKind.Truck ? truck : t.Kind == ThingKind.Start ? start : spots[t.Id % spots.Count]); if (t.Kind == ThingKind.Start) q.Yaw = Look(start, mid); }
        bool Clear(Vector3 a, Vector3 b) { float l = Vector3.Distance(a, b); int n = (int)(l / 200) + 1; for (int i = 0; i <= n; i++) { var (x, y, z) = K(Vector3.Lerp(a, b, i / (float)n)); if (!On(x, y, z)) return false; } return true; }
        List<ColStop> Round(Vector3 from, int seed)
        {
            var o = new List<Vector3> { from }; var near = good.Where(p => Vector3.Distance(p, from) is > 2500 and < 9000).ToList(); var rnd = new Random(seed); for (int tries = 0; tries < 200 && o.Count < 4 && near.Count > 0; tries++) { var p = near[rnd.Next(near.Count)]; if (o.All(q => Vector3.Distance(p, q) > 2000) && Clear(o[^1], p)) o.Add(p); }
            var pts = o.Concat(o.Skip(1).Reverse().Skip(1)).ToList(); if (o.Count > 2 && Clear(o[^1], o[0])) pts = o; ColStop S(Vector3 p, Vector3 to, int act, int move, int time) { var v = to - p; double l = Math.Max(1, Math.Sqrt(v.X * v.X + v.Z * v.Z)); var w = new V3(v.X / l, 0, v.Z / l); return new() { Pos = V3.From(p), Look = V3.From(p) + w * 10000 + new V3(0, 1500, 0), Act = act, Move = move, Time = time, Turn = (short)Math.Round(Math.Atan2(w.X, w.Z) * 32768 / Math.PI) }; }
            return [S(from, pts.Count > 1 ? pts[1] : mid, 0, 0, 0), .. pts.Select((p, i) => S(p, pts[(i + 1) % pts.Count] == p ? mid : pts[(i + 1) % pts.Count], 1, 1, 120))];
        }
        int k = 0; foreach (var r in d.All<RouteObj>().ToList()) { stop.ThrowIfCancellationRequested(); var q = d.Own<RouteObj>(r.Id)!; int no = k++; var from = Home(r.R.Name, no)?.F ?? spots[no % spots.Count]; var stops = Round(from, (int)(r.R.Name & 0xFFFF)); q.R.Stops = q.R.Stops.Select((s, i) => stops[Math.Min(i, stops.Count - 1)] with { Act = s.Act, Move = s.Move, Time = s.Time, Flag = s.Flag, Group = s.Group, Tail = s.Tail }).ToList(); q.Hidden = true; }
        // the men who come after an alarm wait in a cell: only a man more than 24 m away is put on the map
        foreach (var c in d.All<ColObj>().Where(c => c.Name == Cell).ToList()) d.Remove(c.Id); var late = d.All<RouteObj>().Where(r => r.R.Stops is [{ Act: 6 }]).ToList();
        if (late.Count > 0) { double w = 1500 * late.Count; var at = Cellar(d, reach, w) ?? new V3(Math.Round(mid.X / 1000) * 1000, Math.Round(d.All<ColObj>().Where(c => c.From >= 0).Min(c => c.Bounds().Lo.Y) / 1000) * 1000 - 40000, Math.Round(mid.Z / 1000) * 1000); var box = new List<ColFace>(); void Face(params V3[] v) => box.Add(new ColFace { V = Array.ConvertAll(v, p => at + p), Mat = box.Count == 0 ? Surface.Floor : Surface.Wall });
            Face(new(-w, 0, -1500), new(-w, 0, 1500), new(w, 0, 1500), new(w, 0, -1500)); for (int s = -1; s <= 1; s += 2) { double x = s * w, z = s * 1500; Face(new(x, 0, z), new(-x, 0, z), new(-x, 3000, z), new(x, 3000, z)); Face(new(x, 0, -z), new(x, 0, z), new(x, 3000, z), new(x, 3000, -z)); }
            for (int i = 1; i < late.Count; i++) { double x = 3000 * i - w; Face(new(x, 0, 1500), new(x, 0, -1500), new(x, 3000, -1500), new(x, 3000, 1500)); Face(new(x, 0, -1500), new(x, 0, 1500), new(x, 3000, 1500), new(x, 3000, -1500)); } d.Add(new ColObj { Name = Cell, Faces = box });
            for (int i = 0; i < late.Count; i++) { var q = d.Own<RouteObj>(late[i].Id)!; var p = at + new V3(3000 * i + 1500 - w, 250, 0); q.R.Stops[0] = q.R.Stops[0] with { Pos = p, Look = p + new V3(0, 1500, 10000) }; } }
        var kit = d.Mission!.Kits; if (kit.Count == 0) { Equip(d, good, start, stop); return; } foreach (var g in d.All<GuardObj>().ToList()) { if (g.Route >> 12 == Mission.NewRoute >> 12) foreach (var r in d.All<RouteObj>().Where(r => r.R.Name == g.Route).ToList()) d.Remove(r.Id); d.Remove(g.Id); } var posts = Spread(good.Where(p => Vector3.Distance(p, start) > 12000).DefaultIfEmpty(far[0]).ToList(), soldiers, far[0]);
        for (int i = 0; i < soldiers; i++) AddSoldier(d, kit[i % kit.Count], new ColRoute { Stops = Round(posts[i], 100 + i) }); Equip(d, good, start, stop);
    }

    /// <summary>A free place for the cell inside the grid of the collision file, so that the file does not grow. Null when the map is too small for one.</summary>
    static V3? Cellar(MapDoc d, List<Vector3> reach, double w)
    {
        if (d.Cells is not { } g || reach.Count == 0) return null; var lo = g.Base; var hi = lo + new V3(g.Step[0] * g.N[0], g.Step[1] * g.N[1], g.Step[2] * g.N[2]); var near = reach.Select(p => ((int)(p.X / 4000), (int)(p.Y / 4000), (int)(p.Z / 4000))).Distinct().Select(k => new Vector3(k.Item1 * 4000, k.Item2 * 4000, k.Item3 * 4000)).ToList(); var boxes = d.All<ColObj>().Where(c => c.From >= 0).SelectMany(c => c.Faces).Select(f => { var b = Box.Empty; foreach (var p in f.V) b.Add(p); return b; }).ToList(); var l = new List<(float far, V3 at)>();
        for (double x = lo.X + w + 1000; x <= hi.X - w - 1000; x += 2000) for (double z = lo.Z + 2500; z <= hi.Z - 2500; z += 2000) for (double y = lo.Y + 500; y <= hi.Y - 4500; y += 2000) { var p = new Vector3((float)x, (float)y, (float)z); float far = near.Min(q => Vector3.Distance(p, q)); if (far > 30000) l.Add((far, new V3(Math.Round(x), Math.Round(y), Math.Round(z)))); }
        foreach (var (_, at) in l.OrderByDescending(c => c.far).Take(400)) { var b = new Box(at - new V3(w + 500, 300, 2000), at + new V3(w + 500, 3500, 2000)); if (!boxes.Exists(b.Meets)) return at; } return null;
    }

    /// <summary>Cameras on walls, claymores and mines on the way, dogs far from the start: as many as fit, when the base stage has them.</summary>
    static void Equip(MapDoc d, List<Vector3> good, Vector3 start, CancellationToken stop)
    {
        if (d.Mission is not { Own: true, Gears.Count: > 0 } m) return; foreach (var t in d.All<ThingObj>().Where(t => Mission.IsGear(t.Kind)).ToList()) Mission.DropGear(d, t);
        var hold = Solid.Of(d.All<ColObj>().Where(c => c.From >= 0).SelectMany(c => c.Faces), Surface.Holds); var away = good.Where(p => Vector3.Distance(p, start) > 8000).DefaultIfEmpty(good[^1]).ToList(); var spots = Spread(away, 60, away[away.Count / 2]); int s = 0;
        foreach (var g in m.Gears.Where(g => Mission.IsGear(g.Kind)))
        {
            stop.ThrowIfCancellationRequested(); int n = g.Kind switch { ThingKind.Dog => 2, ThingKind.Camera => 2, ThingKind.GunCamera => 6, ThingKind.Claymore => 8, ThingKind.Barrel => 0, _ => 4 };
            for (int i = 0; i < n && s < spots.Count; s++)
            {
                var p = spots[s]; if (g.Kind is ThingKind.Camera or ThingKind.GunCamera) { if (OnWall(hold, p) is not { } w) continue; Mission.AddGear(d, g, V3.From(w.at), V3.From(w.look)); } else Mission.AddGear(d, g, V3.From(p) + new V3(0, g.OnRoute ? 0 : 50, 0), Item.Way(Item.Wrap(Math.Atan2(start.X - p.X, start.Z - p.Z) * 180 / Math.PI))); i++;
            }
        }
    }
    /// <summary>Place 2.5 m up on the nearest wall round a point, and the way from there down into the room.</summary>
    public static (Vector3 at, Vector3 look)? OnWall(Solid hold, Vector3 floor)
    {
        (Vector3, Vector3)? best = null; float near = 6000; var eye = floor + new Vector3(0, 2500, 0); if (hold.Blocked(floor + new Vector3(0, 300, 0), eye + new Vector3(0, 400, 0))) return null;
        for (int k = 0; k < 16; k++) { var w = Item.Way(k * 22.5).F; if (hold.Cast(eye, w, near, out float t, out int tri) && t > 1500 && t < near && MathF.Abs(hold.N[tri].Y) < .3f) { near = t; best = (eye + w * t, Vector3.Normalize(-w + new Vector3(0, -.4f, 0))); } }
        return best;
    }

    public static (GuardObj g, RouteObj r) AddSoldier(MapDoc d, Kit kit, ColRoute route)
    {
        var names = d.All<RouteObj>().Select(r => r.R.Name).ToHashSet(); uint n = Mission.NewRoute + 1; while (names.Contains(n)) n++; route.Name = n; int no = 1; var nos = d.All<GuardObj>().Where(g => g.Word == kit.Word).Select(g => g.No).ToHashSet(); while (nos.Contains(no)) no++;
        var r = d.Add(new RouteObj { R = route, Name = Tr.T("Route {0}", names.Count + 1) }); var g = d.Add(new GuardObj { Word = kit.Word, No = no, Unit = kit.Unit, Type = kit.Type, Weapon = kit.Weapon, Route = n, Name = Tr.T("Soldier {0}", d.All<GuardObj>().Count() + 1) }); Mission.Seat(g, route); return (g, r);
    }

    internal static List<Vector3> Spread(List<Vector3> from, int n, Vector3 first)
    {
        var o = new List<Vector3>(); var dist = new float[from.Count]; Array.Fill(dist, float.MaxValue); var cur = from.MinBy(p => Vector3.DistanceSquared(p, first));
        for (int k = 0; k < n; k++) { o.Add(cur); int best = 0; for (int i = 0; i < from.Count; i++) { dist[i] = Math.Min(dist[i], Vector3.DistanceSquared(from[i], cur)); if (dist[i] > dist[best]) best = i; } cur = from[best]; }
        return o;
    }
}
