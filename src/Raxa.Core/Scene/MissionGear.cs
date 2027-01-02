// SPDX-License-Identifier: GPL-2.0-or-later
using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;
using Raxa.Core.Formats;

namespace Raxa.Core.Scene;

/// <summary>A camera, mine or dog the way the base stage makes it. Text is the statement: {0} = its number, {1} = the place or route it stands on.</summary>
public sealed record Gear(ThingKind Kind, uint Class, uint Word, bool OnRoute, string Text) { public double Left { get; init; } public double Right { get; init; } }

/// <summary>Rules of the mission, and what the script places on named places and routes: goals, cameras, mines, dogs, bosses.</summary>
public static partial class Mission
{
    public const uint GoalClass = 0xE98551, MineClass = 0x19E29F, ClaymoreClass = 0xD8D32F, CameraClass = 0xB6EA69, GunCameraClass = 0xFEE27E, DogClass = 0x9CE52C, DogsClass = 0xDE545A;
    /// <summary>Word of the places that the program makes.</summary>
    public const uint NewPlace = 0x52B000;
    public static readonly IReadOnlyDictionary<uint, string> Bosses = new Dictionary<uint, string> { [0xC4FCA1] = "Python", [0xF71D2D] = "Null", [0x32116E] = "Gene", [0x435F74] = "Cunningham", [0x6CF176] = "Metal Gear" };
    /// <summary>Explosive barrel: its model, the word of ours and how it stands on its place, which is the middle of the barrel.</summary>
    public const string BarrelName = "mo_st_obj_drumcan_01"; public static readonly uint BarrelModel = Hash.Str24(BarrelName); const uint BarrelWord = 0x52C000; public const double BarrelUp = 750;
    internal static Gear Barrel() => new(ThingKind.Barrel, CrateClass, BarrelWord, false, $"chara h{CrateClass:x6} h{BarrelWord:x6}:{{0}} -E h{BarrelModel:x6} -e h{{1}} -B -500 -750 -500 500 750 500 -l h{{2}} -f 134217984 -c hae4b2f");
    static string Title(ThingKind k) => k switch { ThingKind.Goal => Tr.T("Goal"), ThingKind.Mine => Tr.T("Mine"), ThingKind.Claymore => Tr.T("Claymore"), ThingKind.Camera => Tr.T("Camera"), ThingKind.GunCamera => Tr.T("Gun camera"), ThingKind.Dog => Tr.T("Dog"), ThingKind.Boss => Tr.T("Boss"), ThingKind.Barrel => Tr.T("Explosive barrel"), ThingKind.Loot => Tr.T("Item"), ThingKind.Kerotan => Tr.T("Kerotan"), ThingKind.Prisoner => Tr.T("Prisoner"), _ => Tr.T("Thing") };
    /// <summary>Most of each kind that a stock stage has.</summary>
    public static int Most(ThingKind k) => k switch { ThingKind.GunCamera => 16, ThingKind.Camera => 4, ThingKind.Claymore => 16, ThingKind.Mine => 6, ThingKind.Dog => 3, ThingKind.Barrel => 12, ThingKind.Loot => 24, ThingKind.Kerotan => 8, ThingKind.Prisoner => 1, _ => 0 };
    public static bool IsGear(ThingKind k) => Most(k) > 0 && !IsLoot(k) && k != ThingKind.Prisoner;

