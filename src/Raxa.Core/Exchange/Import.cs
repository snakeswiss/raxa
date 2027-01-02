// SPDX-License-Identifier: GPL-2.0-or-later
using System.Diagnostics;
using System.Numerics;
using Raxa.Core.Formats;
using Raxa.Core.Scene;
using Silk.NET.Assimp;
using AiMesh = Silk.NET.Assimp.Mesh;
using File = System.IO.File;

namespace Raxa.Core.Exchange;

/// <summary>What a file or folder holds, before anything of it goes into the map.</summary>
public sealed class Imported
{
    public sealed class Model { public string Name = ""; public Soup Mesh = new(); public bool Take = true; public Vector3 Pos; public Quaternion Rot = Quaternion.Identity; public Vector3 Scale = Vector3.One; }
    public string Source = "";
    public readonly List<Model> Models = [];
    public readonly Dictionary<uint, TexEntry> Pictures = [];
    public readonly List<(string name, ColFace face)> Collision = [];
    public readonly List<ColZone> Zones = [];
    public readonly List<ColPlace> Places = [];
    public LightSet? Lights;
    public List<uint> Sounds = [];
    /// <summary>World units a file unit; 1000 when the file is in metres.</summary>
    public double Scale = 1;
    public bool ZUp;
    public readonly List<string> Notes = [];
    /// <summary>Pictures that the file names and that were not found.</summary>
    public readonly List<string> Missing = [];
    /// <summary>Where the user said that the pictures are.</summary>
    public List<string> More = [];
    public int Faces => Models.Where(m => m.Take).Sum(m => m.Mesh.Count);
    public Box Bounds() { var b = Box.Empty; foreach (var m in Models) if (m.Take) { var o = new MeshObj { Mesh = m.Mesh, Pos = m.Pos, Rot = m.Rot, Scale = m.Scale }; b.Add(o.Bounds()); } if (b.IsEmpty) foreach (var (_, f) in Collision) foreach (var p in f.V) b.Add(p); return b; }

    void AddPicture(uint code, Picture p, string name, int colors = 16) => Pictures.TryAdd(code & 0xFFFFFF, new TexEntry { Code = code & 0xFFFFFF, Pic = p, Name = name, Colors = colors, Changed = true });

    // ---------------------------------------------------------------- entry
    public static readonly string[] SceneEndings = [".fbx", ".glb", ".gltf", ".obj", ".dae", ".blend", ".3ds", ".ply", ".stl", ".x3d", ".ase", ".lwo", ".ac", ".x"];
    public static readonly string[] GameEndings = [".mdp", ".mdl", ".mdc", ".mdb", ".kms", ".kmd", ".rcm", ".mdn", ".geom", ".lt2", ".txp", ".tri", ".txn", ".dar", ".qar", ".dlz", ".dld"];
    public static readonly string[] DiscEndings = [".bin", ".img", ".iso", ".dat", ".dir"];
    static string Ext(string p) => Path.GetExtension(p).ToLowerInvariant();
    public static bool Known(string p) => Ext(p) == ".zip" || SceneEndings.Contains(Ext(p)) || GameEndings.Contains(Ext(p)) || PictureFile.Is(p);

