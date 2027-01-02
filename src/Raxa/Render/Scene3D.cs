// SPDX-License-Identifier: GPL-2.0-or-later
using System.Collections.Concurrent;
using System.Numerics;
using System.Runtime.InteropServices;
using OpenTK.Graphics.OpenGL4;
using Raxa.Core;
using Raxa.Core.Exchange;
using Raxa.Core.Formats;
using Raxa.Core.Scene;
using Mode = Raxa.Core.Scene.Draw;

namespace Raxa.Render;

enum Shade { Game, Bright, Plain }

/// <summary>What the 3D view shows.</summary>
sealed class ViewSet { public Shade Shade = Shade.Game; public bool Model = true, Props = true, Sky = true, Collision, Zones, Corners, Moves, Places, Lights, Grid = true, Wire, Fog = true, OneSide = true, Labels = true, Guides = true, Play = true; public ViewSet Copy() => (ViewSet)MemberwiseClone(); }

/// <summary>Draws the document. Buffers follow the items: an item that did not change keeps its own.</summary>
sealed class Scene3D
{
    [StructLayout(LayoutKind.Sequential)] struct V { public Vector3 P, N; public Vector2 U; }
    sealed class G { public Soup S = null!; public int Vao, Vb, Cb, N; public List<(uint tex, Draw mode, int at, int n)> B = []; public int[] Order = []; public Matrix4x4 M; public int LightRev = -1; public Task<byte[]>? Job; public int JobRev; public Matrix4x4 JobM; public bool Seen; public bool Lit; }
    sealed class C { public object Key = null!; public Lines L = new(); public bool Seen; }
    readonly Dictionary<int, G> _g = []; readonly Dictionary<int, C> _c = []; readonly Dictionary<uint, (Picture p, int t)> _tex = []; Shader? _sh; int _white, _none, _lightRev; LightSet? _light; object? _lightKey; Dictionary<(int, int, int), List<Light>> _near = []; readonly Lines _frame = new(); Lines _grid = new(); float _gridStep;
    /// <summary>Models with motions: corners, place, chosen, whether the corners are new.</summary>
    public readonly List<(Figure.Actor actor, Matrix4x4 at, bool on, bool moved)> Actors = [];
    /// <summary>Items that stand there as a model: they need no flag.</summary>
    public static readonly HashSet<int> Real = [];
    sealed class A { public int Vao, Vb, Sb, N; public List<(uint tex, Draw mode, int at, int n)> B = []; public int[] Order = []; public Vector3[] V = []; public bool Seen; } readonly Dictionary<Figure.Actor, A> _a = new(ReferenceEqualityComparer.Instance); readonly Dictionary<Picture, int> _pics = new(ReferenceEqualityComparer.Instance);
    /// <summary>Lines and faces of tools, over everything of this frame.</summary>
    public readonly Lines Over = new(), Top = new();
    public bool Busy => _g.Values.Any(g => g.Job != null);

    const string Vs = "layout(location=0) in vec3 p; layout(location=1) in vec3 n; layout(location=2) in vec2 u; layout(location=3) in vec4 c; uniform mat4 m, vp; uniform vec3 eye; out vec3 N; out vec2 U; out vec4 C; out float D; void main(){ vec4 w=m*vec4(p,1); N=mat3(m)*n; U=u; C=c; D=distance(w.xyz,eye); gl_Position=vp*w; }";
    const string Fs = "in vec3 N; in vec2 U; in vec4 C; in float D; uniform sampler2D t; uniform int shade, lit, cut; uniform vec4 fog; uniform vec2 fr, fl; uniform vec4 tint; uniform vec3 sd, sc, sa; out vec4 o; vec3 soft(vec3 c){ return mix(c,0.7+0.3*(1.0-exp((0.7-c)/0.3)),step(0.7,c)); } void main(){ vec4 x=texture(t,U); float a=x.a*C.a; if(cut==1&&a<0.03) discard; vec3 n=normalize(N+vec3(1e-6)); float h=0.62+0.26*n.y+0.12*n.x-0.06*n.z; vec3 r; if(shade==0) r=lit==1?min(x.rgb*C.rgb*1.992,1.0):lit==2?min(x.rgb*(sa+sc*max(0.0,-dot(n,sd)))*1.992,1.0):lit==3?soft(x.rgb*(sa*(0.85+0.3*n.y)+sc*max(0.0,-dot(n,sd)))*1.992):x.rgb*h; else if(shade==1) r=x.rgb*(0.35+0.75*h); else { r=vec3(0.66,0.65,0.62)*h; a=cut==1?max(a,0.35):C.a; } if(fog.a>0.0){ float k=mix(fl.x,fl.y,clamp((D-fr.x)/max(fr.y-fr.x,1.0),0.0,1.0)); r=mix(r,fog.rgb,k); } r=mix(r,tint.rgb,tint.a); o=vec4(r,cut==2||cut==1?a:1.0); }";

    int Texture(MapDoc d, uint code)
    {
        if (!d.Textures.TryGetValue(code, out var e)) return _none; if (_tex.TryGetValue(code, out var o)) { if (ReferenceEquals(o.p, e.Pic)) return o.t; GL.DeleteTexture(o.t); } int t = Tex.Make(e.Pic, true, true); _tex[code] = (e.Pic, t); return t;
    }
    /// <summary>For small pictures in the panels.</summary>
    public nint Icon(MapDoc d, uint code) { if (_white == 0) Init(); return Texture(d, code); }

