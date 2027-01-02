// SPDX-License-Identifier: GPL-2.0-or-later
using System.Numerics;

namespace Raxa.Core.Scene;

/// <summary>How a face is drawn. The bits are the ones of the level model's mesh flags.</summary>
[Flags]
public enum Draw : uint
{
    Solid = 0,
    Late = 0x10,      // drawn after the characters, does not write depth (light cones)
    OneSide = 0x20,   // left out when seen from behind; without it both sides are drawn
    Unlit = 0x40,
    Clear = 0x80,     // the fog leaves it alone: sky, sun, hills far away
    Decal = 0x100,    // lies on another face
    Cutout = 0x200,   // picture with holes or soft edges
}

/// <summary>Triangle soup: three corners a triangle, nothing shared.</summary>
public sealed class Soup
{
    public int Count { get; private set; }
    public uint[] Tex = [];
    public Draw[] Mode = [];
    public int[] Order = [];
    public Vector3[] P = [], N = [];
    public Vector2[] UV = [];
    public float[] A = [];           // 0..255
    public Vector3[]? C;             // painted colour, 1 = the picture's own brightness

    public Soup(int capacity = 0) { if (capacity > 0) Grow(capacity); }

    void Grow(int n)
    {
        Array.Resize(ref Tex, n); Array.Resize(ref Mode, n); Array.Resize(ref Order, n);
        Array.Resize(ref P, 3 * n); Array.Resize(ref N, 3 * n); Array.Resize(ref UV, 3 * n); Array.Resize(ref A, 3 * n);
        if (C != null) Array.Resize(ref C, 3 * n);
    }

    public int Add(uint tex, Draw mode, int order = 0)
    {
        if (Count == Tex.Length) Grow(Math.Max(64, Count * 2));
        Tex[Count] = tex; Mode[Count] = mode; Order[Count] = order;
        return Count++;
    }

    public void Corner(int tri, int k, Vector3 p, Vector3 n, Vector2 uv, float a = 255, Vector3? c = null)
    {
        int i = 3 * tri + k;
        P[i] = p; N[i] = n; UV[i] = uv; A[i] = a;
        if (c is { } v) { if (C == null) { C = new Vector3[P.Length]; Array.Fill(C, Vector3.One); } C[i] = v; }
        else if (C != null) C[i] = Vector3.One;
    }

    /// <summary>Cuts every edge longer than max in the middle, again and again. Faces that share an edge are cut at the same place, so no gaps open.</summary>
    public Soup CutLong(float max)
    {
        var s = this; float q = max * max; bool Far(Soup z, int a, int b) => Vector3.DistanceSquared(z.P[a], z.P[b]) > q;
        for (int round = 0; round < 12; round++)
        {
            bool any = false; for (int t = 0; t < s.Count && !any; t++) any = Far(s, 3 * t, 3 * t + 1) || Far(s, 3 * t + 1, 3 * t + 2) || Far(s, 3 * t + 2, 3 * t); if (!any) return s; var r = new Soup();
            for (int t = 0; t < s.Count; t++)
            {
                int a = 3 * t, b = a + 1, c = a + 2; bool ab = Far(s, a, b), bc = Far(s, b, c), ca = Far(s, c, a); int n = (ab ? 1 : 0) + (bc ? 1 : 0) + (ca ? 1 : 0); if (n == 0) { r.AddFrom(s, t); continue; }
                void Face(params (int i, int j)[] v) { int x = r.Add(s.Tex[t], s.Mode[t], s.Order[t]); for (int k = 0; k < 3; k++) { var (i, j) = v[k]; if (i == j) r.Corner(x, k, s.P[i], s.N[i], s.UV[i], s.A[i], s.C?[i]); else { var m = s.N[i] + s.N[j]; r.Corner(x, k, (s.P[i] + s.P[j]) / 2, m.LengthSquared() > 1e-6f ? Vector3.Normalize(m) : s.N[i], (s.UV[i] + s.UV[j]) / 2, (s.A[i] + s.A[j]) / 2, s.C == null ? null : (s.C[i] + s.C[j]) / 2); } } }
                if (n == 3) { Face((a, a), (a, b), (c, a)); Face((a, b), (b, b), (b, c)); Face((c, a), (b, c), (c, c)); Face((a, b), (b, c), (c, a)); continue; }
                while (n == 1 ? !ab : !(ab && bc)) { (a, b, c) = (b, c, a); (ab, bc, ca) = (bc, ca, ab); }
                if (n == 1) { Face((a, a), (a, b), (c, c)); Face((a, b), (b, b), (c, c)); } else { Face((a, b), (b, b), (b, c)); Face((a, a), (a, b), (b, c)); Face((a, a), (b, c), (c, c)); }
            }
            s = r;
        }
        return s;
    }

    public void AddFrom(Soup s, int t)
    {
        int i = Add(s.Tex[t], s.Mode[t], s.Order[t]);
        for (int k = 0; k < 3; k++) Corner(i, k, s.P[3 * t + k], s.N[3 * t + k], s.UV[3 * t + k], s.A[3 * t + k], s.C?[3 * t + k]);
    }

    public void AddAll(Soup s) { for (int t = 0; t < s.Count; t++) AddFrom(s, t); }

    public Soup Where(Func<int, bool> keep) { var r = new Soup(); for (int t = 0; t < Count; t++) if (keep(t)) r.AddFrom(this, t); return r; }

    public Soup Clone() => Where(_ => true);

