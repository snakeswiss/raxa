// SPDX-License-Identifier: GPL-2.0-or-later
using System.Numerics;
using System.Text.RegularExpressions;
using Raxa.Core.Formats;

namespace Raxa.Core.Scene;

/// <summary>A sky of the game: its dome with sun, or moon and stars, the hills behind, and the light and fog that the stage has with it.</summary>
public sealed class GameSky
{
    public required string Stage, Id; public bool Night; public required List<MeshObj> Parts; public required Dictionary<uint, TexEntry> Pictures; public required LightSet Sun; public required Look Look; public double Floor;
    /// <summary>The picture of the dome.</summary>
    public Picture? Face;
}

/// <summary>The skies on the user's own disc.</summary>
public static partial class SkyBank
{
    [GeneratedRegex("^sky_|_(a_sky|b_sun|b_moon|b_star|e_enkei|enky)")] private static partial Regex PartName();
    [GeneratedRegex("_(e_enkei|enky)")] private static partial Regex HillName();
    public static bool IsPart(MeshObj m) => m.Role == Role.Sky || m.Role == Role.Prop && m.Model is { } n && PartName().IsMatch(n); public static bool IsHill(MeshObj m) => m.Model is { } n && HillName().IsMatch(n);

    // stage, d = day, n = night; a capital: the stage has this sky, but shows it at another time of the day
    static readonly string[] First = ["n01 d", "n02 d", "n12 d", "n18 d", "st03t1 d", "st04 d", "st05 d", "st06 d", "st07m1 d", "st08 d", "st09 d", "st10 d", "st13t0 d", "st17 d", "n09 n", "n03 n", "n05 n", "n17 n", "st02 N", "st04 N", "st06 N", "st07m1 N", "st08 N", "st10 N", "st12tn N", "st18 N"];
    static readonly string[] Plus = ["n01 d", "n02 d", "n06 d", "n12 d", "n18 d", "n22 d", "n23 d", "n24 d", "n25 d", "train03 d", "train05 d", "trneko0400 d", "trneko0700 d", "trneko0800 d", "trneko0900 d", "trneko1000 d", "trneko1300 d", "bossrush04nl d", "n09 n", "n03 n", "n05 n", "n13 n", "bossrush04nl N", "bossrush02nl N"];

    public static List<GameSky> Read(Disc disc, CancellationToken stop = default)
    {
        var o = new List<GameSky>(); string had = ""; var seen = new HashSet<string>(); MapDoc? d = null; GameSky? dark = null; Stage? st = null;
        foreach (var l in disc.Game == 1 ? First : Plus)
        {
            stop.ThrowIfCancellationRequested(); var w = l.Split(' '); bool other = char.IsUpper(w[1][0]), night = w[1] is "n" or "N";
            if (had != w[0]) { had = w[0]; d = null; try { if ((st = disc.Open(w[0])) != null) { if (st.Plain) st.SetRegion(st.GuessRegion()); d = StageIo.Load(st, []); } } catch (Exception e) when (e is not OperationCanceledException) { } } if (d == null) continue;
            var parts = d.All<MeshObj>().Where(m => IsPart(m) && m.Drift == null && m.Mesh.Count > 0).ToList(); if (parts.Exists(m => m.Hidden)) parts.RemoveAll(m => Dark(m) is { } x ? x != night : m.Hidden != other && !IsHill(m)); if (night && parts.Exists(m => IsHill(m) && Dark(m) == true)) parts.RemoveAll(m => IsHill(m) && Dark(m) != true); parts = [.. parts.GroupBy(m => m.Model).Select(g => g.First())]; if (parts.Find(m => m.Role == Role.Sky) is not { } dome) continue;
            parts = parts.ConvertAll(m => Lit(m, d, st!)); dome = parts.Find(m => m.Role == Role.Sky)!; var p = new Dictionary<uint, TexEntry>(); foreach (var c in parts.SelectMany(m => m.Mesh.Tex.Take(m.Mesh.Count)).Distinct()) if (d.Textures.TryGetValue(c, out var e)) p[c] = e; var floors = d.All<PlaceObj>().Where(x => !x.Hidden).Select(x => x.P.Pos.Y).Order().ToList();
            var s = new GameSky { Stage = w[0], Id = w[0] + (night ? "_n" : "_d"), Night = night, Parts = parts, Pictures = p, Sun = other && dark != null ? dark.Sun : d.Sun, Look = other && dark != null ? dark.Look : d.Look, Floor = floors.Count > 0 ? floors[floors.Count / 2] : 0 };
            s.Face = s.Parts.Where(m => m == dome).SelectMany(m => m.Mesh.Tex.Take(m.Mesh.Count)).Select(c => p.GetValueOrDefault(c)?.Pic).FirstOrDefault(x => x != null); if (night && !other) dark ??= s;
            // several stages share their pictures: one of them is enough
            static ulong Sum(Picture x) { ulong h = 14695981039346656037; foreach (var v in x.Rgba) h = (h ^ v) * 1099511628211; return h; } if (seen.Add(string.Join(" ", parts.Where(m => m == dome || IsHill(m)).SelectMany(m => m.Mesh.Tex.Take(m.Mesh.Count)).Distinct().Where(p.ContainsKey).Select(c => Sum(p[c].Pic)).Order()))) o.Add(s);
        }
        return o;
    }
    /// <summary>The same with a light file of its own: what the lamps of its stage give.</summary>
    static MeshObj Lit(MeshObj m, MapDoc d, Stage st)
    {
        var q = (MeshObj)m.Copy(); string tail = m.Model!.EndsWith("_n") ? "_sky_n.lt2" : "_sky_d.lt2"; var own = m.Lamp == 0 ? m.Role == Role.Sky ? st.All().FirstOrDefault(f => f.name.EndsWith(tail)).data : null : st.All().FirstOrDefault(f => f.name.EndsWith(".lt2") && Hash.Str24(f.name[..^4]) == m.Lamp).data; if (own != null || !m.Mesh.Mode.Take(m.Mesh.Count).All(x => (x & Draw.Unlit) != 0)) q.Glow = own ?? new LightSet { SunDir = d.Sun.SunDir, Sun = d.Sun.Sun, Ambient = d.Sun.Ambient }.Write(); return q;
    }
    /// <summary>Whether the name says that it belongs to the night or to the day.</summary>
    static bool? Dark(MeshObj m) => m.Model is not { } n ? null : n.EndsWith("_n") || n.Contains("_b_moon") || n.Contains("_b_star") ? true : n.EndsWith("_d") || n.Contains("_b_sun") ? false : null;

