// SPDX-License-Identifier: GPL-2.0-or-later
using System.Numerics;
using Raxa.Core.Formats;

namespace Raxa.Core.Scene;

/// <summary>A colour over the whole picture, under the texts.</summary>
public sealed record Tint
{
    public byte R { get; init; } = 120; public byte G { get; init; } = 90; public byte B { get; init; } = 40;
    /// <summary>How much of the picture it covers, 0 to 100.</summary>
    public int Amount { get; init; } = 20;
}

/// <summary>Mist over the floor: two sheets that drift, and a cloud round the legs of the player's own soldier that swirls when he walks.</summary>
public sealed record Mist
{
    public byte R { get; init; } = 190; public byte G { get; init; } = 200; public byte B { get; init; } = 205;
    /// <summary>How thick it is, 0 to 255.</summary>
    public int Amount { get; init; } = 130;
    /// <summary>Height of the floor it lies on, and how far up it goes, in millimetres.</summary>
    public double Floor { get; init; } public double Height { get; init; } = 500;
    public double Drift { get; init; } = 1; public bool Swirl { get; init; } = true;
}

public static partial class Effects
{
    static readonly byte[] VarD = Big(Var + 20), VarP = Big(Var + 24), VarQ = Big(Var + 28), VarA = Big(Var + 32), VarB = Big(Var + 36);
    public static readonly uint AirZone = Hash.Str24("raxa_air"); static readonly uint TintTask = Hash.Str24("raxa_tint");
    const uint FadeCmd = 0xEA6667, StateCmd = 0x508934; const int Busy = -100328688, TintTicks = 8;

    /// <summary>The zone that lets the map hear the player wherever he is.</summary>
    public static List<ColZone> AirZones(IEnumerable<Vector3> reach, Geom.Grid g) => Boxes(Cells(reach, g), g, AirZone);

    // ---------------------------------------------------------------- colour over the picture
    static bool IsTint(Tok t) => t.Class == FadeCmd && t.Opt('t')?.Args.FirstOrDefault()?.Num == TintTicks && t.Opt('c') is { Args.Count: > 3 } c && c.Args.Take(4).All(x => x.Num != null);

    public static Tint? ReadTint(Gcx g)
    {
        if (g.Blocks().SelectMany(b => b).FirstOrDefault(IsTint)?.Opt('c') is not { } c) return null; int N(int i) => c.Args[i].Num ?? 0;
        return new Tint { R = (byte)N(0), G = (byte)N(1), B = (byte)N(2), Amount = (int)Math.Round(N(3) / 1.28) };
    }

    /// <summary>The game's own fade, held half way. Every other fade ends it, so it is put back: not while the game itself fades or shows a window.</summary>
    public static void SetTint(Gcx g, Tint? c)
    {
        bool Ours(Tok t) => t.Kind == 0x60 && t.Args.Count > 1 && t.Args[1].Kind == 6 && t.Args[1].Hash == TintTask || t.Kind == 0x60 && t.Args.Count > 0 && t.Cmd == Trap && t.Args[0].Kind == 6 && t.Args[0].Hash == AirZone && HasTint(t); static bool HasTint(Tok t) => IsTint(t) || Uses(t, 36) || t.Args.Any(HasTint) || t.Kind == 0x60 && t.Opts.Any(HasTint);
        foreach (var b in g.Blocks().ToList()) b.RemoveAll(t => Ours(t) || Uses(t, 32) || Uses(t, 36)); if (c == null) return; int a = (int)Math.Round(Math.Clamp(c.Amount, 0, 100) * 1.28);
        string fade = $"command h{FadeCmd:x6} -c {c.R} {c.G} {c.B} {a} -t {TintTicks} -w 0 -p @1 -f 1";
        if (Mission.IsSolo(g)) { AfterLevel(g, [.. Gcl.Parse($"chara 'delay' h{TintTask:x6} -o -t 130 -e {{\n if ({{\n command h{StateCmd:x6} -s {Busy}\n }} == 0) {{\n {fade}\n }}\n return 15\n}}\n").Where(t => t.Kind != 0)]); return; }
        // the versus modules cannot tell whether the picture is fading: the stage's own fades to black are marked
        foreach (var b in g.Blocks().ToList()) for (int i = 0; i < b.Count; i++) if (b[i].Class == FadeCmd && !IsTint(b[i]) && b[i].Opt('c') is { Args.Count: > 3 } to && to.Args[3].Num is { } dark) b.Insert(i++, X("A", dark > 0 ? 1 : 0, "="));
        AfterLevel(g, [X("A", 0, "="), X("B", 0, "="), Inside(AirZone, X("B", "B", 1, "+", 40, "%", "=")), Inside(AirZone, Cmd(If, [X("A", 0, "==", "B", 1, "==", "&&"), Block([.. Gcl.Parse(fade).Where(t => t.Kind != 0)])]))]);
    }

