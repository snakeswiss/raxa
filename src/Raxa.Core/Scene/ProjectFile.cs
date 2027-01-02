// SPDX-License-Identifier: GPL-2.0-or-later
using System.IO.Compression;
using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Raxa.Core.Exchange;
using Raxa.Core.Formats;

namespace Raxa.Core.Scene;

/// <summary>Working file (.raxa): a zip with the items as JSON, the models, the pictures as PNG and the files of the base stage.</summary>
public static class ProjectFile
{
    public const int Version = 3;
    sealed class V3Json : JsonConverter<V3>
    {
        public override V3 Read(ref Utf8JsonReader r, Type t, JsonSerializerOptions o) { var a = new double[3]; r.Read(); for (int i = 0; i < 3; i++) { a[i] = r.GetDouble(); r.Read(); } return new(a[0], a[1], a[2]); }
        public override void Write(Utf8JsonWriter w, V3 v, JsonSerializerOptions o) { w.WriteStartArray(); w.WriteNumberValue(v.X); w.WriteNumberValue(v.Y); w.WriteNumberValue(v.Z); w.WriteEndArray(); }
    }
    sealed class Vec3Json : JsonConverter<Vector3>
    {
        public override Vector3 Read(ref Utf8JsonReader r, Type t, JsonSerializerOptions o) { var a = new float[3]; r.Read(); for (int i = 0; i < 3; i++) { a[i] = r.GetSingle(); r.Read(); } return new(a[0], a[1], a[2]); }
        public override void Write(Utf8JsonWriter w, Vector3 v, JsonSerializerOptions o) { w.WriteStartArray(); w.WriteNumberValue(v.X); w.WriteNumberValue(v.Y); w.WriteNumberValue(v.Z); w.WriteEndArray(); }
    }
    sealed class QuatJson : JsonConverter<Quaternion>
    {
        public override Quaternion Read(ref Utf8JsonReader r, Type t, JsonSerializerOptions o) { var a = new float[4]; r.Read(); for (int i = 0; i < 4; i++) { a[i] = r.GetSingle(); r.Read(); } return new(a[0], a[1], a[2], a[3]); }
        public override void Write(Utf8JsonWriter w, Quaternion v, JsonSerializerOptions o) { w.WriteStartArray(); w.WriteNumberValue(v.X); w.WriteNumberValue(v.Y); w.WriteNumberValue(v.Z); w.WriteNumberValue(v.W); w.WriteEndArray(); }
    }
    /// <summary>Models are written once, however many items show them.</summary>
    sealed class SoupJson : JsonConverter<Soup>
    {
        public readonly List<Soup> All = []; readonly Dictionary<Soup, int> _at = new(ReferenceEqualityComparer.Instance);
        public override Soup Read(ref Utf8JsonReader r, Type t, JsonSerializerOptions o) => All[r.GetInt32()];
        public override void Write(Utf8JsonWriter w, Soup v, JsonSerializerOptions o) { if (!_at.TryGetValue(v, out int i)) { _at[v] = i = All.Count; All.Add(v); } w.WriteNumberValue(i); }
    }

    static readonly HashSet<Type> Records = [typeof(Look), typeof(Fx), typeof(Weather), typeof(Breath), typeof(Haze), typeof(Tint), typeof(Mist), typeof(Drift), typeof(MapPlan), typeof(MapPlan.Storey), typeof(ColStop), typeof(MissionInfo), typeof(Kit), typeof(Gear), typeof(MusicPiece), typeof(Arena), typeof(Star)];
    static JsonSerializerOptions Options(SoupJson s) => new()
    {
        IncludeFields = true, NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull, Converters = { new V3Json(), new Vec3Json(), new QuatJson(), s },
        TypeInfoResolver = new DefaultJsonTypeInfoResolver { Modifiers = { t => { if (t.Kind != JsonTypeInfoKind.Object || Records.Contains(t.Type)) return; for (int i = t.Properties.Count - 1; i >= 0; i--) if (t.Properties[i].AttributeProvider is PropertyInfo) t.Properties.RemoveAt(i); } } },
    };
    static readonly Dictionary<string, Type> Types = new() { ["model"] = typeof(MeshObj), ["collision"] = typeof(ColObj), ["zone"] = typeof(ZoneObj), ["corner"] = typeof(CornerObj), ["catch"] = typeof(CatchObj), ["ladder"] = typeof(LadderObj), ["place"] = typeof(PlaceObj), ["light"] = typeof(LightObj), ["route"] = typeof(RouteObj), ["soldier"] = typeof(GuardObj), ["thing"] = typeof(ThingObj) };