    /// <summary>Puts the sky round the map in place of the one that is there. light: with the sun or moon light and the fog of its stage. hills: with the scenery behind.</summary>
    public static MeshObj? Put(MapDoc d, GameSky s, bool light, bool hills)
    {
        foreach (var m in d.All<MeshObj>().Where(IsPart).ToList()) d.Remove(m.Id); var box = Box.Empty; foreach (var m in d.All<MeshObj>().Where(m => m.Role == Role.Level)) box.Add(m.Bounds()); if (box.IsEmpty) foreach (var c in d.All<ColObj>()) box.Add(c.Bounds());
        var dome = s.Parts.First(m => m.Role == Role.Sky); var b = dome.Bounds(); double wide = box.IsEmpty ? 0 : Math.Max(box.Size.X, box.Size.Z) / 2, reach = Math.Max(1, Math.Min(b.Size.X, b.Size.Z) / 2), more = Math.Max(1, wide * 1.35 / reach); var from = dome.Pos; from.Y = (float)s.Floor; var at = box.IsEmpty ? Vector3.Zero : box.Center.F;
        var floors = d.All<PlaceObj>().Where(x => !x.Hidden).Select(x => x.P.Pos.Y).Order().ToList(); at.Y = (float)(floors.Count > 0 ? floors[floors.Count / 2] : box.IsEmpty ? 0 : box.Lo.Y); MeshObj? first = null; var codes = new Dictionary<uint, uint>();
        foreach (var (c, e) in s.Pictures) { uint n = Hash.Str24($"sky_{s.Id}_{c:x6}"); codes[c] = n; d.SetTexture(n, e.Pic, "sky_" + s.Id + "_" + codes.Count, e.Colors); }
        int k = 0; foreach (var p in s.Parts)
        {
            k++; if (!hills && IsHill(p)) continue; var q = (MeshObj)p.Copy(); q.Id = 0; q.Mesh = p.Mesh.Clone(); for (int i = 0; i < q.Mesh.Count; i++) if (codes.TryGetValue(q.Mesh.Tex[i], out var n)) q.Mesh.Tex[i] = n;
            q.Hidden = false; q.Record = -1; q.Original = false; q.Lamp = 0; q.Key = null; q.Seat = 0; q.Model = $"sky_{s.Id}_{k}"; q.Pos = at + (p.Pos - from) * (float)more; q.Scale = p.Scale * (float)more; if (IsHill(p) && !box.IsEmpty) { var mt = q.Matrix; double free = Math.Sqrt(box.Size.X * box.Size.X + box.Size.Z * box.Size.Z) / 2 + 2000; var m = q.Mesh; q.Mesh = m.Where(t => Near(Vector3.Transform(m.P[3 * t], mt) - at, Vector3.Transform(m.P[3 * t + 1], mt) - at, Vector3.Transform(m.P[3 * t + 2], mt) - at) > free); if (q.Mesh.Count == 0) continue; } q.Touch(); d.Add(q); if (p == dome) first = q;
        }
        double end = (reach + Math.Abs(b.Size.Y)) * more; if (light) { d.Sun = new LightSet { SunDir = s.Sun.SunDir, Sun = [.. s.Sun.Sun], Ambient = [.. s.Sun.Ambient] }; d.Look = s.Look with { Far = Math.Max(s.Look.Far, end) }; d.Dirty |= Part.Light; } else d.Look = d.Look with { Far = Math.Max(d.Look.Far, end) }; d.Dirty |= Part.Look | Part.Script; return first;
    }

    /// <summary>How near a triangle comes to the middle, seen from above: hills must not stand in the map.</summary>
    static double Near(Vector3 a, Vector3 b, Vector3 c)
    {
        static double Side(Vector3 p, Vector3 q) => (double)p.X * q.Z - (double)p.Z * q.X; double x = Side(a, b), y = Side(b, c), z = Side(c, a); if (x >= 0 && y >= 0 && z >= 0 || x <= 0 && y <= 0 && z <= 0) return 0;
        static double Edge(Vector3 p, Vector3 q) { double dx = q.X - p.X, dz = q.Z - p.Z, l = dx * dx + dz * dz, t = l > 0 ? Math.Clamp(-(p.X * dx + p.Z * dz) / l, 0, 1) : 0; return Math.Sqrt((p.X + t * dx) * (p.X + t * dx) + (p.Z + t * dz) * (p.Z + t * dz)); } return Math.Min(Edge(a, b), Math.Min(Edge(b, c), Edge(c, a)));
    }
}