    static ThingKind? SeatedKind(uint c) => c switch { GoalClass => ThingKind.Goal, MineClass => ThingKind.Mine, ClaymoreClass => ThingKind.Claymore, CameraClass => ThingKind.Camera, GunCameraClass => ThingKind.GunCamera, DogClass => ThingKind.Dog, _ => Bosses.ContainsKey(c) ? ThingKind.Boss : null };
    static bool Rides(ThingKind k) => k is ThingKind.Camera or ThingKind.GunCamera or ThingKind.Dog or ThingKind.Prisoner;
    static uint SeatOf(ThingKind k, Ran a) => k switch
    {
        ThingKind.Goal => a.Opt('p') is { Count: > 2 } p && p[0].Kind == Val.Kinds.Place ? p[0].Name : 0,
        ThingKind.Mine or ThingKind.Claymore or ThingKind.Barrel => Word1(a.Opt('e')),
        ThingKind.Camera or ThingKind.GunCamera => Word1(a.Opt('R')),
        ThingKind.Dog => Word1(a.Opt('r')),
        _ => 0,
    };
    static uint Word1(List<Val>? v) => v is { Count: > 0 } && v[0].Kind == Val.Kinds.Name ? v[0].Name : 0;

    static Gear Proto(ThingKind k, Ran a, uint seat)
    {
        var s = new StringBuilder($"chara h{a.Class:x6} h{a.Args[1].Name:x6}:{{0}}"); foreach (var (key, v) in a.Opts) { s.Append(" -").Append(key); foreach (var x in v) s.Append(' ').Append(x.Kind switch { Val.Kinds.Name when x.Name == seat => "h{1}", Val.Kinds.Name => $"h{x.Name:x6}" + (x.Number > 0 ? ":" + x.Number.ToString(CultureInfo.InvariantCulture) : ""), Val.Kinds.Proc => "@" + x.N.ToString(CultureInfo.InvariantCulture), Val.Kinds.Text => "\"" + x.Text + "\"", _ => x.N.ToString(CultureInfo.InvariantCulture) }); }
        var (l, r) = Sweep(a); return new(k, a.Class, a.Args[1].Name, Rides(k), s.ToString()) { Left = l, Right = r };
    }

    /// <summary>How far a camera turns to each side.</summary>
    static (double left, double right) Sweep(Ran a) { double D(char c) => a.Opt(c) is { Count: > 0 } v && v[0].Kind == Val.Kinds.Number ? v[0].N * 360.0 / 65536 : 0; return a.Class is CameraClass or GunCameraClass ? (D('a'), D('d')) : (0, 0); }

    /// <summary>Puts a thing on its place or route.</summary>
    static void SeatThing(ThingObj t, ColPlace? p, ColRoute? r)
    {
        if (r is { Stops.Count: > 0 }) { t.Pos = r.Stops[0].Pos; var v = r.Stops[0].Look - t.Pos; t.Way = Item.Wrap(Math.Atan2(v.X, v.Z) * 180 / Math.PI); } else if (p != null) { t.Pos = p.Pos; t.Way = Item.Wrap((p.Yaw ?? 0) * 360.0 / 65536); } t.From = t.Pos; t.FromWay = t.Way;
    }

    /// <summary>Things on named places and routes lead or follow them, whichever was moved in this step.</summary>
    static void SyncThings(MapDoc d)
    {
        Dictionary<uint, PlaceObj>? places = null; Dictionary<uint, RouteObj>? routes = null;
        foreach (var t in d.All<ThingObj>().Where(t => t.Seat != 0).ToList())
        {
            if (t.OnRoute)
            {
                routes ??= d.All<RouteObj>().GroupBy(r => r.R.Name).ToDictionary(g => g.Key, g => g.First()); if (!routes.TryGetValue(t.Seat, out var r) || r.R.Stops.Count == 0) continue; var s = r.R.Stops[0]; var v = s.Look - s.Pos; double way = Item.Wrap(Math.Atan2(v.X, v.Z) * 180 / Math.PI), turn = Item.Wrap(t.Way - way + 180) - 180; var by = t.Pos - s.Pos; if (by.Length < .5 && Math.Abs(turn) < .2) continue;
                if (d.Fresh(t) && !d.Fresh(r)) { var q = d.Own<RouteObj>(r.Id)!; q.At = -1; q.Position += by; q.Turn(t.Pos, turn); var o = d.Own<ThingObj>(t.Id)!; (o.From, o.FromWay) = (o.Pos, o.Way); } else SeatThing(d.Own<ThingObj>(t.Id)!, null, r.R);
            }
            else
            {
                places ??= d.All<PlaceObj>().GroupBy(p => p.P.Name).ToDictionary(g => g.Key, g => g.First()); if (!places.TryGetValue(t.Seat, out var p)) continue; bool turned = Math.Abs(Item.Wrap(t.Way - (p.Yaw ?? 0) + 180) - 180) > .2; if ((p.P.Pos - t.Pos).Length < .5 && !turned) continue;
                if (d.Fresh(t) && !d.Fresh(p)) { var q = d.Own<PlaceObj>(p.Id)!; q.P.Pos = t.Pos; if (turned) q.Yaw = t.Way; var o = d.Own<ThingObj>(t.Id)!; (o.From, o.FromWay) = (o.Pos, o.Way); } else SeatThing(d.Own<ThingObj>(t.Id)!, p.P, null);
            }
        }
    }