    /// <param name="more">Folders, ZIP files or pictures in which the pictures of the model are.</param>
    public static Imported Open(string path, string? blender = null, IEnumerable<string>? more = null)
    {
        var o = new Imported { Source = path, More = [.. more ?? []] };
        if (Directory.Exists(path)) { var l = Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories).Take(20000).ToList(); if (!l.Exists(f => GameEndings.Contains(Ext(f))) && MainScene(l, o) is { } m) o.Load(m, blender); else o.Game(l, null); return o; }
        var e = Ext(path); if (e == ".zip") { o.Zip(path, blender); return o; } if (SceneEndings.Contains(e)) { o.Load(path, blender); return o; }
        if (PictureFile.Is(path)) { var p = PictureFile.Read(path); var n = Path.GetFileNameWithoutExtension(path); o.AddPicture(CodeOf(n), p, n); return o; }
        var dir = Path.GetDirectoryName(Path.GetFullPath(path))!; var near = Directory.EnumerateFiles(dir).Where(f => f != Path.GetFullPath(path) && (Ext(f) is ".txp" or ".tri" or ".txn" or ".dld" or ".dlz" or ".pcx" || Path.GetFileName(f) == "cache.qar")).Take(3000).ToList(); near.Insert(0, Path.GetFullPath(path)); o.Game(near, Path.GetFullPath(path)); return o;
    }

    void Load(string path, string? blender) { if (Ext(path) == ".blend") Blend(path, blender); else Scene(path, new PictureFinder(path, More)); }

    /// <summary>The model of a folder. The same model is often there in more than one format.</summary>
    static string? MainScene(List<string> files, Imported o)
    {
        string[] rank = [".fbx", ".glb", ".gltf", ".obj", ".dae", ".blend"]; var l = files.Where(f => SceneEndings.Contains(Ext(f)) && !Path.GetFileName(f).StartsWith('.')).ToList(); if (l.Count == 0) return null;
        var one = l.GroupBy(f => Path.GetFileNameWithoutExtension(f), StringComparer.OrdinalIgnoreCase).Select(g => g.MinBy(f => Array.IndexOf(rank, Ext(f)) is >= 0 and var i ? i : 99)!).OrderByDescending(f => new FileInfo(f).Length).ToList();
        if (one.Count > 1) o.Notes.Add(Tr.T("{0} models are in it, this one was taken: {1}", one.Count, Path.GetFileName(one[0]))); return one[0];
    }

    void Zip(string path, string? blender)
    {
        var tmp = Path.Combine(Path.GetTempPath(), $"raxa_{Guid.NewGuid():N}"); Directory.CreateDirectory(tmp);
        try
        {
            Unpack(path, tmp); foreach (var z in Directory.EnumerateFiles(tmp, "*.zip", SearchOption.AllDirectories).Take(20).ToList()) Unpack(z, z + ".d");
            var l = Directory.EnumerateFiles(tmp, "*", SearchOption.AllDirectories).Take(20000).ToList();
            if (MainScene(l, this) is { } m) { More.Add(tmp); try { Load(m, blender); } finally { More.Remove(tmp); } return; }
            if (l.Exists(f => GameEndings.Contains(Ext(f)))) { Game(l, null); return; }
            foreach (var f in l.Where(PictureFile.Is)) Try(Path.GetFileName(f), () => { var n = Path.GetFileNameWithoutExtension(f); AddPicture(CodeOf(n), PictureFile.Read(f), n); });
        }
        finally { try { Directory.Delete(tmp, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }
    }

    static void Unpack(string zip, string dir)
    {
        try
        {
            using var z = System.IO.Compression.ZipFile.OpenRead(zip); if (z.Entries.Count > 50000 || z.Entries.Sum(e => e.Length) > 4L << 30) throw new MapError("this ZIP file is too big");
            System.IO.Compression.ZipFileExtensions.ExtractToDirectory(z, dir, true);
        }
        catch (Exception e) when (e is InvalidDataException or IOException or NotSupportedException) { throw new MapError("this file is damaged or of a kind that RAXA does not know"); }
    }

    /// <summary>One stage of a disc image of Metal Gear Solid 1 or 2, or of a stage file of the fourth game. Of the first game the map is what has collision beside it; people and things stay unticked.</summary>
    public static Imported OpenDisc(string path, string stage)
    {
        using var d = OldDisc.Open(path) ?? throw new MapError("this file is damaged or of a kind that RAXA does not know"); var l = d.Files(stage); var o = new Imported { Source = stage }; o.Game(l.ConvertAll(m => (m.Name, m.Data, m.Name[^4..] is ".kmd" or ".kms" or ".mdn")));
        o.Models.RemoveAll(m => m.Mesh.Count <= 2); var map = l.Where(m => m.Name.EndsWith(".hzm")).Select(m => m.Name[..^4]).ToHashSet(); if (o.Models.Exists(m => map.Contains(m.Name))) foreach (var m in o.Models) m.Take = map.Contains(m.Name); if (d is Ps3Stages) foreach (var m in o.Models) m.Take = Wide(m.Mesh); return o;
    }

    /// <summary>Part of a map: bigger than a thing or away from the middle, and no far sky.</summary>
    static bool Wide(Soup s) { var a = new Vector3(1e9f); var b = -a; for (int i = 0; i < 3 * s.Count; i++) { a = Vector3.Min(a, s.P[i]); b = Vector3.Max(b, s.P[i]); } var z = b - a; float m = Math.Max(z.X, Math.Max(z.Y, z.Z)); return m < 1e6f && (m > 10000 || ((a + b) / 2).Length() > 5000); }

    /// <summary>Name word of a picture: exported ones carry it as x123456.</summary>
    public static uint CodeOf(string name) { int i = name.IndexOf('+'); if (i > 0) name = name[..i]; return HasCode(name, out var v) ? v : Hash.Str24(name); }
    static bool HasCode(string name, out uint code) { code = 0; return name.Length >= 7 && name[0] == 'x' && uint.TryParse(name.AsSpan(1, 6), System.Globalization.NumberStyles.HexNumber, null, out code) && (name.Length == 7 || name[7] is '.' or '_' or '+'); }

    // ---------------------------------------------------------------- files of the games
    void Game(List<string> files, string? only)
    {
        var all = new List<(string name, byte[] data, bool main)>(); void Add(string n, byte[] d, bool main, int depth)
        {
            var x = Ext(n);
            if (depth < 3 && (x is ".dar" or ".qar") && Archive(n, d) is { } l) { foreach (var m in l) Add(m.Name, m.Data, main, depth + 1); return; }
            all.Add((n, d, main));
        }
        foreach (var f in files) { var i = new FileInfo(f); if (i.Length is 0 or > 400 << 20) continue; if (!GameEndings.Contains(Ext(f)) && Ext(f) != ".pcx" && only != f) continue; Add(Path.GetFileName(f), File.ReadAllBytes(f), only == null || only == f, 0); }
        Game(all);
    }

    /// <summary>16 bit word of a picture name; discs keep only the word, as in h1a2b.</summary>
    static uint Word16(string n) => n.Length == 5 && n[0] == 'h' && uint.TryParse(n.AsSpan(1), System.Globalization.NumberStyles.HexNumber, null, out var v) ? v : Kmd.NameHash(n);

    void Game(List<(string name, byte[] data, bool main)> all)
    {
        var by16 = new Dictionary<uint, uint>(); var blobs = new List<Mgs4.Blob>(); var lists = new List<(string, byte[])>();
        foreach (var (n, d, _) in all)
            Try(n, () =>
            {
                switch (Ext(n))
                {
                    case ".txp": foreach (var (c, p) in Txp.Read(d)) AddPicture(c, p, c.ToString("x6")); break;
                    case ".tri": foreach (var (c, p) in Tri.Read(d)) AddPicture(c, p, c.ToString("x6")); break;
                    case ".pcx": { var nm = Path.GetFileNameWithoutExtension(n); var p = PictureFile.Read(d, nm); uint c = Hash.Str24(nm); AddPicture(c, p, nm); by16[Word16(nm)] = c; break; }
                    case ".dlz": if (Mgs4.IsSegs(d)) blobs.AddRange(Mgs4.Dld(Mgs4.Unpack(d), d[0] == 's')); else throw new MapError("still encrypted: decrypt the stage first"); break;
                    case ".dld": { var u = Mgs4.IsSegs(d) ? Mgs4.Unpack(d) : d; blobs.AddRange(Mgs4.Dld(u, u.Length > 0x20 && new Bin(u, true).I32(16) is > 0 and < 1 << 27)); break; }
                    case ".txn": lists.Add((n, d)); break;
                }
            });
        var look = blobs.ToLookup(x => (x.Id, x.Entry)); foreach (var (n, d) in lists) Try(n, () => { bool big = new Bin(d, true).I32(8) is >= 0 and < 20000; foreach (var (c, p) in Mgs4.Txn(d, big, look)) AddPicture(c, p, c.ToString("x6"), 256); });
        var once = new HashSet<(uint, int)>(); var kms = new Dictionary<Model, bool>();
        foreach (var (n, d, main) in all.Where(a => a.main))
            Try(n, () =>
            {
                if (d.Length > 64 && !once.Add((Hash.Crc32(d), d.Length))) return;
                Soup? s = null; var x = Ext(n);
                if (Mdp.Is(d)) s = new Mdp(d).Faces; else if (Ps2Model.IsMdl(d)) s = Ps2Model.Mdl(d); else if (Mgs4.IsMdn(d)) s = Mgs4.Mdn(d); else if (x == ".kms" && Ps2Model.IsKms(d)) s = Ps2Model.Kms(d); else if (x == ".rcm" && Ps2Model.IsRcm(d)) s = Ps2Model.Rcm(d);
                else if (x == ".kmd" && Kmd.Is(d)) { s = Kmd.Read(d); for (int t = 0; t < s.Count; t++) if (by16.TryGetValue(s.Tex[t], out var c)) s.Tex[t] = c; }
                else if (Geom.Is(d)) { var g = new Geom(d); foreach (var f in g.Faces) Collision.Add((Path.GetFileNameWithoutExtension(n), f)); Zones.AddRange(g.Zones); if (Sounds.Count == 0) Sounds = [.. g.Sounds]; }
                else if (x == ".lt2") Lights ??= LightSet.Read(d); else if (GameEndings.Contains(x) && x is ".mdn" or ".mdl" or ".kms" or ".kmd" or ".geom" or ".mdp") throw new MapError("still encrypted, or of a kind that RAXA does not know");
                if (s is { Count: > 0 }) { Models.Add(new Model { Name = Path.GetFileNameWithoutExtension(n), Mesh = s }); if (x == ".kms") kms[Models[^1]] = Ps2Model.KmsMap(d); }
            });
        if (Models.Count > 1) { int top = Models.Max(m => m.Mesh.Count); foreach (var m in Models) m.Take = m.Mesh.Count * 20 >= top || Models.Count < 6; if (kms.Count == Models.Count && kms.ContainsValue(true)) foreach (var m in Models) m.Take = kms[m]; }
        // faces whose picture has holes
        foreach (var m in Models) for (int t = 0; t < m.Mesh.Count; t++) if (m.Mesh.Mode[t] == Draw.Solid && Pictures.TryGetValue(m.Mesh.Tex[t], out var p) && Holes(p)) m.Mesh.Mode[t] = Draw.Cutout;
    }
    readonly Dictionary<uint, bool> _holes = [];
    bool Holes(TexEntry e) { if (!_holes.TryGetValue(e.Code, out var h)) _holes[e.Code] = h = e.Pic.HasHoles; return h; }

    List<Member>? Archive(string n, byte[] d)
    {
        foreach (var f in Ext(n) == ".qar" ? new Func<List<Member>>[] { () => Qar.Read(d), () => Qar.Read(d, true) } : [() => Dar.Read(d, out _), () => Dar.Read(d, out _, true), () => PcDar.Read(d)])
            try { var l = f(); if (l.Count > 0) return l; } catch (Exception e) when (e is FormatException or ArgumentException or IndexOutOfRangeException or OverflowException) { }
        Notes.Add(n + ": " + Tr.T("still encrypted, or of a kind that RAXA does not know")); return null;
    }

    void Try(string n, Action a) { try { a(); } catch (Exception e) when (e is FormatException or ArgumentException or IndexOutOfRangeException or InvalidDataException or OverflowException) { Notes.Add(n + ": " + Tr.Why(e)); } }

    // ---------------------------------------------------------------- Blender, FBX, glTF ...
    /// <summary>The Blender program on this computer, or null.</summary>
    public static string? FindBlender()
    {
        var env = Environment.GetEnvironmentVariable("BLENDER"); if (env != null && File.Exists(env)) return env; var l = new List<string>();
        foreach (var p in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator)) if (p.Length > 0) l.Add(Path.Combine(p, OperatingSystem.IsWindows() ? "blender.exe" : "blender"));
        if (OperatingSystem.IsWindows()) foreach (var root in new[] { @"C:\Program Files\Blender Foundation", @"C:\Program Files (x86)\Steam\steamapps\common\Blender" }) if (Directory.Exists(root)) { l.Add(Path.Combine(root, "blender.exe")); foreach (var d in Directory.GetDirectories(root).OrderDescending()) l.Add(Path.Combine(d, "blender.exe")); }
        l.AddRange(["/usr/bin/blender", "/snap/bin/blender", "/var/lib/flatpak/exports/bin/org.blender.Blender"]); return l.Find(File.Exists);
    }

    void Blend(string path, string? blender)
    {
        blender ??= FindBlender(); if (blender == null) throw new MapError("A .blend file needs Blender on this computer. Install it or choose it in the settings, or export a .glb from Blender (File, Export, glTF 2.0) and open that.");
        var tmp = Path.Combine(Path.GetTempPath(), $"raxa_{Guid.NewGuid():N}.glb"); var script = tmp + ".py"; var list = tmp + ".txt"; File.WriteAllText(script, BlendScript);
        try
        {
            var i = new ProcessStartInfo(blender) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true }; foreach (var a in new[] { "--background", "--factory-startup", path, "--python-exit-code", "3", "--python", script, "--", tmp, list }) i.ArgumentList.Add(a);
            using var p = Process.Start(i)!; var log = p.StandardOutput.ReadToEndAsync(); var err = p.StandardError.ReadToEndAsync(); if (!p.WaitForExit(300000)) { p.Kill(true); throw new MapError("Blender took too long"); }
            if (!File.Exists(tmp)) throw new MapError("Blender could not export the file: {0}", (err.Result + log.Result).Trim().Split('\n').LastOrDefault() ?? "");
            var wanted = new Dictionary<string, string>(); if (File.Exists(list)) foreach (var l in File.ReadLines(list)) if (l.Split('\t') is [var m, var f]) wanted[m] = f; Scene(tmp, new PictureFinder(path, More), wanted);
        }
        finally { File.Delete(tmp); File.Delete(script); File.Delete(list); }
    }

    /// <summary>Every material gets its colour picture straight on one shader, which is what a GLB file can hold. Pictures that are not where the file says go into the list.</summary>
    const string BlendScript = """
import bpy, os, sys
out, listing = sys.argv[-2:]
GOOD = ('Base Color', 'Color', 'Emission Color', 'Emission')
BAD = ('Normal', 'Roughness', 'Metallic', 'Specular', 'Height', 'Displacement', 'Strength', 'Tangent', 'Fac', 'Factor', 'Weight')

def picture(tree):
    outs = [n for n in tree.nodes if n.type in ('OUTPUT_MATERIAL', 'GROUP_OUTPUT')]
    outs.sort(key=lambda n: not getattr(n, 'is_active_output', True))
    todo = [s for n in outs for s in n.inputs if s.name not in BAD]
    seen = set()
    while todo:
        s = todo.pop(0)
        for l in s.links:
            n = l.from_node
            if n.name in seen:
                continue
            seen.add(n.name)
            if n.type == 'TEX_IMAGE' and n.image:
                return n, n
            if n.type == 'GROUP' and n.node_tree:
                inner = picture(n.node_tree)
                if inner:
                    return inner[0], None
            ins = [i for i in n.inputs if not any(b in i.name for b in BAD)]
            ins.sort(key=lambda i: i.name not in GOOD)
            todo = [i for i in ins if i.is_linked] + todo
    return None

lines = []
for m in bpy.data.materials:
    t = m.node_tree
    if not t:
        continue
    hit = picture(t)
    if not hit:
        free = [n for n in t.nodes if n.type == 'TEX_IMAGE' and n.image]
        if len(free) != 1:
            continue
        hit = free[0], free[0]
    node, here = hit
    img = node.image
    if img.source == 'FILE' and not img.packed_file and not os.path.exists(bpy.path.abspath(img.filepath, library=img.library)):
        lines.append(m.name + '\t' + (img.filepath or img.name).replace('\\', '/'))
    keep = set()
    if here:
        todo = [here]
        while todo:
            n = todo.pop()
            keep.add(n.name)
            v = n.inputs.get('Vector')
            if v:
                todo += [l.from_node for l in v.links]
    for n in list(t.nodes):
        if n.name not in keep:
            t.nodes.remove(n)
    if not here:
        here = t.nodes.new('ShaderNodeTexImage')
        here.image = img
    shader = t.nodes.new('ShaderNodeBsdfPrincipled')
    end = t.nodes.new('ShaderNodeOutputMaterial')
    t.links.new(here.outputs['Color'], shader.inputs['Base Color'])
    if img.depth in (32, 64, 128) and img.alpha_mode != 'NONE':
        t.links.new(here.outputs['Alpha'], shader.inputs['Alpha'])
    t.links.new(shader.outputs[0], end.inputs['Surface'])

with open(listing, 'w', encoding='utf-8') as f:
    f.write('\n'.join(lines))
bpy.ops.export_scene.gltf(filepath=out, export_format='GLB', export_apply=True)
""";

    unsafe void Scene(string path, PictureFinder find, Dictionary<string, string>? wanted = null)
    {
        var ai = ModelLibrary.Api; var x = Ext(path); Scale = x switch { ".fbx" => 10, ".3ds" or ".stl" or ".ply" or ".ase" or ".x" or ".lwo" => 1000, _ => 1000 };
        var props = ai.CreatePropertyStore(); ai.SetImportPropertyInteger(props, "AI_CONFIG_PP_SBP_REMOVE", 3); ai.SetImportPropertyInteger(props, "AI_CONFIG_IMPORT_FBX_PRESERVE_PIVOTS", 0);
        var s = ai.ImportFileExWithProperties(path, (uint)(PostProcessSteps.Triangulate | PostProcessSteps.SortByPrimitiveType | PostProcessSteps.GenerateSmoothNormals), null, props); ai.ReleasePropertyStore(props);
        if (s != null && x == ".fbx" && s->MMetaData != null) for (uint i = 0; i < s->MMetaData->MNumProperties; i++) if (s->MMetaData->MKeys[i].AsString == "UnitScaleFactor") { var v = s->MMetaData->MValues[i]; double f = v.MType == MetadataType.Float ? *(float*)v.MData : v.MType == MetadataType.Double ? *(double*)v.MData : 0; if (f > 1e-6) Scale = 10 * f; }
        if (s == null || s->MRootNode == null) { if (s != null) ai.ReleaseImport(s); throw new MapError("this file is damaged or of a kind that RAXA does not know"); }
        try
        {
            var codes = new uint[s->MNumMaterials]; var fit = x == ".obj" ? ObjFit(path) : []; var gltf = x is ".glb" or ".gltf" ? GltfPictures.Read(path) : []; bool inverse = x == ".fbx" && MadeByBlender(path); var modes = new Draw[codes.Length]; var names = new string[codes.Length]; var alpha = new float[codes.Length];
            for (int i = 0; i < codes.Length; i++) { Material(ai, s, s->MMaterials[i], find, wanted, gltf.GetValueOrDefault(i), i, out codes[i], out modes[i], out names[i], out alpha[i]); if (fit.TryGetValue(names[i], out var uv)) _fit[i] = (uv, 0); if (gltf.TryGetValue(i, out var g)) _fit[i] = (g.Fit, g.Set); if (x == ".fbx") FbxFit(ai, s->MMaterials[i], i, inverse); }
            if (Missing.Count > 0) Notes.Add(Tr.T("Pictures not found ({0}): {1}", Missing.Count, string.Join(", ", Missing.Take(8)) + (Missing.Count > 8 ? " ..." : ""))); Node(s, s->MRootNode, Matrix4x4.Identity, codes, modes, names);
        }
        finally { ai.ReleaseImport(s); }
        if (Models.Count == 0 && Collision.Count == 0 && Zones.Count == 0) throw new MapError("there is no model in this file");
    }

    unsafe void Material(Assimp ai, Silk.NET.Assimp.Scene* s, Material* m, PictureFinder find, Dictionary<string, string>? wanted, GltfPictures.Entry? gltf, int index, out uint code, out Draw mode, out string name, out float alpha)
    {
        AssimpString n = default; ai.GetMaterialString(m, Assimp.MaterialNameBase, 0, 0, ref n); name = n.AsString; mode = Draw.Solid; alpha = 1; int plus = name.IndexOf('+');
        if (plus >= 0) { var f = name[plus..]; if (f.Contains("+decal")) mode |= Draw.Decal; if (f.Contains("+cut")) mode |= Draw.Cutout; if (f.Contains("+unlit")) mode |= Draw.Unlit; if (f.Contains("+one")) mode |= Draw.OneSide; if (f.Contains("+late")) mode |= Draw.Late; if (f.Contains("+clear")) mode |= Draw.Clear; }
        Picture? p = null; string pn = plus > 0 ? name[..plus] : name; bool coded = HasCode(name, out _); string? lost = null;
        void Take(string file, bool note) { var hit = find.Find(file); if (hit == null) { if (note) lost = PictureFinder.Last(file); return; } p = PictureFile.Read(hit.Read(), Path.GetFileNameWithoutExtension(hit.Name)); if (plus < 0 && !coded) pn = Path.GetFileNameWithoutExtension(hit.Name); lost = null; }
        foreach (var kind in new[] { TextureType.Diffuse, TextureType.BaseColor, TextureType.Emissive })
        {
            if (p != null || ai.GetMaterialTextureCount(m, kind) == 0) continue; AssimpString t = default; if (ai.GetMaterialTexture(m, kind, 0, ref t, null, null, null, null, null, null) != Return.Success) continue; var file = t.AsString; if (file.Length == 0) continue;
            try
            {
                Texture* e = null; if (file[0] == '*' && int.TryParse(file.AsSpan(1), out int k) && k < s->MNumTextures) e = s->MTextures[k]; else for (int i = 0; i < s->MNumTextures; i++) if (Path.GetFileName(s->MTextures[i]->MFilename.AsString.Replace('\\', '/')) == Path.GetFileName(file.Replace('\\', '/'))) e = s->MTextures[i];
                if (e != null)
                {
                    if (e->MHeight == 0) p = PictureFile.Read(new ReadOnlySpan<byte>(e->PcData, (int)e->MWidth).ToArray()); else { var px = new byte[4 * e->MWidth * e->MHeight]; for (int i = 0; i < px.Length / 4; i++) { var c = e->PcData[i]; px[4 * i] = c.R; px[4 * i + 1] = c.G; px[4 * i + 2] = c.B; px[4 * i + 3] = c.A; } p = new((int)e->MWidth, (int)e->MHeight, px); }
                    var fn = Path.GetFileNameWithoutExtension(e->MFilename.AsString); if (plus < 0 && fn.Length > 0 && !coded) pn = fn;
                }
                else Take(file, true);
            }
            catch (Exception ex) when (ex is FormatException or IOException or UnauthorizedAccessException) { Notes.Add(PictureFinder.Last(file) + ": " + Tr.Why(ex)); }
        }
        if (p == null && lost == null && gltf != null) try { if (gltf.Data != null) { p = PictureFile.Read(gltf.Data); if (plus < 0 && !coded && gltf.Name.Length > 0) pn = Path.GetFileNameWithoutExtension(gltf.Name); } else if (gltf.File != null) Take(gltf.File, true); } catch (Exception ex) when (ex is FormatException or IOException or UnauthorizedAccessException) { Notes.Add(name + ": " + Tr.Why(ex)); }
        if (p == null) try { if (lost == null && wanted != null && wanted.TryGetValue(name, out var w)) Take(w, true); if (p == null && lost == null && find.Named(pn) is { } h) p = PictureFile.Read(h.Read(), pn); } catch (Exception ex) when (ex is FormatException or IOException or UnauthorizedAccessException) { Notes.Add(name + ": " + Tr.Why(ex)); }
        if (lost != null) { if (!Missing.Contains(lost)) Missing.Add(lost); if (plus < 0 && !coded) pn = Path.GetFileNameWithoutExtension(lost); }
        if (p == null)
        {
            var c = new Vector4(.7f, .7f, .7f, 1); ai.GetMaterialColor(m, Assimp.MaterialColorDiffuseBase, 0, 0, ref c); if (pn.Length == 0) pn = $"material_{index}"; static byte G(float v) => (byte)Math.Clamp(MathF.Pow(Math.Clamp(v, 0, 1), 1 / 2.2f) * 255, 0, 255);
            var px = new byte[4 * 32 * 8]; for (int i = 0; i < px.Length; i += 4) { px[i] = G(c.X); px[i + 1] = G(c.Y); px[i + 2] = G(c.Z); px[i + 3] = 255; } p = new(32, 8, px);
        }
        for (int k = 2; !coded && plus < 0 && Pictures.TryGetValue(CodeOf(pn), out var other) && !(other.Pic.W == p.W && other.Pic.H == p.H && other.Pic.Rgba.AsSpan().SequenceEqual(p.Rgba)); k++) pn = (k > 2 ? pn[..pn.LastIndexOf('_')] : pn) + "_" + k;
        code = CodeOf(pn); AddPicture(code, p, pn); if (mode == Draw.Solid && plus < 0 && p.HasHoles) mode = Draw.Cutout;
    }

    /// <summary>Repeat, shift and turn of the picture, and its uv set, by material. For uv with V upwards.</summary>
    readonly Dictionary<int, (Matrix3x2 m, int set)> _fit = [];

    /// <summary>Blender writes the size of the picture where other programs write how often it repeats.</summary>
    static bool MadeByBlender(string path) { using var f = File.OpenRead(path); var b = new byte[Math.Min(f.Length, 8192)]; f.ReadExactly(b); return b.AsSpan().IndexOf("Blender"u8) >= 0; }

    unsafe void FbxFit(Assimp ai, Material* m, int i, bool inverse)
    {
        var v = stackalloc float[5]; uint n = 5; if (ai.GetMaterialFloatArray(m, "$tex.uvtrafo", (uint)TextureType.Diffuse, 0, v, ref n) != Return.Success || n < 5) return; var s = new Vector2(v[2], v[3]); if (MathF.Abs(s.X) < 1e-6f || MathF.Abs(s.Y) < 1e-6f) return; if (inverse) s = Vector2.One / s;
        var x = Matrix3x2.CreateScale(s) * Matrix3x2.CreateRotation(inverse ? -v[4] : v[4]) * Matrix3x2.CreateTranslation(v[0], v[1]); if (x != Matrix3x2.Identity) _fit[i] = (x, 0);
    }

    /// <summary>Repeat and shift of the pictures of an OBJ file (map_Kd -s, -o), by material.</summary>
    static Dictionary<string, Matrix3x2> ObjFit(string path)
    {
        var r = new Dictionary<string, Matrix3x2>(); var dir = Path.GetDirectoryName(Path.GetFullPath(path))!; var l = new List<string>(); foreach (var q in File.ReadLines(path).Take(200)) if (q.StartsWith("mtllib ")) l.Add(Path.Combine(dir, q[7..].Trim())); l.Add(Path.ChangeExtension(path, ".mtl")); var f = l.Find(File.Exists); if (f == null) return r; var m = "";
        foreach (var raw in File.ReadLines(f))
        {
            var q = raw.Trim(); if (q.StartsWith("newmtl ")) { m = q[7..].Trim(); continue; } if (!q.StartsWith("map_Kd ") || !q.Contains(" -")) continue; var w = q.Split(' ', StringSplitOptions.RemoveEmptyEntries); var v = new Vector4(1, 1, 0, 0);
            for (int i = 1; i < w.Length; i++) { if (w[i] is not ("-s" or "-o")) continue; float N(int k, float z) => i + k < w.Length && float.TryParse(w[i + k], System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : z; if (w[i] == "-s") { v.X = N(1, 1); v.Y = N(2, 1); } else { v.Z = N(1, 0); v.W = N(2, 0); } }
            if (v != new Vector4(1, 1, 0, 0)) r[m] = new(v.X, 0, 0, v.Y, v.Z, v.W);
        }
        return r;
    }

    unsafe void Node(Silk.NET.Assimp.Scene* s, Node* n, Matrix4x4 up, uint[] codes, Draw[] modes, string[] names)
    {
        var m = Matrix4x4.Transpose(n->MTransformation) * up; var name = n->MName.AsString; int k = name.IndexOf("_$AssimpFbx$"); if (k > 0) name = name[..k]; var low = name.ToLowerInvariant();
        if (low.StartsWith("place_") && low.Length >= 12 && uint.TryParse(low.AsSpan(6, 6), System.Globalization.NumberStyles.HexNumber, null, out var pc)) { var f = Vector3.TransformNormal(Vector3.UnitZ, m); Places.Add(new ColPlace { Name = pc, Pos = V3.From(m.Translation), Yaw = (int)(Item.Wrap(Math.Atan2(f.X, f.Z) * 180 / Math.PI) / 360 * 65536) & 0xFFFF }); }
        else if (n->MNumMeshes > 0)
        {
            var w = new Soup(); var skin = new List<string>();
            for (int i = 0; i < n->MNumMeshes; i++)
            {
                var a = s->MMeshes[n->MMeshes[i]]; uint mi = a->MMaterialIndex; uint tex = mi < codes.Length ? codes[mi] : 0;  var mode = mi < codes.Length ? modes[mi] : 0; var (fit, set) = _fit.GetValueOrDefault((int)mi, (Matrix3x2.Identity, 0)); var uv = a->MTextureCoords[set is > 0 and < 8 && a->MTextureCoords[set] != null ? set : 0]; var col = a->MColors[0]; bool white = true; if (col != null) for (uint q = 0; q < a->MNumVertices && white; q++) white = col[q].X > .99f && col[q].Y > .99f && col[q].Z > .99f;
                for (uint f = 0; f < a->MNumFaces; f++)
                {
                    var fc = a->MFaces[f]; if (fc.MNumIndices != 3) continue; int t = w.Add(tex, mode, i); skin.Add(mi < names.Length ? names[mi] : "");
                    for (int c = 0; c < 3; c++) { uint v = fc.MIndices[c]; w.Corner(t, c, a->MVertices[v], a->MNormals != null ? a->MNormals[v] : Vector3.Zero, uv != null ? Flip(Vector2.Transform(new(uv[v].X, uv[v].Y), fit)) : default, col != null ? Math.Clamp(col[v].W * 255, 0, 255) : 255, white ? null : new Vector3(col[v].X, col[v].Y, col[v].Z)); }
                }
            }
            if (low.StartsWith("zone_")) { Zone(low[5..], w, m); }
            else if (low.StartsWith("col_") || low.StartsWith("col.") || low == "col" || low.StartsWith("collision"))
            {
                var q = w.Transformed(m); for (int t = 0; t < q.Count; t++) { var v = new[] { V3.From(q.P[3 * t]), V3.From(q.P[3 * t + 1]), V3.From(q.P[3 * t + 2]) }; var nn = V3.Newell(v).Unit; ParseCol(skin[t], nn, out uint mat, out uint hash); Collision.Add((name, new ColFace { V = v, Mat = mat, Hash = hash })); }
            }
            else if (w.Count > 0)
            {
                if (Matrix4x4.Decompose(m, out var sc, out var rot, out var pos) && Close(Matrix4x4.CreateScale(sc) * Matrix4x4.CreateFromQuaternion(rot) * Matrix4x4.CreateTranslation(pos), m)) Models.Add(new Model { Name = name.Length > 0 ? name : "model", Mesh = w, Pos = pos, Rot = rot, Scale = sc }); else Models.Add(new Model { Name = name, Mesh = w.Transformed(m) });
            }
        }
        for (int i = 0; i < n->MNumChildren; i++) Node(s, n->MChildren[i], m, codes, modes, names);
    }
    static Vector2 Flip(Vector2 v) => new(v.X, 1 - v.Y);
    static bool Close(Matrix4x4 a, Matrix4x4 b) { var d = a - b; return MathF.Abs(d.M11) + MathF.Abs(d.M12) + MathF.Abs(d.M13) + MathF.Abs(d.M21) + MathF.Abs(d.M22) + MathF.Abs(d.M23) + MathF.Abs(d.M31) + MathF.Abs(d.M32) + MathF.Abs(d.M33) < .01f * (1 + MathF.Abs(b.M11) + MathF.Abs(b.M22) + MathF.Abs(b.M33)); }

    /// <summary>Material names of collision: col_MMMMMMMM_HHHHHH, or words such as col_wall, col_fence.</summary>
    static void ParseCol(string n, V3 normal, out uint mat, out uint hash)
    {
        n = n.ToLowerInvariant(); hash = Geom.DefaultHash; mat = Surface.For(Surface.Auto, normal); if (!n.StartsWith("col")) return; var p = n.Split('_', '.');
        if (p.Length > 1 && p[1].Length == 8 && uint.TryParse(p[1], System.Globalization.NumberStyles.HexNumber, null, out var v)) { mat = v; if (p.Length > 2 && p[2].Length == 6 && uint.TryParse(p[2], System.Globalization.NumberStyles.HexNumber, null, out var h)) hash = h; return; }
        foreach (var (key, k) in Surface.Known) if (n.Contains(key[8..])) mat = k;
    }

    void Zone(string kind, Soup w, Matrix4x4 m)
    {
        var b = w.Bounds(); if (b.IsEmpty) return; uint id = 0; kind = kind.Split('.')[0]; foreach (var (key, i, _) in ZoneKind.Known) if (kind.StartsWith(key[5..])) id = i; if (id == 0 && !uint.TryParse(kind.Split('_')[0], System.Globalization.NumberStyles.HexNumber, null, out id)) id = 0x7AFC08;
        var x = Vector3.TransformNormal(Vector3.UnitX, m); var y = Vector3.TransformNormal(Vector3.UnitY, m); var z = Vector3.TransformNormal(Vector3.UnitZ, m); var h = b.Size / 2; double yaw = Math.Atan2(-x.Z, x.X) / (2 * Math.PI) * 65536; if (Math.Abs(yaw) < 20) yaw = 0;
        Zones.Add(new ColZone { Id = id, Center = b.Center.Transform(m), Half = new(h.X * x.Length(), h.Y * y.Length(), h.Z * z.Length()), Yaw = yaw });
    }

    // ---------------------------------------------------------------- into the map
    public sealed class Options { public bool Models = true, Collision = true, Zones = true, Lights = true, Places = true, MakeCollision = true, Everything, OneObject, ReplaceLevel, OnFloor; public Role Role = Role.Level; public int MaxPicture = 128; }

    /// <summary>Call after MapDoc.Begin. Returns the ids of the new items.</summary>
    public List<int> Put(MapDoc d, Options o)
    {
        var ids = new List<int>(); float sc = (float)Scale; var turn = ZUp ? Quaternion.CreateFromAxisAngle(Vector3.UnitX, -MathF.PI / 2) : Quaternion.Identity; V3 P(V3 p) => V3.From(Vector3.Transform(p.F * sc, turn)); float lift = 0; if (o.OnFloor) { var b = Bounds(); if (!b.IsEmpty) lift = -(float)Math.Min(P(b.Lo).Y, P(b.Hi).Y); }
        if (o.ReplaceLevel) foreach (var m in d.All<MeshObj>().Where(m => m.Role == Role.Level).ToList()) d.Remove(m.Id);
        if (o.Models)
        {
            var one = new Soup(); var used = new HashSet<uint>();
            foreach (var m in Models.Where(m => m.Take))
            {
                var x = new MeshObj { Name = m.Name, Mesh = m.Mesh, Role = o.Role, Pos = Vector3.Transform(m.Pos * sc, turn) + new Vector3(0, lift, 0), Rot = Quaternion.Normalize(turn * m.Rot), Scale = m.Scale * sc, Collide = o.MakeCollision && o.Role == Role.Level && Collision.Count == 0 ? ColMode.Faces : ColMode.None }; for (int t = 0; t < m.Mesh.Count; t++) used.Add(m.Mesh.Tex[t]);
                if (o.Role is Role.Prop or Role.Sky) x.Model = new string([.. m.Name.ToLowerInvariant().Select(c => char.IsAsciiLetterOrDigit(c) || c == '_' ? c : '_')]);
                // sizes go into the faces: the level is written in world units
                if (x.Scale != Vector3.One) { x.Mesh = m.Mesh.Transformed(Matrix4x4.CreateScale(x.Scale)); x.Scale = Vector3.One; }
                if (o.OneObject) { one.AddAll(x.World()); continue; } ids.Add(d.Add(x).Id);
            }
            if (o.OneObject && one.Count > 0) ids.Add(d.Add(new MeshObj { Name = Path.GetFileNameWithoutExtension(Source.TrimEnd('/', '\\')), Mesh = one, Role = o.Role, Collide = o.MakeCollision && Collision.Count == 0 ? ColMode.Faces : ColMode.None }).Id);
            foreach (var u in used) if (Pictures.TryGetValue(u, out var e) && !d.Textures.ContainsKey(u)) d.SetTexture(u, Small(e.Pic, o.MaxPicture), e.Name, e.Colors);
            foreach (var i in ids) if (d.Find<MeshObj>(i) is { Collide: not ColMode.None } m) ColMake.Update(d, m);
        }
        if (o.Collision && Collision.Count > 0) foreach (var g in Collision.GroupBy(c => c.name)) ids.Add(d.Add(new ColObj { Name = g.Key, Faces = g.Select(f => new ColFace { V = Array.ConvertAll(f.face.V, p => P(p) + new V3(0, lift, 0)), Mat = Slot(d, f.face.Mat), Hash = f.face.Hash }).ToList() }).Id);
        if (o.Zones) foreach (var z in Zones) { var c = z.Clone(); c.Raw = null; c.Cells = null; c.Center = P(z.Center) + new V3(0, lift, 0); c.Half = ZUp ? new(z.Half.X * sc, z.Half.Z * sc, z.Half.Y * sc) : z.Half * sc; ids.Add(d.Add(new ZoneObj { Z = c, Name = ZoneKind.Key(c.Id) is { } k ? k[5..] : c.Id.ToString("x6") }).Id); }
        if (o.Lights && Lights != null) { d.Sun = new LightSet { SunDir = Lights.SunDir, Sun = Lights.Sun, Ambient = Lights.Ambient }; d.Dirty |= Part.Light; int k = 0; foreach (var l in Lights.Lights) ids.Add(d.Add(new LightObj { L = l.Clone(), Name = $"{l.Kind} {++k}" }).Id); }
        if (o.Places) foreach (var p in Places) if (d.All<PlaceObj>().FirstOrDefault(q => q.P.Name == p.Name) is { } q) { var w = d.Own<PlaceObj>(q.Id)!; w.P.Pos = P(p.Pos); if (w.P.Yaw != null) w.P.Yaw = p.Yaw; ids.Add(q.Id); }
        return ids;
    }

    uint Slot(MapDoc d, uint mat)
    {
        int s = Surface.Slot(mat); if (Sounds.Count == 0) return mat; if (s >= Sounds.Count) return Surface.WithSlot(mat, 15); int k = d.Sounds.IndexOf(Sounds[s]); if (k < 0 && d.Sounds.Count < 15) { k = d.Sounds.Count; d.Sounds.Add(Sounds[s]); }
        return Surface.WithSlot(mat, k < 0 ? 15 : k);
    }

    public static Picture Small(Picture p, int max) { if (p.W <= max && p.H <= max) return p; double f = Math.Min((double)max / p.W, (double)max / p.H); return p.Resized(Math.Max(1, (int)Math.Round(p.W * f)), Math.Max(1, (int)Math.Round(p.H * f))); }
}