    sealed class Head { public int Version; public string Title = ""; public Part Dirty; public LightHead Sun = new(); public Look Look = new(); public Fx Fx = new(); public MissionInfo? Mission; public Dictionary<long, int> Cases = []; public Geom.Grid? Cells; public List<uint> Sounds = []; public List<LineHead> Lines = []; public Dictionary<string, string> Texts = []; public List<PicHead> Pictures = []; public Dictionary<Tune, MusicPiece> Music = []; public string? Base; public int Models; }
    sealed class LightHead { public V3 Dir; public byte[] Sun = [], Ambient = []; }
    sealed class LineHead { public uint Id; public List<V3> P = []; }
    sealed class PicHead { public uint Code; public string Name = ""; public string? File; public int Colors; public bool Changed, Tiles, Adds; }

    public static void Save(MapDoc d, string path)
    {
        var s = new SoupJson(); var o = Options(s); var tmp = path + ".tmp";
        using (var z = ZipFile.Open(tmp, File.Exists(tmp) ? ZipArchiveMode.Update : ZipArchiveMode.Create))
        {
            void Put(string n, ReadOnlySpan<byte> b, bool pack = true) { using var e = z.CreateEntry(n, pack ? CompressionLevel.Fastest : CompressionLevel.NoCompression).Open(); e.Write(b); }
            using (var m = new MemoryStream()) { using (var w = new Utf8JsonWriter(m)) { w.WriteStartArray(); foreach (var i in d.Items) { var k = Types.First(t => t.Value == i.GetType()).Key; w.WriteStartObject(); w.WriteString("type", k); w.WritePropertyName("item"); JsonSerializer.Serialize(w, i, i.GetType(), o); w.WriteEndObject(); } w.WriteEndArray(); } Put("items.json", m.ToArray()); }
            for (int i = 0; i < s.All.Count; i++) Put($"models/{i}.bin", Pack(s.All[i])); foreach (var t in d.Textures.Values) Put($"pictures/{t.Code:x6}.png", PictureFile.Png(t.Pic), false);
            var h = new Head { Version = Version, Title = d.Title, Dirty = d.Dirty, Sun = new() { Dir = d.Sun.SunDir, Sun = d.Sun.Sun, Ambient = d.Sun.Ambient }, Look = d.Look, Fx = d.Fx, Mission = d.Mission, Cases = d.Cases, Cells = d.Cells, Sounds = d.Sounds, Texts = d.Texts, Music = d.Music.ToDictionary(m => m.Key, m => m.Value with { File = [] }), Models = s.All.Count, Base = d.Base?.Name };
            h.Lines = d.Lines.ConvertAll(l => new LineHead { Id = l.Id, P = [.. l.Points.SelectMany(p => new[] { p.a, p.b })] }); h.Pictures = d.Textures.Values.Select(t => new PicHead { Code = t.Code, Name = t.Name, File = t.File, Colors = t.Colors, Changed = t.Changed, Tiles = t.Pic.Tiles, Adds = t.Pic.Adds }).ToList(); Put("map.json", JsonSerializer.SerializeToUtf8Bytes(h, o));
            foreach (var (t, m) in d.Music) Put($"music/{t}.bgp", m.File, false); d.Base?.Pack(); if (d.Base != null) foreach (var f in d.Base.Files) Put("base/" + f.Key, f.Value);
        }
        File.Move(tmp, path, true);
    }