    /// <summary>One more camera, mine or dog. look: the way it faces, with its tilt.</summary>
    public static ThingObj AddGear(MapDoc d, Gear g, V3 at, V3 look)
    {
        uint n = (g.OnRoute ? NewRoute : NewPlace) + 1; var names = g.OnRoute ? d.All<RouteObj>().Select(r => r.R.Name).ToHashSet() : d.All<PlaceObj>().Select(p => p.P.Name).ToHashSet(); while (names.Contains(n)) n++;
        var same = d.All<ThingObj>().Where(t => t.Kind == g.Kind).ToList(); int no = 1; while (same.Any(t => t.No == no)) no++; var t = new ThingObj { Kind = g.Kind, Word = g.Word, No = no, Seat = n, OnRoute = g.OnRoute, Free = true, Turns = g.OnRoute || g.Kind == ThingKind.Claymore, Left = g.Left, Right = g.Right, Name = Title(g.Kind) + " " + no };
        if (g.OnRoute) { ColStop S(int act, int move, int time) => new() { Pos = at, Look = at + look.Unit * 10000, Act = act, Move = move, Time = time, Turn = (short)Math.Round(Math.Atan2(look.X, look.Z) * 32768 / Math.PI) }; var r = new ColRoute { Name = n, Stops = g.Kind == ThingKind.Dog ? [S(0, 0, 0), S(1, 1, 300)] : [S(0, 0, 0)] }; d.Add(new RouteObj { R = r, Name = t.Name, Hidden = true }); SeatThing(t, null, r); }
        else { if (g.Kind == ThingKind.Barrel) at += new V3(0, BarrelUp, 0); var p = new ColPlace { Name = n, Pos = at, Yaw = g.Kind == ThingKind.Claymore ? (int)Math.Round(Item.Wrap(Math.Atan2(look.X, look.Z) * 180 / Math.PI) / 360 * 65536) & 0xFFFF : null }; d.Add(new PlaceObj { P = p, Name = t.Name, Hidden = true }); SeatThing(t, p, null); }
        return d.Add(t);
    }

    /// <summary>Takes a camera, mine or dog away, with the place or route made for it.</summary>
    public static void DropGear(MapDoc d, ThingObj t)
    {
        if (t.OnRoute && t.Seat >> 12 == NewRoute >> 12) foreach (var r in d.All<RouteObj>().Where(r => r.R.Name == t.Seat).ToList()) d.Remove(r.Id); if (!t.OnRoute && t.Seat >> 12 == NewPlace >> 12) foreach (var p in d.All<PlaceObj>().Where(p => p.P.Name == t.Seat).ToList()) d.Remove(p.Id); d.Remove(t.Id);
    }

    static List<Tok> Made(MapDoc d, ThingObj t, Gear p) => Gcl.Parse(p.Text.Replace("{0}", (t.No / 10 * 16 + t.No % 10).ToString(CultureInfo.InvariantCulture)).Replace("{1}", t.Seat.ToString("x6")).Replace("{2}", (d.Base?.LightName is { } ln ? Hash.Str24(ln[..^4]) : 0).ToString("x6")));