    void Init()
    {
        _sh = new Shader(Vs, Fs); _white = Tex.Make(new Picture(1, 1, [255, 255, 255, 255]), false); var q = new byte[4 * 64]; for (int i = 0; i < 64; i++) { bool a = ((i % 8 / 4) ^ (i / 8 / 4)) != 0; q[4 * i] = a ? (byte)200 : (byte)60; q[4 * i + 1] = a ? (byte)60 : (byte)55; q[4 * i + 2] = a ? (byte)140 : (byte)60; q[4 * i + 3] = 255; } _none = Tex.Make(new Picture(8, 8, q), false);
    }

    G Mesh(MeshObj m)
    {
        if (!_g.TryGetValue(m.Id, out var g)) _g[m.Id] = g = new G(); g.Seen = true; if (ReferenceEquals(g.S, m.Mesh)) return g; var s = m.Mesh; bool same = g.S != null && g.Vao != 0; if (!same) { g.Vao = GL.GenVertexArray(); g.Vb = GL.GenBuffer(); g.Cb = GL.GenBuffer(); }
        g.S = s; g.N = 3 * s.Count; g.LightRev = -1; g.Job = null; g.Lit = false; static int Rank(Mode f) => (f & Mode.Late) != 0 ? 3 : (f & Mode.Decal) != 0 ? 2 : (f & Mode.Cutout) != 0 ? 1 : 0;
        var o = Enumerable.Range(0, s.Count).ToArray(); Array.Sort(o, (a, b) => { int k = Rank(s.Mode[a]) - Rank(s.Mode[b]); if (k != 0) return k; if (Rank(s.Mode[a]) >= 2) { k = s.Order[a].CompareTo(s.Order[b]); if (k != 0) return k; } k = s.Mode[a].CompareTo(s.Mode[b]); if (k != 0) return k; k = s.Tex[a].CompareTo(s.Tex[b]); return k != 0 ? k : a - b; }); g.Order = o; g.B.Clear();
        var v = new V[g.N]; for (int i = 0; i < o.Length; i++) { int t = o[i]; if (g.B.Count > 0 && g.B[^1] is var l && l.tex == s.Tex[t] && l.mode == s.Mode[t]) g.B[^1] = l with { n = l.n + 3 }; else g.B.Add((s.Tex[t], s.Mode[t], 3 * i, 3)); for (int k = 0; k < 3; k++) v[3 * i + k] = new V { P = s.P[3 * t + k], N = s.N[3 * t + k], U = s.UV[3 * t + k] }; }
        GL.BindVertexArray(g.Vao); GL.BindBuffer(BufferTarget.ArrayBuffer, g.Vb); GL.BufferData(BufferTarget.ArrayBuffer, v.Length * 32, v, BufferUsageHint.StaticDraw); GL.EnableVertexAttribArray(0); GL.VertexAttribPointer(0, 3, VertexAttribPointerType.Float, false, 32, 0); GL.EnableVertexAttribArray(1); GL.VertexAttribPointer(1, 3, VertexAttribPointerType.Float, false, 32, 12); GL.EnableVertexAttribArray(2); GL.VertexAttribPointer(2, 2, VertexAttribPointerType.Float, false, 32, 24);
        var c = new byte[4 * g.N]; for (int i = 0; i < g.N; i++) { c[4 * i] = c[4 * i + 1] = c[4 * i + 2] = 128; c[4 * i + 3] = (byte)Math.Clamp(s.A[3 * o[i / 3] + i % 3], 0, 255); } Colors(g, c); return g;
    }
    A Buffer(Figure.Actor a, bool moved)
    {
        if (!_a.TryGetValue(a, out var g))
        {
            _a[a] = g = new A { Vao = GL.GenVertexArray(), Vb = GL.GenBuffer(), Sb = GL.GenBuffer() }; var s = a.Figure.Faces; g.N = 3 * s.Count; var o = Enumerable.Range(0, s.Count).ToArray(); Array.Sort(o, (x, y) => { int k = s.Mode[x].CompareTo(s.Mode[y]); if (k != 0) return k; k = s.Tex[x].CompareTo(s.Tex[y]); return k != 0 ? k : x - y; }); g.Order = o; g.V = new Vector3[2 * g.N];
            for (int i = 0; i < o.Length; i++) { int t = o[i]; if (g.B.Count > 0 && g.B[^1] is var l && l.tex == s.Tex[t] && l.mode == s.Mode[t]) g.B[^1] = l with { n = l.n + 3 }; else g.B.Add((s.Tex[t], s.Mode[t], 3 * i, 3)); }
            var uv = new Vector2[g.N]; for (int i = 0; i < g.N; i++) uv[i] = s.UV[3 * o[i / 3] + i % 3]; GL.BindVertexArray(g.Vao); GL.BindBuffer(BufferTarget.ArrayBuffer, g.Sb); GL.BufferData(BufferTarget.ArrayBuffer, uv.Length * 8, uv, BufferUsageHint.StaticDraw); GL.EnableVertexAttribArray(2); GL.VertexAttribPointer(2, 2, VertexAttribPointerType.Float, false, 8, 0); GL.DisableVertexAttribArray(3);
            GL.BindBuffer(BufferTarget.ArrayBuffer, g.Vb); GL.EnableVertexAttribArray(0); GL.VertexAttribPointer(0, 3, VertexAttribPointerType.Float, false, 24, 0); GL.EnableVertexAttribArray(1); GL.VertexAttribPointer(1, 3, VertexAttribPointerType.Float, false, 24, 12); moved = true;
        }
        g.Seen = true; if (moved) { for (int i = 0; i < g.N; i++) { int q = 3 * g.Order[i / 3] + i % 3; g.V[2 * i] = a.P[q]; g.V[2 * i + 1] = a.N[q]; } GL.BindBuffer(BufferTarget.ArrayBuffer, g.Vb); GL.BufferData(BufferTarget.ArrayBuffer, g.V.Length * 12, g.V, BufferUsageHint.StreamDraw); } return g;
    }

