// SPDX-License-Identifier: GPL-2.0-or-later
using System.Numerics;
using System.Text;
using System.Text.Json.Nodes;
using Raxa.Core.Formats;
using Raxa.Core.Scene;
using File = System.IO.File;

namespace Raxa.Core.Exchange;

/// <summary>Writes the map for Blender and other programs, in metres. Names carry what the formats cannot hold; Imported reads them back.</summary>
public static class Export
{
    public sealed class Options { public bool Models = true, Collision, Zones, Places, Props; }

    internal static string MatName(uint tex, Draw m) { var s = "x" + tex.ToString("x6"); if ((m & Draw.Decal) != 0) s += "+decal"; if ((m & Draw.Cutout) != 0) s += "+cut"; if ((m & Draw.Unlit) != 0) s += "+unlit"; if ((m & Draw.OneSide) != 0) s += "+one"; if ((m & Draw.Late) != 0) s += "+late"; if ((m & Draw.Clear) != 0) s += "+clear"; return s; }
    sealed record Prim(string Mat, uint Tex, Draw Mode, List<int> Tris);
    static List<Prim> Prims(Soup s) => Enumerable.Range(0, s.Count).GroupBy(t => (s.Tex[t], s.Mode[t])).Select(g => new Prim(MatName(g.Key.Item1, g.Key.Item2), g.Key.Item1, g.Key.Item2, [.. g])).ToList();