    static byte[] Pack(Soup s)
    {
        int n = s.Count; var w = new Buf(); w.I32(n).I32(s.C != null ? 1 : 0); for (int t = 0; t < n; t++) w.U32(s.Tex[t]).U32((uint)s.Mode[t]).I32(s.Order[t]);
        w.Add(MemoryMarshal.AsBytes(s.P.AsSpan(0, 3 * n))).Add(MemoryMarshal.AsBytes(s.N.AsSpan(0, 3 * n))).Add(MemoryMarshal.AsBytes(s.UV.AsSpan(0, 3 * n))).Add(MemoryMarshal.AsBytes(s.A.AsSpan(0, 3 * n))); if (s.C != null) w.Add(MemoryMarshal.AsBytes(s.C.AsSpan(0, 3 * n))); return w.ToArray();
    }
    static Soup Unpack(byte[] b)
    {
        var r = new Bin(b); int n = r.I32(0); bool col = r.I32(4) != 0; var s = new Soup(Math.Max(1, n)); for (int t = 0; t < n; t++) s.Add(r.U32(8 + 12 * t), (Draw)r.U32(12 + 12 * t), r.I32(16 + 12 * t)); int o = 8 + 12 * n; void Get<T>(T[] a) where T : struct { var d = MemoryMarshal.AsBytes(a.AsSpan(0, 3 * n)); b.AsSpan(o, d.Length).CopyTo(d); o += d.Length; }
        Get(s.P); Get(s.N); Get(s.UV); Get(s.A); if (col) { s.C = new Vector3[s.P.Length]; Get(s.C); } return s;
    }

    public static MapDoc Open(string path)
    {
        using var z = ZipFile.OpenRead(path); byte[] Get(string n) { var e = z.GetEntry(n) ?? throw new MapError("this file is damaged or of a kind that RAXA does not know"); using var s = e.Open(); var m = new MemoryStream(); s.CopyTo(m); return m.ToArray(); }
        var so = new SoupJson(); var o = Options(so); var h = JsonSerializer.Deserialize<Head>(Get("map.json"), o)!; if (h.Version > Version) throw new MapError("this project was made by a newer version of RAXA"); for (int i = 0; i < h.Models; i++) { var s = Unpack(Get($"models/{i}.bin")); if (h.Version < 2) for (int t = 0; t < s.Count; t++) if ((s.Mode[t] & Draw.Cutout) != 0) s.Mode[t] &= ~Draw.OneSide; so.All.Add(s); }
        var d = new MapDoc { Title = h.Title, Path = path, Look = h.Look, Fx = h.Fx, Mission = h.Mission, Cases = h.Cases, Cells = h.Cells, Sounds = h.Sounds, Texts = h.Texts, Music = h.Music.ToDictionary(m => m.Key, m => m.Value with { File = Get($"music/{m.Key}.bgp") }), Sun = new LightSet { SunDir = h.Sun.Dir, Sun = h.Sun.Sun, Ambient = h.Sun.Ambient } };
        foreach (var l in h.Lines) { var c = new ColLine { Id = l.Id }; for (int i = 0; i + 1 < l.P.Count; i += 2) c.Points.Add((l.P[i], l.P[i + 1])); d.Lines.Add(c); }
        foreach (var p in h.Pictures) { var pic = PictureFile.Read(Get($"pictures/{p.Code:x6}.png")); pic.Tiles = p.Tiles; pic.Adds = p.Adds; d.Textures[p.Code] = new TexEntry { Code = p.Code, Name = p.Name, File = p.File, Colors = p.Colors, Changed = p.Changed, Pic = pic }; }
        using (var j = JsonDocument.Parse(Get("items.json"))) foreach (var e in j.RootElement.EnumerateArray()) if (Types.TryGetValue(e.GetProperty("type").GetString()!, out var t)) d.Load((Item)e.GetProperty("item").Deserialize(t, o)!);
        if (h.Base != null) { var f = new List<(string, byte[])>(); foreach (var e in z.Entries) if (e.FullName.StartsWith("base/")) f.Add((e.FullName[5..], Get(e.FullName))); d.Base = Stage.From(h.Base, f); }
        // up to 7.5 pictures of odd sizes were kept with their filling
        if (h.Version < 3 && d.Base != null) foreach (var (n, b) in d.Base.All()) if (n.EndsWith(".txp") && Txp.Is(b)) foreach (var (c, p) in Txp.Read(b)) if (d.Textures.TryGetValue(c, out var t) && !t.Changed && (t.Pic.W != p.W || t.Pic.H != p.H || p.Adds) && t.Pic.W >= p.W && t.Pic.H >= p.H && t.Pic.W < 2 * p.W + 16 && t.Pic.H < 2 * p.H + 16) t.Pic = p;
        d.Dirty = h.Dirty; d.SavedRev = d.Rev; return d;
    }
}