    /// <summary>Men, dogs and things in the light that the game gives them.</summary>
    /// <summary>Light for the small portraits: bright cloth keeps its folds.</summary>
    bool _studio;
    void Cast(int pass, ViewSet v, Look look)
    {
        if (Actors.Count == 0) return; _sh!.Set("lit", _studio ? 3 : 2); _sh.Set("sd", look.SoldierDir.LengthSquared() > 0 ? Vector3.Normalize(look.SoldierDir) : -Vector3.UnitY); _sh.Set("sc", look.SoldierSun / 255); _sh.Set("sa", look.SoldierAmbient / 255); GL.VertexAttrib4(3, 1f, 1f, 1f, 1f); GL.FrontFace(FrontFaceDirection.Ccw); GL.Disable(EnableCap.PolygonOffsetFill);
        foreach (var (a, at, on, moved) in Actors)
        {
            var g = Buffer(a, moved && pass == 1); GL.BindVertexArray(g.Vao); _sh.Set("m", at); _sh.Set("tint", new Vector4(1, .45f, .15f, on ? .22f : 0));
            foreach (var (tex, mode, from, n) in g.B)
            {
                int rank = (mode & Mode.Late) != 0 ? 4 : (mode & Mode.Decal) != 0 ? 3 : (mode & Mode.Cutout) != 0 ? 2 : 1; if (rank != pass) continue; _sh.Set("cut", rank == 1 ? 0 : rank == 2 ? 1 : 2); GL.DepthMask(rank < 3); if (v.OneSide && (mode & (Mode.Cutout | Mode.OneSide)) != Mode.Cutout) GL.Enable(EnableCap.CullFace); else GL.Disable(EnableCap.CullFace);
                int t = _white; if (v.Shade != Shade.Plain && a.Figure.Pictures.TryGetValue(tex, out var p) && !_pics.TryGetValue(p, out t)) _pics[p] = t = Tex.Make(p, true, p.Tiles); GL.BindTexture(TextureTarget.Texture2D, t); GL.DrawArrays(PrimitiveType.Triangles, from, n);
            }
        }
    }

    static void Colors(G g, byte[] c) { GL.BindVertexArray(g.Vao); GL.BindBuffer(BufferTarget.ArrayBuffer, g.Cb); GL.BufferData(BufferTarget.ArrayBuffer, c.Length, c, BufferUsageHint.StaticDraw); GL.EnableVertexAttribArray(3); GL.VertexAttribPointer(3, 4, VertexAttribPointerType.UnsignedByte, true, 4, 0); }

