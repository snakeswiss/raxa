using System.Globalization;
using System.Text.RegularExpressions;
using Raxa.Core.Formats;

namespace Raxa.Core.Scene;

/// <summary>A prisoner of the game: his number in the scripts and his name as the game shows it, or what he looks like.</summary>
public sealed record Inmate(int Id, string Name, int Head = 0)
{
    /// <summary>His body in slot.dat, 0 = not known, and which of its heads.</summary>
    public uint Near => Bodies.TryGetValue(Id, out uint b) ? b : Bodies.GetValueOrDefault(Id is > 23 and < 42 ? Id - (Id - 24) % 3 : Id); public int Look => Math.Max(0, Head - 1);
    static readonly Dictionary<int, uint> Bodies = new() { [0] = 0xA8402A, [1] = 0x083DC8, [2] = 0x28394B, [3] = 0x083D07, [4] = 0x283DFF, [5] = 0x6843BC, [6] = 0x483B4C, [7] = 0x488004, [8] = 0x088155, [9] = 0x084140, [10] = 0xE83924, [11] = 0xE840BB, [12] = 0xE841AC, [13] = 0x483848, [14] = 0x684017, [15] = 0xE8402F, [19] = 0x8D36A9, [34] = 0x722D43, [16] = 0xA83FB1, [17] = 0x28392B, [20] = 0x28392B, [24] = 0x8839B1, [27] = 0x1918F0, [30] = 0xC84230, [33] = 0x522D43, [35] = 0x922D43, [36] = 0x083D2D, [39] = 0x083B2B, [42] = 0x884198, [59] = 0x724AF1, [60] = 0x182F03, [61] = 0x5031D7 };
    public static IEnumerable<uint> Models => Bodies.Values; public static Inmate? Of(int id) => All.FirstOrDefault(x => x.Id == id);
    /// <summary>Name for lists: soldiers of one kind have several heads.</summary>
    public string Title => (Id is > 19 and < 59 ? Tr.T(Name) : Name) + (Head > 0 ? $" ({Head})" : "");

    public static readonly IReadOnlyList<Inmate> All =
    [
        new(0, "Naked Snake"), new(1, "Null"), new(2, "EVA"), new(3, "Para-Medic"), new(4, "Ocelot"), new(5, "Zero"), new(6, "Raikov"), new(7, "Gene"), new(8, "Python"), new(9, "Ursula"), new(10, "Elisa"), new(11, "Teliko"), new(12, "Venus"), new(13, "Cunningham"), new(14, "Sigint"), new(15, "Sokolov"), new(16, "Roy Campbell"), new(17, "Jonathan"), new(19, "Gako"),
        new(20, "Soviet soldier"), new(27, "Soviet soldier, woman"), new(28, "Soviet soldier, woman", 2), new(29, "Soviet soldier, woman", 3), new(24, "FOX soldier"), new(25, "FOX soldier", 2), new(26, "FOX soldier", 3), new(39, "High-rank officer"), new(40, "High-rank officer", 2), new(41, "High-rank officer", 3),
        new(36, "Maintenance crew"), new(37, "Maintenance crew", 2), new(38, "Maintenance crew", 3), new(30, "Scientist"), new(31, "Scientist", 2), new(32, "Scientist", 3), new(33, "Scientist, woman"), new(34, "Scientist, woman", 2), new(35, "Scientist, woman", 3), new(42, "High official"), new(59, "Raiden"), new(60, "Johnny"), new(61, "Old Snake"),
    ];
}

/// <summary>The prisoner of a rescue mission: who he is and where he waits.</summary>
public static partial class Mission
{
    public const uint CaptiveClass = 0x7A02E1, CaptiveWord = 0x2A2DD9; const uint InmateCmd = 0x7D7ACD; public const int Rescue = 1;
    static readonly uint EachCmd = Hash.Str24("foreach");

    static bool HasDeep(List<Tok> l, Func<Tok, bool> what) { foreach (var t in l) { if (what(t)) return true; if (t.Args.Count > 0 && HasDeep(t.Args, what)) return true; if (t.Kind == 0x60) foreach (var o in t.Opts) if (HasDeep(o.Args, what)) return true; } return false; }