    // ---------------------------------------------------------------- mist over the floor
    static readonly string[] MistNames = ["raxa_mist_a", "raxa_mist_b", "raxa_mist_c"]; const int Round2 = 36000;
    public static bool HasMist(Stage s) => MistNames.Concat(FloorNames).Any(n => s.Has(n + ".mdp"));

    static readonly string[] FloorNames = ["mist_floor_a", "mist_floor_b"];
    /// <summary>The module of the stage can move an object while the game runs.</summary>
    public static bool CanMove(Stage s) => s.Module is not { } m || Bases.Moves(Memory.GameOf(s), m);
    public static bool CanMist(Stage s) => CanScroll(s) || CanMove(s) || s.Module is { } m && Bases.Places(Memory.GameOf(s), m);

    /// <summary>reach: points of the floor that players get to.</summary>
    public static void SetMist(Stage st, Mist? m, List<(string name, Gcx g)> scripts, Func<IEnumerable<Vector3>> reach)
    {
        bool slides = CanScroll(st), moves = CanMove(st);
        foreach (var n in MistNames.Concat(FloorNames)) foreach (var e in new[] { ".mdp", ".mdpb", ".txp" }) st.Drop(n + e); var own = MistNames.Select(H).ToHashSet(); HashSet<uint> floors = [.. FloorNames.Select(H)]; static bool Mine(Tok t) => Uses(t, 20);
        foreach (var (_, g) in scripts) { DropScroll(g, floors); g.DropLastProc(t => t.Kind == 0x80 && t.Args.Count > 0 && Mine(t.Args[0])); foreach (var b in g.Blocks().ToList()) b.RemoveAll(t => Mine(t) || t.Kind == 0x60 && t.Cmd == StageScript.Scenery && t.Opt('m')?.Args.FirstOrDefault()?.Hash is { } f && floors.Contains(f) || t.Kind == 0x60 && t.Args.Any(a => a.Kind == 6 && own.Contains(a.Hash)) || t.Kind == 0x60 && t.Cmd == Trap && t.Args.Count > 0 && t.Args[0].Kind == 6 && t.Args[0].Hash == AirZone && t.Opt('e')?.Args.FirstOrDefault()?.Args.Any(a => a.Kind == 0x70) == true); }
        if (m == null || !CanMist(st)) return; var rgb = new Vector3(m.R, m.G, m.B); int[] tile = [4000, 6000]; double[] up = [.3, 1]; var sheet = SmokeTile(rgb);
        bool disc = moves && !slides, swirl = m.Swirl && moves; if (disc) for (int i = 0; i < 2; i++) Save(MistNames[i], Sheet(tile[i], H(MistNames[i]), m.Amount * (i == 0 ? 1 : .7)), sheet, false); if (swirl) Save(MistNames[2], Cloud(H(MistNames[2])), SmokePuff(rgb, m.Amount), true);
        void Save(string n, Soup s, Picture p, bool round) { var r = MdpWriter.Write(s, H(n), new MdpWriter.Options { Around = round }); st.Put(n + ".mdp", r.Mdp); st.Put(n + ".mdpb", r.Mdpb); st.Put(n + ".txp", Txp.Write([new Txp.Item(H(n), p, 4)])); }
        int floor = (int)Math.Round(m.Floor), v = Math.Clamp((int)Math.Round(5 * Math.Abs(m.Drift)), 0, 60); bool back = m.Drift < 0;
        if (!disc)
        {
            var at = reach().Where(p => Math.Abs(p.Y - m.Floor) < 900).ToList(); for (int i = 0; i < 2; i++) Save(FloorNames[i], Floor(at, tile[i] * 1.5, H(FloorNames[i]), m.Amount * (i == 0 ? 1 : .7)), sheet, false);
            foreach (var (_, g) in scripts) for (int i = 0; i < 2; i++) { var pos = new Vector3(0, floor + (float)(m.Height * up[i]), 0); AfterLevel(g, slides ? [ScrollCmd(H(FloorNames[i]), pos, (i == 0 ? 30 : -10) * m.Drift, (i == 0 ? 10 : -30) * m.Drift)] : [.. Gcl.Parse($"command h1e8d55 -m h{H(FloorNames[i]):x6} -r 0 0 0 -p 0 {(int)pos.Y} 0 -s 100 100 100 -l h{(st.LightName is { } ln ? H(ln[..^4]) : 0):x6} -R 0 0 0").Where(t => t.Kind != 0)]); }
            if (!swirl) return;
        }
        foreach (var (_, g) in scripts)
        {
            // a sheet jumps by whole pictures with the player: it seems to lie still and to drift on its own
            object[] At(string p, int t, int speed, bool minus) { object[] way = minus ? [t, "D", speed, "*", t, "%", -1, "*", "+"] : ["D", speed, "*", t, "%"]; return [p, 4000 * t, "+", .. way, -1, "*", "+", t, "/", -4000, "+", t, "*", .. way, "+"]; }
            var step = new List<Tok> { X("D", "D", 1, "+", Round2, "%", "=") }; if (disc) step.AddRange([Msg(MistNames[0], 2, X(At("$1", tile[0], v, back)), floor + (int)(m.Height * up[0]), X(At("$3", tile[0], v / 2, back)), 1), Msg(MistNames[1], 2, X(At("$1", tile[1], v / 2, !back)), floor + (int)(m.Height * up[1]), X(At("$3", tile[1], v, back)), 1)]);
            if (swirl)
            {
                var c = MistNames[2]; object[] far = ["$1", "P", -1, "*", "+", "$1", "P", -1, "*", "+", "*", "$3", "Q", -1, "*", "+", "$3", "Q", -1, "*", "+", "*", "+"];
                step.Add(Cmd(If, [X("$2", floor + 1600, "<", floor - 700, "$2", "<", "&&"), Block([Msg(c, 1), Msg(c, 2, X("$1"), floor, X("$3"), 14), Msg(c, 8, 0, X("D", 3, "/", 360, "%"), 0, 1), Cmd(If, [X([60, .. far, "<"]), Block([Msg(c, 3, 135, 120, 135, 24)])], Tok.Option('e', Block([Msg(c, 3, 85, 80, 85, 70)])))])], Tok.Option('e', Block([Msg(c, 0)]))));
                step.Add(X("P", "$1", "=")); step.Add(X("Q", "$3", "="));
            }
            int proc = g.AddProc(Block(step)); var call = new Tok { Kind = 0x70, Raw = [(byte)proc, (byte)(proc >> 8)], Args = [X("$4"), X("$5"), X("$6"), Tok.End] }; var make = new List<Tok> { X("D", 0, "="), X("P", 0, "="), X("Q", 0, "=") };
            foreach (var n in MistNames.Where((_, i) => i == 2 ? swirl : disc)) make.Add(Cmd(Chara, [Tok.Str(Actor), Tok.Str(H(n))], Tok.Option('m', Tok.Str(H(n))), Tok.Option('p', 0, floor - 30000, 0), Tok.Option('r', 0, 0, 0), Tok.Option('s', 100, 100, 100))); make.Add(Inside(AirZone, call)); AfterLevel(g, make);
        }
    }