    Stage? _glowOf; readonly Dictionary<uint, LightSet?> _glows = []; readonly Dictionary<byte[], LightSet> _own = [];
    /// <summary>The light file that a model has for itself.</summary>
    LightSet? Glow(MeshObj m)
    {
        if (m.Glow is { } b) { if (!_own.TryGetValue(b, out var o)) _own[b] = o = LightSet.Read(b); return o; } if (m.Lamp == 0 || _base == null) return null; if (!ReferenceEquals(_glowOf, _base)) { _glowOf = _base; _glows.Clear(); }
        if (!_glows.TryGetValue(m.Lamp, out var l)) { l = null; try { if (_base.All().FirstOrDefault(f => f.name.EndsWith(".lt2") && Hash.Str24(f.name[..^4]) == m.Lamp).data is { } c) l = LightSet.Read(c); } catch (Exception e) when (e is FormatException or IndexOutOfRangeException or ArgumentException) { } _glows[m.Lamp] = l; } return l;
    }
    Stage? _base;
    /// <summary>Colours of the corners as the game works them out at load, in the background.</summary>
    void LightUp(MeshObj m, G g)
    {
        if (g.Job is { IsCompleted: true } j) { if (j.IsCompletedSuccessfully && g.JobRev == _lightRev && j.Result.Length == 4 * g.N) { Colors(g, j.Result); g.LightRev = g.JobRev; g.M = g.JobM; g.Lit = true; } g.Job = null; }
        var mt = m.Matrix; if (g.LightRev == _lightRev && g.M == mt || g.Job != null || _light == null) return; g.JobRev = _lightRev; g.JobM = mt; var s = g.S; var o = g.Order; var ls = _light; var near = _near; bool sky = m.Role == Role.Sky; if (Glow(m) is { } own) { ls = own; near = []; sky = false; } int n = g.N;
        g.Job = Task.Run(() =>
        {
            var c = new byte[4 * n]; Matrix4x4.Invert(mt, out var inv); var nm = Matrix4x4.Transpose(inv); var none = new List<Light>();
            Parallel.ForEach(Partitioner.Create(0, Math.Max(1, n / 3), 512), r =>
            {
                for (int i = r.Item1; i < r.Item2 && 3 * i < n; i++) for (int k = 0; k < 3; k++) { int q = 3 * o[i] + k, w = 4 * (3 * i + k); Vector3 v; if (sky) v = (s.C?[q] ?? Vector3.One) * 128; else if ((s.Mode[o[i]] & Mode.Unlit) != 0) v = (s.C?[q] ?? Vector3.One) * 128; else { var p = Vector3.Transform(s.P[q], mt); v = ls.At(p, Vector3.TransformNormal(s.N[q], nm), near.GetValueOrDefault(Cell(p), none)); } c[w] = (byte)Math.Clamp(v.X, 0, 255); c[w + 1] = (byte)Math.Clamp(v.Y, 0, 255); c[w + 2] = (byte)Math.Clamp(v.Z, 0, 255); c[w + 3] = (byte)Math.Clamp(s.A[q], 0, 255); }
            }); return c;
        });
    }
    const float CellSize = 4000; static (int, int, int) Cell(Vector3 p) => ((int)MathF.Floor(p.X / CellSize), (int)MathF.Floor(p.Y / CellSize), (int)MathF.Floor(p.Z / CellSize));

    void Lights(MapDoc d)
    {
        // items are replaced when they change, so the list of light objects tells whether the light is new
        var now = d.Items.Where(i => i is LightObj { Hidden: false }).ToArray(); if (_lightKey is (Item[] a, LightSet s) && ReferenceEquals(s, d.Sun) && a.Length == now.Length && a.AsSpan().SequenceEqual(now) && _stampSum == now.Sum(i => (long)i.Stamp) && _rev == d.Rev) return; if (_lightKey is (Item[] b, LightSet s2) && ReferenceEquals(s2, d.Sun) && b.AsSpan().SequenceEqual(now) && !_force && (d.Dirty & Part.Light) == 0) { _rev = d.Rev; return; }
        _lightKey = (now, d.Sun); _stampSum = now.Sum(i => (long)i.Stamp); _rev = d.Rev; var l = new LightSet { SunDir = d.Sun.SunDir, Sun = [.. d.Sun.Sun], Ambient = [.. d.Sun.Ambient] }; foreach (var i in now) l.Lights.Add(((LightObj)i).L.Clone()); long h = Print(l); if (h == _print) return; _print = h; _light = l; _lightRev++;
        _near = []; var box = Box.Empty; foreach (var m in d.All<MeshObj>()) if (m.Role != Role.Sky) box.Add(m.Bounds()); if (box.IsEmpty) return; var lo = Cell(box.Lo.F - new Vector3(10)); var hi = Cell(box.Hi.F + new Vector3(10));
        foreach (var x in l.Lights) { var (h1, l1) = x.Bounds(); var u = Cell(l1.F - new Vector3(20)); var v = Cell(h1.F + new Vector3(20)); for (int i = Math.Max(u.Item1, lo.Item1); i <= Math.Min(v.Item1, hi.Item1); i++) for (int j = Math.Max(u.Item2, lo.Item2); j <= Math.Min(v.Item2, hi.Item2); j++) for (int k = Math.Max(u.Item3, lo.Item3); k <= Math.Min(v.Item3, hi.Item3); k++) { if (!_near.TryGetValue((i, j, k), out var e)) _near[(i, j, k)] = e = []; e.Add(x); } }
    }
    long _stampSum, _print; int _rev = -1; readonly bool _force = false;
    static long Print(LightSet s) { var h = new HashCode(); h.Add(s.SunDir); h.AddBytes(s.Sun); h.AddBytes(s.Ambient); foreach (var l in s.Lights) { h.Add(l.Kind); h.Add(l.At); h.Add(l.Dir); h.Add(l.High); h.Add(l.Low); h.AddBytes(l.Rgb); h.AddBytes(l.Ambient); h.Add(l.HalfReach); h.Add(l.Length); h.Add(l.CosFull); h.Add(l.CosOuter); h.Add(l.Cube); h.Add(l.For); } return ((long)h.ToHashCode() << 20) + s.Lights.Count; }