    /// <summary>Breakable things of this versus stage work for every player.</summary>
    public static bool CanBarrel(Stage st) { var l = st.Files.Where(f => f.Key.Contains(".rlc")).ToList(); return l.Count > 0 && l.TrueForAll(f => ModuleLink.CanBreak(f.Value)); }
    /// <summary>The map has breakable things of its own: placed barrels or own commands.</summary>
    public static bool Breaks(MapDoc d) => d.All<ThingObj>().Any(t => t.Kind == ThingKind.Barrel) || d.Fx.Commands.Contains(CrateClass.ToString("x6"), StringComparison.OrdinalIgnoreCase);
    /// <summary>Links the module of every region for them.</summary>
    internal static void LinkBarrels(Stage st) { foreach (var (n, b) in st.Files.Where(f => f.Key.Contains(".rlc")).ToList()) if (ModuleLink.Breakable(b) is { } x && !ReferenceEquals(x, b)) st.Put(n, x); }
    static bool IsOurs(Tok t) => Makes(t, c => c == CrateClass) && t.Args.Count > 1 && t.Args[1].Kind == 0xD && t.Args[1].Hash == BarrelWord;

    public static ThingObj AddBarrel(MapDoc d, V3 at) => AddGear(d, Barrel(), at, new(0, 0, 1));

    /// <summary>Barrels of a versus map.</summary>
    static void ReadBarrels(MapDoc d, Gcx g, Geom geom)
    {
        int no = 0; foreach (var t in g.Blocks().SelectMany(b => b).Where(IsOurs)) if (t.Opt('e')?.Args.FirstOrDefault(x => x.Kind == 6).Hash is { } seat && geom.Places.Find(p => p.Name == seat) is { } p) { var o = new ThingObj { Kind = ThingKind.Barrel, Word = BarrelWord, No = ++no, Seat = seat, Free = true, Name = Title(ThingKind.Barrel) + " " + no }; SeatThing(o, p, null); d.Load(o); }
        if (no > 0) foreach (var p in d.Items.OfType<PlaceObj>()) if (p.P.Name >> 12 == NewPlace >> 12) p.Hidden = true;
    }

    static void WriteBarrels(MapDoc d, Gcx g)
    {
        foreach (var b in g.Blocks().ToList()) b.RemoveAll(IsOurs); var l = d.All<ThingObj>().Where(t => t.Kind == ThingKind.Barrel).OrderBy(t => t.No).SelectMany(t => Made(d, t, Barrel()).Where(x => x.Kind != 0)).ToList(); if (l.Count > 0) Effects.AfterPlayers(g, l);
    }

    static bool Makes(Tok t, Func<uint, bool> of) => t.Kind == 0x60 && t.Cmd == GclRun.Chara && t.Args.Count > 0 && t.Args[0].Kind == 6 && of(t.Args[0].Hash);

    /// <summary>Exactly the cameras, mines and dogs of the list: the script's own ones go, ours are made where the soldiers are.</summary>
    static void WriteGear(Gcx g, MapDoc d, List<Tok> homes, List<string> notes)
    {
        if (d.Mission is not { } m || !m.Gears.Exists(x => IsGear(x.Kind))) return; var dogs = g.Blocks().SelectMany(b => b).Where(t => Makes(t, c => c == DogsClass)).Select(t => t.Opt('u')?.Args.FirstOrDefault(x => x.Kind == 8)).OfType<Tok>().Select(t => t.Raw[1] | t.Raw[2] << 8).Distinct().ToList(); var kennels = g.Body.Where(b => g.ProcOf(b) is > 0 and var p && dogs.Contains(p)).ToList();
        foreach (var b in g.Blocks().ToList()) b.RemoveAll(t => Makes(t, c => SeatedKind(c) is { } k && IsGear(k)) || Makes(t, c => c == CrateClass) && t.Args.Count > 1 && t.Args[1].Kind == 0xD && t.Args[1].Hash == BarrelWord); int n = 0;
        foreach (var t in d.All<ThingObj>().Where(t => IsGear(t.Kind)).OrderBy(t => t.Kind).ThenBy(t => t.No))
        {
            if (m.Gears.Find(x => x.Kind == t.Kind) is not { } p) continue; var s = Made(d, t, p);
Insert(g, t.Kind == ThingKind.Dog && kennels.Count > 0 ? kennels : homes, [.. s.Where(x => x.Kind != 0)]); n++;
        }
        if (n > 0) notes.Add(Tr.T("{0} cameras, mines and dogs", n));
    }