    public Vector3 FaceNormal(int t) => Vector3.Cross(P[3 * t + 1] - P[3 * t], P[3 * t + 2] - P[3 * t]);

    /// <summary>Turns every triangle so that it faces the way its corner normals look; makes missing normals.</summary>
    public void Orient()
    {
        for (int t = 0; t < Count; t++)
        {
            int i = 3 * t;
            var f = FaceNormal(t);
            var m = N[i] + N[i + 1] + N[i + 2];
            if (m.LengthSquared() < 1e-8f)
            {
                var u = f.LengthSquared() > 1e-12f ? Vector3.Normalize(f) : Vector3.UnitY;
                N[i] = N[i + 1] = N[i + 2] = u;
            }
            else if (Vector3.Dot(f, m) < 0) Flip(t);
        }
    }

    public void Flip(int t)
    {
        int a = 3 * t + 1, b = a + 1;
        (P[a], P[b]) = (P[b], P[a]); (N[a], N[b]) = (N[b], N[a]); (UV[a], UV[b]) = (UV[b], UV[a]); (A[a], A[b]) = (A[b], A[a]);
        if (C != null) (C[a], C[b]) = (C[b], C[a]);
    }

    public Soup Transformed(Matrix4x4 m)
    {
        var r = Clone();
        Matrix4x4.Invert(m, out var inv);
        var nm = Matrix4x4.Transpose(inv);
        for (int i = 0; i < 3 * Count; i++)
        {
            r.P[i] = Vector3.Transform(r.P[i], m);
            var n = Vector3.TransformNormal(r.N[i], nm);
            r.N[i] = n.LengthSquared() > 1e-12f ? Vector3.Normalize(n) : n;
        }
        if (m.GetDeterminant() < 0) for (int t = 0; t < Count; t++) r.Flip(t);
        return r;
    }

    public Box Bounds()
    {
        if (Count == 0) return Box.Empty;
        var lo = new Vector3(float.MaxValue); var hi = new Vector3(float.MinValue);
        for (int i = 0; i < 3 * Count; i++) { lo = Vector3.Min(lo, P[i]); hi = Vector3.Max(hi, P[i]); }
        return new(V3.From(lo), V3.From(hi));
    }

    /// <summary>Piece number of every triangle: faces that share a corner place belong together.</summary>
    public int[] Pieces(out int count, float weld = 1f)
    {
        var parent = new int[Count];
        for (int i = 0; i < Count; i++) parent[i] = i;
        int Find(int x) { while (parent[x] != x) x = parent[x] = parent[parent[x]]; return x; }
        var at = new Dictionary<(int, int, int), int>();
        for (int i = 0; i < 3 * Count; i++)
        {
            var p = P[i] / weld;
            var k = ((int)MathF.Round(p.X), (int)MathF.Round(p.Y), (int)MathF.Round(p.Z));
            if (at.TryGetValue(k, out var o)) { int a = Find(o), b = Find(i / 3); if (a != b) parent[b] = a; }
            else at[k] = i / 3;
        }
        var id = new Dictionary<int, int>(); var r = new int[Count];
        for (int i = 0; i < Count; i++) { int f = Find(i); if (!id.TryGetValue(f, out var n)) id[f] = n = id.Count; r[i] = n; }
        count = id.Count;
        return r;
    }
}

/// <summary>A picture, RGBA8, top row first.</summary>
public sealed class Picture(int w, int h, byte[] rgba)
{
    public int W = w, H = h;
    public byte[] Rgba = rgba;
    /// <summary>False: the picture must not repeat outside 0..1.</summary>
    public bool Tiles = true;
    /// <summary>It adds its light to what is behind it: a sun, a moon, a lamp's glow.</summary>
    public bool Adds;
    /// <summary>A readable name when one is known.</summary>
    public string? Name;

    public bool HasHoles { get { for (int i = 3; i < Rgba.Length; i += 4) if (Rgba[i] < 200) return true; return false; } }

    public Picture Resized(int nw, int nh)
    {
        if (nw == W && nh == H) return this;
        var o = new byte[nw * nh * 4];
        double sx = (double)W / nw, sy = (double)H / nh;
        for (int y = 0; y < nh; y++)
            for (int x = 0; x < nw; x++)
            {
                double x0 = x * sx, x1 = Math.Max(x0 + sx, x0 + 1e-6), y0 = y * sy, y1 = y0 + sy, r = 0, g = 0, b = 0, a = 0, w = 0;
                for (int v = (int)y0; v < Math.Min(H, Math.Ceiling(y1)); v++)
                    for (int u = (int)x0; u < Math.Min(W, Math.Ceiling(x1)); u++)
                    {
                        double f = Math.Max(0, (Math.Min(x1, u + 1) - Math.Max(x0, u)) * (Math.Min(y1, v + 1) - Math.Max(y0, v)));
                        int i = 4 * (v * W + u); double al = Rgba[i + 3] * f;
                        r += Rgba[i] * al; g += Rgba[i + 1] * al; b += Rgba[i + 2] * al; a += al; w += f;
                    }
                int j = 4 * (y * nw + x);
                if (a > 0) { o[j] = (byte)Math.Round(r / a); o[j + 1] = (byte)Math.Round(g / a); o[j + 2] = (byte)Math.Round(b / a); }
                o[j + 3] = (byte)Math.Round(w > 0 ? a / w : 0);
            }
        return new(nw, nh, o) { Tiles = Tiles, Adds = Adds, Name = Name };
    }
}