    /// <summary>One figure alone, on nothing, in daylight.</summary>
    public void Portrait(Figure.Actor a, Camera cam)
    {
        if (_sh == null) Init(); GL.ClearColor(0, 0, 0, 0); GL.DepthMask(true); GL.Disable(EnableCap.ScissorTest); GL.Clear(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit); GL.Enable(EnableCap.DepthTest); GL.DepthFunc(DepthFunction.Lequal); GL.Enable(EnableCap.Blend); GL.BlendFuncSeparate(BlendingFactorSrc.SrcAlpha, BlendingFactorDest.OneMinusSrcAlpha, BlendingFactorSrc.One, BlendingFactorDest.OneMinusSrcAlpha); GL.CullFace(TriangleFace.Back);
        _sh!.Use(); _sh.Set("vp", cam.ViewProj); _sh.Set("eye", cam.Eye); _sh.Set("t", 0); _sh.Set("shade", 0); _sh.Set("fog", Vector4.Zero); GL.ActiveTexture(TextureUnit.Texture0); var had = Actors.ToList(); Actors.Clear(); Actors.Add((a, Matrix4x4.Identity, false, true)); var v = new ViewSet(); var look = new Look { SoldierDir = Vector3.Normalize(new Vector3(.1f, -.55f, -1)), SoldierSun = new(128, 124, 116), SoldierAmbient = new(118, 121, 128) }; _studio = true; for (int pass = 1; pass < 5; pass++) Cast(pass, v, look); _studio = false; Actors.Clear(); Actors.AddRange(had);
        GL.DepthMask(true); GL.Disable(EnableCap.CullFace); GL.Disable(EnableCap.DepthTest); if (_a.Remove(a, out var x)) { GL.DeleteVertexArray(x.Vao); GL.DeleteBuffer(x.Vb); GL.DeleteBuffer(x.Sb); }
    }