    /// <summary>The stage was made for the mission without soldiers.</summary>
    static bool Unmanned(Gcx g) => g.Blocks().Any(b => b.Any(t => Makes(t, c => c == GunCameraClass)));

    /// <summary>Bodies, weapons, cameras ... that other cases of the script bring: they are loaded all the same.</summary>
    static void MoreKits(Gcx g, GclRun first, MissionInfo m, IReadOnlyDictionary<uint, ColPlace> places, IReadOnlyDictionary<uint, ColRoute> routes)
    {
        int runs = 0; foreach (var (key, vals) in first.Cases.Where(c => GclRun.Saved(c.Key)).OrderByDescending(c => c.Value.Count)) foreach (int v in vals)
            {
                if (v == 0 || v > 60 || ++runs > 40) continue; Look(new GclRun(g, new Dictionary<long, int> { [key] = v }));
            }
        if (Unmanned(g)) { var q = new Gcx(g.Write()); WriteRules(q, new MissionInfo { Kind = 7 }); Look(new GclRun(q)); }
        if (!m.Gears.Exists(x => x.Kind == ThingKind.Barrel) && Gcl.Write(g).Contains($"chara h{CrateClass:x6}")) m.Gears.Add(Barrel());
        void Look(GclRun run)
        {
                foreach (var a in run.All)
                {
                    if (a.Cmd != GclRun.Chara || a.Args.Count < 2) continue;
                    if (a.Class == SoldierClass) { if (a.Opt('r') is { Count: > 1 } r && r[0].Known && Kit(a, run) is var (u, t, w) && t >= 0 && new Kit(a.Args[1].Name, u, t, w) is var k && !m.Kits.Contains(k)) m.Kits.Add(k); }
                    else if (SeatedKind(a.Class) is { } kind && IsGear(kind) && SeatOf(kind, a) is > 0 and var seat && (Rides(kind) ? routes.ContainsKey(seat) : places.ContainsKey(seat)) && !m.Gears.Exists(x => x.Kind == kind)) m.Gears.Add(Proto(kind, a, seat));
                }
        }
    }

    // ------------------------------------------------ rules
    const string KindVar = @"\$game_01c_byte\[50, \(\$game_018_int\)\]"; static readonly Regex KindProc = new(@"^\s*return " + KindVar + @"\s*$"), KindRead = new(KindVar + "(?! =)"), Fixed = new(@"%1 = (\d+)(\s+)%2 = (\d+)"), Passed = new(@"(proc_\d+ )\$1(\s+chara 'delay' \S+ -o -t )\(\$1 \* 60\)");
    /// <summary>Kinds of mission that the Infinity stages know: 0 reach the goal, 1 rescue, 3 all soldiers out, 4 alert, 5 hold out, 6 in time, 7 no soldiers but cameras, claymores and a clock, 8 unseen, 9 stealth soldiers, 10 boss.</summary>
    public static readonly int[] AllKinds = [0, 8, 3, 6, 5, 4, 1, 7, 9, 10];