    /// <summary>The line that makes the prisoner.</summary>
    static Tok? CaptiveLine(Gcx g) => g.Blocks().SelectMany(b => b).FirstOrDefault(t => Makes(t, c => c == CaptiveClass) && t.Opt('r') is { Args.Count: > 0 });

    /// <summary>The routine that draws the prisoner.</summary>
    static Tok? Draw(Gcx g) => g.Body.Find(b => g.ProcOf(b) > 0 && Regex.Matches(Gcl.Write(b.Args.Where(x => x.Kind != 0)), $"command h{InmateCmd:x6} -t ").Count >= 20);

    public static bool CanRescue(Gcx g) => Draw(g) != null && CaptiveLine(g) != null;

    /// <summary>A stage that can have a prisoner offers him; in a rescue mission he stands where the script puts him.</summary>
    static void ReadCaptive(MapDoc d, Gcx g, int kind, IReadOnlyDictionary<uint, ColRoute> routes)
    {
        if (!CanRescue(g)) return; d.Mission!.Gears.Add(new(ThingKind.Prisoner, CaptiveClass, CaptiveWord, true, "")); if (kind != Rescue) return;
        // his route is handed on by the routines: a word among the values of a call that is a route of the map
        var ways = new HashSet<int>(); for (int k = 0; k < 4; k++) foreach (var b in g.Body) if (g.ProcOf(b) is > 0 and var p && HasDeep(b.Args, t => k == 0 ? Makes(t, c => c == CaptiveClass) : t.Kind == 0x70 && ways.Contains(t.Call))) ways.Add(p);
        if (g.Blocks().SelectMany(b => b).Where(t => t.Kind == 0x70 && ways.Contains(t.Call)).SelectMany(t => t.Args).FirstOrDefault(t => t.Kind == 6 && routes.TryGetValue(t.Hash, out var r) && r.Stops.Count > 0) is not { } at) return; var t = new ThingObj { Kind = ThingKind.Prisoner, Word = CaptiveWord, No = 1, Seat = at.Hash, OnRoute = true, Free = true, Turns = true, Name = Title(ThingKind.Prisoner) }; SeatThing(t, null, routes[at.Hash]); d.Load(t);
    }

    /// <summary>Writes the chosen prisoner and his place.</summary>
    static void WriteCaptive(Gcx g, MapDoc d, MissionInfo m)
    {
        if (m.Kind != Rescue) return;
        if (d.All<ThingObj>().FirstOrDefault(t => t.Kind == ThingKind.Prisoner) is { } who) if (CaptiveLine(g) is { } line) line.Opt('r')!.Args[0] = Tok.Str(who.Seat);
        if (m.Captive < 0 || Draw(g) is not { } draw) return; var lines = draw.Args.Where(x => x.Kind != 0).ToList(); int each = lines.FindIndex(t => t.Class == EachCmd); var keep = lines.Take(Math.Max(0, each)).ToList();
        // what belongs to this prisoner in the script stays with him: some bring a weapon of their own
        var set = $"command h{InmateCmd:x6} -t {m.Captive.ToString(CultureInfo.InvariantCulture)}"; var own = Gcl.Parse(set).Where(x => x.Kind != 0).ToList(); void Look(List<Tok> l) { if (own.Count > 1) return; int i = l.FindIndex(t => t.Class == InmateCmd && t.Opt('t')?.Args.FirstOrDefault(x => x.Num != null)?.Num == m.Captive); if (i >= 0 && l.Count(x => x.Kind != 0) is > 1 and < 6) { own = [.. l.Where(x => x.Kind != 0)]; return; } foreach (var t in l) { if (t.Args.Count > 0) Look(t.Args); if (t.Kind == 0x60) foreach (var o in t.Opts) Look(o.Args); } }
        Look(draw.Args); draw.Args.Clear(); draw.Args.AddRange(keep); draw.Args.AddRange(own); draw.Args.Add(Tok.End);
    }
}