    public void Draw(MapDoc d, Camera cam, ViewSet v, Selection sel, Vector3 back)
    {
        if (_sh == null) Init(); _base = d.Base; Lights(d); var vp = cam.ViewProj; var scr = new Vector2(cam.W, cam.H); var look = d.Look; bool game = v.Shade == Shade.Game; var bg = game ? look.Back / 255 : back; GL.ClearColor(bg.X, bg.Y, bg.Z, 1); GL.DepthMask(true); GL.Disable(EnableCap.ScissorTest); GL.Clear(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit);
        GL.Enable(EnableCap.DepthTest); GL.DepthFunc(DepthFunction.Lequal); GL.Enable(EnableCap.Blend); GL.BlendFuncSeparate(BlendingFactorSrc.SrcAlpha, BlendingFactorDest.OneMinusSrcAlpha, BlendingFactorSrc.One, BlendingFactorDest.OneMinusSrcAlpha); GL.FrontFace(FrontFaceDirection.Ccw); GL.CullFace(TriangleFace.Back); foreach (var g in _g.Values) g.Seen = false; foreach (var c in _c.Values) c.Seen = false; foreach (var x in _a.Values) x.Seen = false;
        var list = new List<(MeshObj m, G g)>(); foreach (var i in d.Items) if (i is MeshObj { Hidden: false } m && m.Mesh.Count > 0 && (m.Role switch { Role.Sky => v.Sky && game, Role.Prop => v.Props, Role.Guide => v.Guides, _ => v.Model })) { var g = Mesh(m); if (game) LightUp(m, g); list.Add((m, g)); }
        _sh!.Use(); _sh.Set("vp", vp); _sh.Set("eye", cam.Eye); _sh.Set("t", 0); _sh.Set("shade", (int)v.Shade); GL.ActiveTexture(TextureUnit.Texture0); bool fog = game && v.Fog && !cam.Flat; _sh.Set("fog", new Vector4(look.Fog / 255, fog ? 1 : 0)); float away = MathF.Max(0, cam.Dist - 12000); GL.Uniform2(_sh["fr"], (float)look.FogNear + away, (float)look.FogFar + away); GL.Uniform2(_sh["fl"], look.FogLeast / 255f, look.FogMost / 255f);
        foreach (int pass in new[] { 0, 1, 2, 3, 4 })
        {
            foreach (var (m, g) in list)
            {
                bool sky = m.Role == Role.Sky; if (sky != (pass == 0)) continue; var mt = m.Matrix; _sh.Set("m", mt); _sh.Set("lit", g.Lit ? 1 : 0); if (sky) _sh.Set("fog", new Vector4(look.Fog / 255, 0)); bool on = sel.Has(m.Id) && !sel.InFaces; _sh.Set("tint", new Vector4(1, .45f, .15f, on ? .16f : 0)); GL.BindVertexArray(g.Vao); bool flip = mt.GetDeterminant() < 0; GL.FrontFace(flip ? FrontFaceDirection.Cw : FrontFaceDirection.Ccw);
                foreach (var (tex, mode, at, n) in g.B)
                {
                    bool clear = fog && !sky && (mode & Mode.Clear) != 0; if (clear) _sh.Set("fog", new Vector4(look.Fog / 255, 0));
                    int rank = (mode & Mode.Late) != 0 ? 4 : (mode & Mode.Decal) != 0 ? 3 : (mode & Mode.Cutout) != 0 ? 2 : 1; if (!sky && rank != pass) continue; _sh.Set("cut", rank == 1 ? sky ? 2 : 0 : rank == 2 ? 1 : 2); GL.DepthMask(!sky && rank < 3); if (rank == 3) { GL.Enable(EnableCap.PolygonOffsetFill); GL.PolygonOffset(-2, -4); } else GL.Disable(EnableCap.PolygonOffsetFill);
                    if ((v.OneSide || sky) && (mode & (Mode.Cutout | Mode.OneSide)) != Mode.Cutout) GL.Enable(EnableCap.CullFace); else GL.Disable(EnableCap.CullFace); GL.BindTexture(TextureTarget.Texture2D, v.Shade == Shade.Plain && rank != 2 ? _white : Texture(d, tex)); bool adds = v.Shade != Shade.Plain && d.Textures.TryGetValue(tex, out var te) && te.Pic.Adds; if (adds) { GL.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.One); _sh.Set("cut", 2); } GL.DrawArrays(PrimitiveType.Triangles, at, n); if (adds) GL.BlendFuncSeparate(BlendingFactorSrc.SrcAlpha, BlendingFactorDest.OneMinusSrcAlpha, BlendingFactorSrc.One, BlendingFactorDest.OneMinusSrcAlpha); if (clear) _sh.Set("fog", new Vector4(look.Fog / 255, 1));
                }
                if (sky) _sh.Set("fog", new Vector4(look.Fog / 255, fog ? 1 : 0));
            }
            if (pass > 0) Cast(pass, v, look);
        }
        GL.Disable(EnableCap.PolygonOffsetFill); GL.Disable(EnableCap.CullFace); GL.FrontFace(FrontFaceDirection.Ccw); GL.DepthMask(true);
        if (v.Wire) { GL.PolygonMode(TriangleFace.FrontAndBack, PolygonMode.Line); GL.Enable(EnableCap.PolygonOffsetLine); GL.PolygonOffset(-1, -2); _sh.Set("cut", 2); _sh.Set("fog", Vector4.Zero); _sh.Set("tint", new Vector4(1, 1, 1, 1)); GL.BindTexture(TextureTarget.Texture2D, _white); GL.BlendColor(0, 0, 0, .16f); GL.BlendFunc(BlendingFactor.ConstantAlpha, BlendingFactor.OneMinusConstantAlpha); foreach (var (m, g) in list) { if (m.Role == Role.Sky) continue; _sh.Set("m", m.Matrix); GL.BindVertexArray(g.Vao); GL.DrawArrays(PrimitiveType.Triangles, 0, g.N); } GL.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha); GL.Disable(EnableCap.PolygonOffsetLine); GL.PolygonMode(TriangleFace.FrontAndBack, PolygonMode.Fill); }
        if (v.Grid) Grid(cam, vp, scr);
        if (v.Collision) foreach (var c in d.All<ColObj>()) { if (c.Hidden) continue; var l = Kept(c.Id, c.Faces, x => { foreach (var f in c.Faces) { var q = Export.ColColor(f.Mat); var fill = Lines.Rgba(q[0], q[1], q[2], .38f); for (int k = 1; k + 1 < f.V.Length; k++) x.Tri(f.V[0].F, f.V[k].F, f.V[k + 1].F, fill); for (int k = 0; k < f.V.Length; k++) x.Line(f.V[k].F, f.V[(k + 1) % f.V.Length].F, Lines.Rgba(q[0] * .8f, q[1] * .8f, q[2] * .8f, .9f), .7f); } }); GL.DepthMask(false); l.Draw(vp, scr, sel.Has(c.Id) && !sel.InFaces ? 1.6f : 1, .00002f * (cam.Flat ? .1f : 1)); GL.DepthMask(true); }
        _frame.Clear(); Marks(d, cam, v, sel, _frame); GL.DepthMask(false); GL.Disable(EnableCap.DepthTest); _frame.Draw(vp, scr, .22f); GL.Enable(EnableCap.DepthTest); _frame.Draw(vp, scr, 1, .00004f); Over.Draw(vp, scr, 1, .00006f); GL.Disable(EnableCap.DepthTest); Over.Draw(vp, scr, .35f); Top.Draw(vp, scr); GL.DepthMask(true);
        foreach (var (k, x) in _a.Where(x => !x.Value.Seen).ToList()) { GL.DeleteVertexArray(x.Vao); GL.DeleteBuffer(x.Vb); GL.DeleteBuffer(x.Sb); _a.Remove(k); }
        foreach (var (k, g) in _g.Where(x => !x.Value.Seen && d.Find(x.Key) == null).ToList()) { GL.DeleteVertexArray(g.Vao); GL.DeleteBuffer(g.Vb); GL.DeleteBuffer(g.Cb); _g.Remove(k); } foreach (var (k, c) in _c.Where(x => !x.Value.Seen && d.Find(x.Key) == null).ToList()) { c.L.Dispose(); _c.Remove(k); }
    }

    Lines Kept(int id, object key, Action<Lines> make) { if (!_c.TryGetValue(id, out var c)) _c[id] = c = new C(); c.Seen = true; if (!ReferenceEquals(c.Key, key)) { c.Key = key; c.L.Clear(); make(c.L); } return c.L; }
    /// <summary>A list that is changed in place must be made anew.</summary>
    public void Forget(int id) { if (_c.TryGetValue(id, out var c)) c.Key = new object(); }

    void Grid(Camera cam, Matrix4x4 vp, Vector2 scr)
    {
        float st = cam.Dist > 120000 ? 10000 : cam.Dist > 25000 ? 5000 : 1000; if (_gridStep != st) { _gridStep = st; _grid.Clear(); int n = 60; for (int i = -n; i <= n; i++) { bool ax = i == 0, big = i % 5 == 0; float a = big ? .30f : .14f, w = ax ? 1.6f : 1; _grid.Line(new(i * st, 0, -n * st), new(i * st, 0, n * st), ax ? Lines.Rgba(.35f, .62f, .95f, .55f) : Lines.Rgba(.75f, .72f, .68f, a), w); _grid.Line(new(-n * st, 0, i * st), new(n * st, 0, i * st), ax ? Lines.Rgba(.95f, .38f, .28f, .55f) : Lines.Rgba(.75f, .72f, .68f, a), w); } } GL.DepthMask(false); _grid.Draw(vp, scr); GL.DepthMask(true);
    }

    public static readonly Vector4 Red = new(.93f, .30f, .24f, 1), Blue = new(.32f, .60f, .98f, 1), Neutral = new(.95f, .80f, .35f, 1), Hang = new(.98f, .62f, .16f, 1), Edge = new(.98f, .36f, .60f, 1), Rung = new(.45f, .90f, .55f, 1), CornerC = new(.55f, .85f, .95f, 1);
    public static Vector4 ZoneColor(uint id) => ZoneKind.Key(id) switch { "zone.crawl" => new(.98f, .58f, .16f, 1), "zone.indoor" => new(.45f, .75f, .95f, 1), { } k when k.StartsWith("zone.kill") => new(.95f, .22f, .20f, 1), { } => new(.95f, .80f, .30f, 1), _ => new(.72f, .66f, .85f, 1) };
    static uint U(Vector4 c, float a) => Lines.Rgba(c.X, c.Y, c.Z, a);

    static void Marks(MapDoc d, Camera cam, ViewSet v, Selection sel, Lines l)
    {
        foreach (var i in d.Items)
        {
            if (i.Hidden && !sel.Has(i.Id)) continue; bool on = sel.Has(i.Id); float w = on ? 3.5f : 2; Vector4 T(Vector4 c) => on ? new(1, .55f, .2f, 1) : c;
            switch (i)
            {
                case ZoneObj z when v.Zones || on: { var c = T(ZoneColor(z.Z.Id)); l.Box(z.Z.Center.F, z.Z.Half.F, (float)z.Yaw!.Value, U(c, .95f), U(c, on ? .20f : .10f), on ? 2.5f : 1.3f); break; }
                case CornerObj q when v.Corners || on: { var c = T(CornerC); float y = (float)(q.C.Center.Y - q.C.Half.Y) + 40; var n = Item.Way(q.C.Raw != null ? 0 : q.C.Yaw / 65536.0 * 360).F; var s = new Vector3(n.Z, 0, -n.X); float h = (float)Math.Max(q.C.Half.X, q.C.Half.Z); var m = q.C.Center.F with { Y = y } - n * 250; l.Quad(m - s * h, m + s * h, m + s * h + n * 500, m - s * h + n * 500, U(c, on ? .4f : .22f)); l.Loop([m - s * h, m + s * h, m + s * h + n * 500, m - s * h + n * 500], U(c, .9f), on ? 2.5f : 1.2f); if (q.C.B != null) Arrow(l, m + s * h * .5f + n * 250, s, 350, U(c, 1), w); if (q.C.A != null) Arrow(l, m - s * h * .5f + n * 250, -s, 350, U(c, 1), w); break; }
                case CatchObj h2 when v.Moves || on: { var c = T(h2.Kind == CatchKind.Railing ? Hang : Edge); var a = h2.A.F; var b = h2.B.F; var o = h2.Out.F; l.Line(a, b, U(c, 1), on ? 6 : 4); float up = h2.Kind == CatchKind.Railing ? 1000 : 0; if (up > 0) { l.Line(a + Vector3.UnitY * up, b + Vector3.UnitY * up, U(c, 1), w); l.Line(a, a + Vector3.UnitY * up, U(c, .8f), w); l.Line(b, b + Vector3.UnitY * up, U(c, .8f), w); l.Quad(a, b, b + Vector3.UnitY * up, a + Vector3.UnitY * up, U(c, .16f)); } l.Quad(a, b, b - Vector3.UnitY * 1800, a - Vector3.UnitY * 1800, U(c, .10f)); Arrow(l, (a + b) / 2, o, 700, U(c, 1), w); break; }
                case LadderObj q when v.Moves || on: { var c = T(Rung); var f = Item.Way(q.Yaw!.Value).F; var s = new Vector3(f.Z, 0, -f.X) * 250; var b = q.Base.F - f * 30; for (int y = 0; y <= q.Height; y += 500) l.Line(b - s + Vector3.UnitY * y, b + s + Vector3.UnitY * y, U(c, 1), w); l.Line(b - s, b - s + Vector3.UnitY * q.Height, U(c, 1), w); l.Line(b + s, b + s + Vector3.UnitY * q.Height, U(c, 1), w); Arrow(l, b + Vector3.UnitY * (q.Height + 200), f, 600, U(c, 1), w); break; }
                case PlaceObj p when v.Places || on: { PlaceNames.Find(p.P.Name, out int li, out _); int team = li < 0 ? 0 : PlaceNames.Lists[li].team; var c = T(team == 1 ? Red : team == 2 ? Blue : Neutral); var b = p.P.Pos.F; bool sp = PlaceNames.IsSpawn(li); l.Circle(b + Vector3.UnitY * 30, Vector3.UnitX, Vector3.UnitZ, 350, U(c, 1), w, 20); if (sp) { l.Circle(b + Vector3.UnitY * 1700, Vector3.UnitX, Vector3.UnitZ, 180, U(c, 1), w, 14); for (int k = 0; k < 4; k++) { var r = new Vector3(MathF.Cos(k * MathF.PI / 2), 0, MathF.Sin(k * MathF.PI / 2)); l.Line(b + r * 350 + Vector3.UnitY * 30, b + r * 180 + Vector3.UnitY * 1700, U(c, .8f), w * .7f); } if (p.Yaw is { } y) Arrow(l, b + Vector3.UnitY * 900, Item.Way(y).F, 900, U(c, 1), w); } else if (Real.Contains(p.Id)) { if (p.Yaw is { } y) Arrow(l, b + Vector3.UnitY * 30 + Item.Way(y).F * 350, Item.Way(y).F, 600, U(c, 1), w); } else { var t = b + Vector3.UnitY * 1500; l.Line(b, t, U(c, 1), w); l.Tri(t, t + new Vector3(500, 250, 0), t + new Vector3(0, 500, 0), U(c, .8f)); } break; }
                case LightObj q when v.Lights || on: { var L = q.L; var c = new Vector4(MathF.Max(.25f, L.Rgb[0] / 255f), MathF.Max(.25f, L.Rgb[1] / 255f), MathF.Max(.25f, L.Rgb[2] / 255f), 1); var b = L.At.F; float px = cam.Pixel(b), r = Math.Clamp(px * 7, 30, 400); if (L.Kind == LightKind.Shade) { if (on) l.Box(((L.High + L.Low) / 2).F, ((L.High - L.Low) / 2).F, 0, U(T(c), .9f), U(c, .06f), 1.5f); else l.Box(((L.High + L.Low) / 2).F, ((L.High - L.Low) / 2).F, 0, U(c, .35f), 0, 1); break; }
                    foreach (var (x, y) in new[] { (Vector3.UnitX, Vector3.UnitY), (Vector3.UnitY, Vector3.UnitZ), (Vector3.UnitZ, Vector3.UnitX) }) l.Circle(b, x, y, r, U(T(c), 1), w, 12); var dir = L.Dir.F; if (L.Kind == LightKind.Tube) l.Line(b, b + dir * (float)L.Length, U(c, 1), 4); if (L.Kind == LightKind.Spot) Arrow(l, b, dir, Math.Max(600, r * 3), U(c, 1), w);
                    if (on) { float R = (float)(2 * L.HalfReach); if (L.Kind == LightKind.Spot) { float a = MathF.Acos(Math.Clamp((float)L.CosOuter, -1, 1)); var s = Vector3.Normalize(Vector3.Cross(dir, MathF.Abs(dir.Y) > .9f ? Vector3.UnitX : Vector3.UnitY)); var t = Vector3.Cross(dir, s); var e = b + dir * R * MathF.Cos(a); float q2 = R * MathF.Sin(a); l.Circle(e, s, t, q2, U(c, .8f), 1.5f); for (int k = 0; k < 8; k++) { float z = k * MathF.Tau / 8; l.Line(b, e + (s * MathF.Cos(z) + t * MathF.Sin(z)) * q2, U(c, .45f), 1); } } else foreach (var (x, y) in new[] { (Vector3.UnitX, Vector3.UnitY), (Vector3.UnitY, Vector3.UnitZ), (Vector3.UnitZ, Vector3.UnitX) }) l.Circle(b, x, y, R, U(c, .7f), 1.2f); } break; }
            }
        }
    }
    static void Arrow(Lines l, Vector3 p, Vector3 d, float n, uint c, float w) { var e = p + d * n; var s = Vector3.Cross(d, MathF.Abs(d.Y) > .9f ? Vector3.UnitX : Vector3.UnitY); if (s.LengthSquared() < 1e-6f) return; s = Vector3.Normalize(s); l.Line(p, e, c, w); l.Line(e, e - d * n * .28f + s * n * .16f, c, w); l.Line(e, e - d * n * .28f - s * n * .16f, c, w); }
}

/// <summary>Chosen items, and in face mode the chosen faces of one of them.</summary>
sealed class Selection
{
    public readonly List<int> Ids = []; public readonly HashSet<int> Faces = []; public bool InFaces; public int Rev;
    public bool Has(int id) => Ids.Contains(id); public int One => Ids.Count == 1 ? Ids[0] : 0;
    public void Set(int id) { Ids.Clear(); if (id != 0) Ids.Add(id); Faces.Clear(); Rev++; }
    public void Toggle(int id) { if (!Ids.Remove(id)) Ids.Add(id); Faces.Clear(); Rev++; }
    public void Set(IEnumerable<int> l) { var a = l.ToList(); Ids.Clear(); Ids.AddRange(a); Faces.Clear(); Rev++; }
    public void Clear() { Ids.Clear(); Faces.Clear(); Rev++; }
}