    /// <summary>A round sheet of squares that gets thin to its rim.</summary>
    static Soup Sheet(int tile, uint tex, double amount)
    {
        const double reach = 17000; var s = new Soup(); int n = (int)Math.Ceiling(reach / tile); double A(double x, double z) { double r = Math.Sqrt(x * x + z * z) / reach; return r >= 1 ? 0 : amount * Math.Min(1, 1.6 * (1 - r)); }
        for (int i = -n; i < n; i++) for (int k = -n; k < n; k++)
        {
            (double x, double z)[] c = [(i * tile, k * tile), ((i + 1) * tile, k * tile), ((i + 1) * tile, (k + 1) * tile), (i * tile, (k + 1) * tile)]; if (c.All(p => A(p.x, p.z) <= 0)) continue;
            foreach (var t3 in new[] { new[] { 0, 2, 1 }, [0, 3, 2] }) { int t = s.Add(tex, Draw.Late | Draw.Unlit | Draw.Cutout, 0); for (int z = 0; z < 3; z++) { var p = c[t3[z]]; s.Corner(t, z, new((float)p.x, 0, (float)p.z), Vector3.UnitY, new((float)((p.x - i * tile) / tile), (float)((p.z - k * tile) / tile)), (float)A(p.x, p.z), Vector3.One); } }
        }
        return s;
    }

    /// <summary>A sheet over the floor of the whole map, thin where the floor ends.</summary>
    static Soup Floor(List<Vector3> at, double tile, uint tex, double amount)
    {
        var s = new Soup(); if (at.Count == 0) return s; double size = 3000; HashSet<(int x, int z)> c; while (true) { c = [.. at.Select(p => ((int)Math.Floor(p.X / size), (int)Math.Floor(p.Z / size)))]; if (c.Count <= 260) break; size += 500; }
        var wide = new HashSet<(int x, int z)>(); foreach (var (x, z) in c) for (int i = -1; i < 2; i++) for (int k = -1; k < 2; k++) wide.Add((x + i, z + k));
        double A(int x, int z) { int n = 0; for (int i = -1; i < 1; i++) for (int k = -1; k < 1; k++) if (c.Contains((x + i, z + k))) n++; return n == 0 ? 0 : amount * (.55 + .15 * (n - 1)); }
        foreach (var (x, z) in wide)
        {
            (int x, int z)[] q = [(x, z), (x + 1, z), (x + 1, z + 1), (x, z + 1)]; if (q.All(p => A(p.x, p.z) <= 0)) continue; double u0 = Math.Floor(x * size / tile), v0 = Math.Floor(z * size / tile);
            foreach (var t3 in new[] { new[] { 0, 2, 1 }, [0, 3, 2] }) { int t = s.Add(tex, Draw.Late | Draw.Unlit | Draw.Cutout, 0); for (int k = 0; k < 3; k++) { var p = q[t3[k]]; s.Corner(t, k, new((float)(p.x * size), 0, (float)(p.z * size)), Vector3.UnitY, new((float)(p.x * size / tile - u0), (float)(p.z * size / tile - v0)), (float)A(p.x, p.z), Vector3.One); } }
        }
        return s;
    }