    static (List<int> kinds, int seconds) Rules(Gcx g, Func<string, bool> has)
    {
        var kinds = new List<int>(); int sec = 0;
        foreach (var b in g.Body)
        {
            int p = g.ProcOf(b); if (p == 0) continue; bool delay = b.Args.Any(t => t.Kind == 0x60 && t.Cmd == GclRun.Chara && t.Args.Count > 0 && t.Args[0].Kind == 6 && t.Args[0].Hash == DelayWord), small = b.Args.Count(t => t.Kind != 0) == 1; if (!delay && !small && b.Args.All(t => t.Cmd != Gcl.Switch)) continue; var t = Gcl.Write(b.Args.Where(x => x.Kind != 0));
            if (small && KindProc.IsMatch(t)) { var name = $"proc_{p}"; foreach (var o in g.Body) if (g.ProcOf(o) > 0 && o.Args.Any(x => x.Cmd == Gcl.Switch)) { var s = Gcl.Write(o.Args.Where(x => x.Kind != 0)); if (s.Contains(name + "\n") && Regex.Matches(s, @"case (\d+) \{") is { Count: >= 8 } c) kinds = [.. kinds.Union(c.Select(x => int.Parse(x.Groups[1].Value, CultureInfo.InvariantCulture)).Where(AllKinds.Contains))]; } }
            if (delay && sec == 0) { if (Fixed.Matches(t).FirstOrDefault(x => int.Parse(x.Groups[3].Value, CultureInfo.InvariantCulture) == 60 * int.Parse(x.Groups[1].Value, CultureInfo.InvariantCulture)) is { } f) sec = int.Parse(f.Groups[1].Value, CultureInfo.InvariantCulture); else if (Passed.IsMatch(t)) sec = Given(g, p); }
        }
        return ([.. AllKinds.Where(k => kinds.Contains(k) && (k != 7 || has("gun_camera.mdp")) && (k != 10 || has("tng_p_def.mdp")))], sec);
    }
    static int Given(Gcx g, int proc) => g.Blocks().SelectMany(b => b).Where(t => t.Kind == 0x70 && t.Call == proc && t.Args.Count > 0).Select(t => t.Args[0].Num ?? 0).DefaultIfEmpty(0).Max();
    static readonly uint DelayWord = Hash.Str24("delay");

    /// <summary>Writes the chosen kind of mission and its time into the script.</summary>
    public static void WriteRules(Gcx g, MissionInfo m)
    {
        if (m.Kind < 0 && m.Seconds <= 0) return; var s = Gcl.Write(g); var o = s; if (m.Kind >= 0) s = KindRead.Replace(s, m.Kind.ToString(CultureInfo.InvariantCulture));
        if (m.Seconds > 0) { var n = m.Seconds.ToString(CultureInfo.InvariantCulture); s = Fixed.Replace(s, x => int.Parse(x.Groups[3].Value, CultureInfo.InvariantCulture) == 60 * int.Parse(x.Groups[1].Value, CultureInfo.InvariantCulture) ? $"%1 = {n}{x.Groups[2].Value}%2 = {60 * m.Seconds}" : x.Value); s = Passed.Replace(s, x => x.Groups[1].Value + n + x.Groups[2].Value + (60 * m.Seconds).ToString(CultureInfo.InvariantCulture)); }
        if (s != o) Gcl.Apply(g, s);
    }

    static readonly Regex WayProc = new(@"^\s*return \(\{\s*proc_\d+ \$game_018_int \$1\s*\}\)\s*$");
    /// <summary>For a test: the Infinity stages open only the goals that lead to the next place of a running series; without one the first goal is opened.</summary>
    public static bool OpenGoal(Gcx g)
    {
        if (Unmanned(g) && Gcl.Write(g) is var all && KindRead.IsMatch(all)) WriteRules(g, new MissionInfo { Kind = 7 });
        foreach (var b in g.Body) if (g.ProcOf(b) > 0 && b.Args.Count(t => t.Kind != 0) == 1 && WayProc.IsMatch(Gcl.Write(b.Args.Where(x => x.Kind != 0)))) { b.Args.Clear(); b.Args.AddRange(Gcl.Parse("if ($1 == 1) {\n    return ($game_018_int + 2)\n}\nreturn 0").Where(x => x.Kind != 0)); b.Args.Add(Tok.End); return true; }
        return false;
    }
}