    public static byte[] Glb(MapDoc d, Options o)
    {
        var bin = new Buf(); var views = new JsonArray(); var acc = new JsonArray(); var meshes = new JsonArray(); var nodes = new JsonArray(); var mats = new JsonArray(); var images = new JsonArray(); var texs = new JsonArray(); var root = new JsonArray(); var matAt = new Dictionary<string, int>(); var picAt = new Dictionary<uint, int>();
        int View(ReadOnlySpan<byte> b, int target = 0) { bin.Pad(4); var v = new JsonObject { ["buffer"] = 0, ["byteOffset"] = bin.Length, ["byteLength"] = b.Length }; if (target != 0) v["target"] = target; bin.Add(b); views.Add(v); return views.Count - 1; }
        int Acc(Buf b, int count, string type, JsonArray? min = null, JsonArray? max = null) { var a = new JsonObject { ["bufferView"] = View(b.Span, 34962), ["componentType"] = 5126, ["count"] = count, ["type"] = type }; if (min != null) { a["min"] = min; a["max"] = max; } acc.Add(a); return acc.Count - 1; }
        int Mat(string name, uint tex, Draw mode, float[]? color = null)
        {
            if (matAt.TryGetValue(name, out int i)) return i; var pbr = new JsonObject { ["metallicFactor"] = 0, ["roughnessFactor"] = 1 }; if (color != null) pbr["baseColorFactor"] = new JsonArray(color[0], color[1], color[2], color[3]);
            if (color == null && d.Textures.TryGetValue(tex, out var e)) { if (!picAt.TryGetValue(tex, out int p)) { images.Add(new JsonObject { ["bufferView"] = View(PictureFile.Png(e.Pic)), ["mimeType"] = "image/png", ["name"] = "x" + tex.ToString("x6") }); texs.Add(new JsonObject { ["source"] = images.Count - 1 }); picAt[tex] = p = texs.Count - 1; } pbr["baseColorTexture"] = new JsonObject { ["index"] = p }; }
            var m = new JsonObject { ["name"] = name, ["pbrMetallicRoughness"] = pbr, ["doubleSided"] = (mode & (Draw.Cutout | Draw.OneSide)) == Draw.Cutout || color != null }; if ((mode & Draw.Cutout) != 0) { m["alphaMode"] = "MASK"; m["alphaCutoff"] = .5; } else if ((mode & (Draw.Late | Draw.Decal)) != 0 || color != null) m["alphaMode"] = "BLEND"; mats.Add(m); matAt[name] = mats.Count - 1; return mats.Count - 1;
        }
        JsonObject Prim(int n, Func<int, Vector3> P, Func<int, Vector3>? N, Func<int, Vector2>? U, Func<int, Vector4>? C, int mat)
        {
            var p = new Buf(); var lo = new Vector3(float.MaxValue); var hi = -lo; for (int i = 0; i < n; i++) { var v = P(i) / 1000; lo = Vector3.Min(lo, v); hi = Vector3.Max(hi, v); p.F32(v.X).F32(v.Y).F32(v.Z); } var at = new JsonObject { ["POSITION"] = Acc(p, n, "VEC3", new(lo.X, lo.Y, lo.Z), new(hi.X, hi.Y, hi.Z)) };
            if (N != null) { var b = new Buf(); for (int i = 0; i < n; i++) { var v = N(i); v = v.LengthSquared() > 1e-9f ? Vector3.Normalize(v) : Vector3.UnitY; b.F32(v.X).F32(v.Y).F32(v.Z); } at["NORMAL"] = Acc(b, n, "VEC3"); } if (U != null) { var b = new Buf(); for (int i = 0; i < n; i++) { var v = U(i); b.F32(v.X).F32(v.Y); } at["TEXCOORD_0"] = Acc(b, n, "VEC2"); } if (C != null) { var b = new Buf(); for (int i = 0; i < n; i++) { var v = C(i); b.F32(v.X).F32(v.Y).F32(v.Z).F32(v.W); } at["COLOR_0"] = Acc(b, n, "VEC4"); }
            return new JsonObject { ["attributes"] = at, ["material"] = mat };
        }
        void Node(string name, JsonArray? prims, Vector3 pos, Quaternion? rot = null, Vector3? scale = null) { var n = new JsonObject { ["name"] = name }; if (prims != null) { meshes.Add(new JsonObject { ["name"] = name, ["primitives"] = prims }); n["mesh"] = meshes.Count - 1; } if (pos != Vector3.Zero) n["translation"] = new JsonArray(pos.X / 1000, pos.Y / 1000, pos.Z / 1000); if (rot is { } r && !r.IsIdentity) n["rotation"] = new JsonArray(r.X, r.Y, r.Z, r.W); if (scale is { } s && s != Vector3.One) n["scale"] = new JsonArray(s.X, s.Y, s.Z); nodes.Add(n); root.Add(nodes.Count - 1); }
        foreach (var m in d.All<MeshObj>())
        {
            if (m.Mesh.Count == 0 || !(m.Role is Role.Level or Role.Guide ? o.Models : o.Props)) continue; var s = m.Mesh; bool soft = s.C != null; for (int i = 0; i < 3 * s.Count && !soft; i++) soft = s.A[i] < 254; var pr = new JsonArray();
            foreach (var g in Prims(s)) { var l = g.Tris; pr.Add(Prim(3 * l.Count, i => s.P[3 * l[i / 3] + i % 3], i => s.N[3 * l[i / 3] + i % 3], i => s.UV[3 * l[i / 3] + i % 3], soft ? i => { int k = 3 * l[i / 3] + i % 3; var c = s.C?[k] ?? Vector3.One; return new(c, s.A[k] / 255); } : null, Mat(g.Mat, g.Tex, g.Mode))); }
            Node(m.Name, pr, m.Pos, m.Rot, m.Scale);
        }
        if (o.Collision) foreach (var c in d.All<ColObj>()) { if (c.Faces.Count == 0 || c.From == -1) continue; var pr = new JsonArray(); foreach (var g in c.Faces.GroupBy(f => (f.Mat, f.Hash))) { var v = new List<Vector3>(); foreach (var f in g) for (int k = 1; k + 1 < f.V.Length; k++) { v.Add(f.V[0].F); v.Add(f.V[k].F); v.Add(f.V[k + 1].F); } pr.Add(Prim(v.Count, i => v[i], i => Vector3.Cross(v[i / 3 * 3 + 1] - v[i / 3 * 3], v[i / 3 * 3 + 2] - v[i / 3 * 3]), null, null, Mat($"col_{g.Key.Mat:x8}_{g.Key.Hash:x6}", 0, 0, ColColor(g.Key.Mat)))); } Node("col_" + c.Name, pr, Vector3.Zero); }
        if (o.Zones)
        {
            var cube = new ShapeSpec(ShapeKind.Box) { W = 2000, H = 2000, D = 2000, Detail = 1e9 }.Make(); for (int i = 0; i < 3 * cube.Count; i++) cube.P[i].Y -= 1000;
            foreach (var z in d.All<ZoneObj>()) Node($"zone_{ZoneKind.Key(z.Z.Id)?[5..] ?? (z.Z.Id & 0xFFFFFF).ToString("x6")}", [Prim(3 * cube.Count, i => cube.P[i], i => cube.N[i], null, null, Mat("zone", 0, 0, [1, .7f, .1f, .25f]))], z.Z.Center.F, Quaternion.CreateFromAxisAngle(Vector3.UnitY, (float)(z.Yaw!.Value * Math.PI / 180)), (z.Z.Half / 1000).F);
        }
        if (o.Places) foreach (var p in d.All<PlaceObj>()) if (!p.Hidden) Node($"place_{p.P.Name:x6} {p.Name}", null, p.P.Pos.F, Quaternion.CreateFromAxisAngle(Vector3.UnitY, (float)((p.Yaw ?? 0) * Math.PI / 180)));
        var j = new JsonObject { ["asset"] = new JsonObject { ["version"] = "2.0", ["generator"] = "RAXA" }, ["scene"] = 0, ["scenes"] = new JsonArray(new JsonObject { ["nodes"] = root }), ["nodes"] = nodes }; if (meshes.Count > 0) { j["meshes"] = meshes; j["materials"] = mats; j["accessors"] = acc; } if (images.Count > 0) { j["images"] = images; j["textures"] = texs; }
        bin.Pad(4); if (views.Count > 0) { j["bufferViews"] = views; j["buffers"] = new JsonArray(new JsonObject { ["byteLength"] = bin.Length }); }
        var json = Encoding.UTF8.GetBytes(j.ToJsonString()).ToList(); while (json.Count % 4 != 0) json.Add(32); var w = new Buf(); w.U32(0x46546C67).I32(2).I32(12 + 8 + json.Count + 8 + bin.Length).I32(json.Count).U32(0x4E4F534A).Add(json.ToArray()).I32(bin.Length).U32(0x004E4942).Add(bin.Span); return w.ToArray();
    }