    /// <summary>Flat domes of smoke one over the other, turned against each other, round the legs.</summary>
    static Soup Cloud(uint tex)
    {
        var s = new Soup(); const int n = 10;
        foreach (var (wide, low, rise, turn, ox, oz) in new[] { (1500.0, 60.0, 130.0, .3, 150.0, -80.0), (1250, 170, 190, 1.7, -170, 110), (1000, 300, 230, 3.4, 90, 160), (760, 440, 250, 5.1, -70, -130) })
        {
            (Vector3, Vector2) C(double r, int k) { double a = 2 * Math.PI * k / n, b = a + turn; return (new((float)(ox + wide * r * Math.Cos(a)), (float)(low + rise * (1 - r * r)), (float)(oz + wide * r * Math.Sin(a))), new((float)(.5 + .5 * r * Math.Cos(b)), (float)(.5 + .5 * r * Math.Sin(b)))); }
            void T(params (Vector3 p, Vector2 t)[] l) { int t = s.Add(tex, Draw.Late | Draw.Unlit | Draw.Cutout, 0); for (int z = 0; z < 3; z++) s.Corner(t, z, l[z].p, Vector3.UnitY, l[z].t); }
            for (int k = 0; k < n; k++) { T(C(0, 0), C(.5, k + 1), C(.5, k)); T(C(.5, k), C(.5, k + 1), C(1, k + 1)); T(C(.5, k), C(1, k + 1), C(1, k)); }
        }
        return s;
    }

    /// <summary>Smoke that fits to itself on all sides.</summary>
    static double[] Smoke(int n, int seed)
    {
        var rnd = new Random(seed); var a = new double[n * n];
        foreach (var (k, wt) in new[] { (3, 1.0), (6, .55), (12, .3), (24, .14) }) { var g = new double[k, k]; for (int i = 0; i < k; i++) for (int j = 0; j < k; j++) g[i, j] = rnd.NextDouble(); for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) { double u = (x + .5) / n * k, v = (y + .5) / n * k; int i = (int)u, j = (int)v; double s = u - i, t = v - j; s = s * s * (3 - 2 * s); t = t * t * (3 - 2 * t); a[y * n + x] += wt * ((g[j % k, i % k] * (1 - s) + g[j % k, (i + 1) % k] * s) * (1 - t) + (g[(j + 1) % k, i % k] * (1 - s) + g[(j + 1) % k, (i + 1) % k] * s) * t); } }
        double lo = a.Min(), hi = a.Max(); for (int i = 0; i < a.Length; i++) a[i] = (a[i] - lo) / (hi - lo); return a;
    }
    static Picture Coloured(int n, Vector3 rgb, Func<int, int, double> alpha) { var b = new byte[4 * n * n]; for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) { int i = y * n + x; b[4 * i] = (byte)rgb.X; b[4 * i + 1] = (byte)rgb.Y; b[4 * i + 2] = (byte)rgb.Z; b[4 * i + 3] = (byte)(Math.Round(Math.Clamp(alpha(x, y), 0, 1) * 15) * 17); } return new(n, n, b); }
    static Picture SmokeTile(Vector3 rgb) { const int n = 128; var a = Smoke(n, 11); return Coloured(n, rgb, (x, y) => Math.Clamp(1.5 * a[y * n + x] - .22, 0, 1)); }
    static Picture SmokePuff(Vector3 rgb, int amount)
    {
        const int n = 64; var a = Smoke(n, 5); double most = Math.Clamp(amount / 255.0 * 1.1, 0, 1); return Coloured(n, rgb, (x, y) => { double u = (x + .5) / n * 2 - 1, v = (y + .5) / n * 2 - 1, r = Math.Sqrt(u * u + v * v); return .75 * most * Math.Pow(Math.Clamp((1 - r) / .7, 0, 1), 1.3) * Math.Clamp(2.6 * a[y * n + x] - .75, 0, 1); });
    }
}