    public static float[] ColColor(uint m)
    {
        m &= 0xFFFFFF; return m switch { Surface.Floor => [.30f, .72f, .42f, .6f], Surface.Wall => [.36f, .56f, .86f, .6f], Surface.Fence => [.86f, .74f, .30f, .6f], Surface.BulletsOnly => [.72f, .42f, .78f, .6f], Surface.CrawlDoor => [.95f, .55f, .15f, .6f], Surface.Rim => [.95f, .30f, .25f, .6f], _ => Surface.Holds(m) ? [.50f, .62f, .66f, .6f] : [.62f, .52f, .66f, .6f] };
    }

    /// <summary>.obj + .mtl + pictures in a folder.</summary>
    public static void Obj(MapDoc d, Options o, string path)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(path))!; var stem = Path.GetFileNameWithoutExtension(path); Directory.CreateDirectory(Path.Combine(dir, stem + "_textures")); var c = System.Globalization.CultureInfo.InvariantCulture; using var w = new StreamWriter(path); using var m = new StreamWriter(Path.Combine(dir, stem + ".mtl")); w.WriteLine("# RAXA"); w.WriteLine($"mtllib {stem}.mtl"); int at = 1; var mats = new HashSet<string>();
        void Mtl(string n, uint tex) { if (!mats.Add(n)) return; m.WriteLine($"newmtl {n}"); m.WriteLine("Kd 1 1 1"); if (d.Textures.TryGetValue(tex, out var e)) { var f = $"{stem}_textures/x{tex:x6}.png"; File.WriteAllBytes(Path.Combine(dir, f), PictureFile.Png(e.Pic)); m.WriteLine($"map_Kd {f}"); } m.WriteLine(); }
        void Tri(Soup s, int t) { for (int k = 0; k < 3; k++) { var p = s.P[3 * t + k] / 1000; var n = s.N[3 * t + k]; var u = s.UV[3 * t + k]; w.WriteLine(string.Create(c, $"v {p.X:0.#####} {p.Y:0.#####} {p.Z:0.#####}")); w.WriteLine(string.Create(c, $"vt {u.X:0.#####} {1 - u.Y:0.#####}")); w.WriteLine(string.Create(c, $"vn {n.X:0.####} {n.Y:0.####} {n.Z:0.####}")); } w.WriteLine($"f {at}/{at}/{at} {at + 1}/{at + 1}/{at + 1} {at + 2}/{at + 2}/{at + 2}"); at += 3; }
        foreach (var i in d.All<MeshObj>()) { if (i.Mesh.Count == 0 || !(i.Role is Role.Level or Role.Guide ? o.Models : o.Props)) continue; var s = i.World(); w.WriteLine($"o {i.Name.Replace(' ', '_')}"); foreach (var g in Prims(s)) { Mtl(g.Mat, g.Tex); w.WriteLine($"usemtl {g.Mat}"); foreach (var t in g.Tris) Tri(s, t); } }
        if (o.Collision) foreach (var i in d.All<ColObj>()) { if (i.From == -1) continue; w.WriteLine($"o col_{i.Name.Replace(' ', '_')}"); foreach (var g in i.Faces.GroupBy(f => (f.Mat, f.Hash))) { var n = $"col_{g.Key.Mat:x8}_{g.Key.Hash:x6}"; Mtl(n, 0); w.WriteLine($"usemtl {n}"); foreach (var f in g) { foreach (var p in f.V) w.WriteLine(string.Create(c, $"v {p.X / 1000:0.#####} {p.Y / 1000:0.#####} {p.Z / 1000:0.#####}")); w.WriteLine("f " + string.Join(' ', Enumerable.Range(at, f.V.Length))); at += f.V.Length; } } }
    }

    public static byte[] Fbx(MapDoc d, Options o) => FbxWriter.Write(d, o);
}
