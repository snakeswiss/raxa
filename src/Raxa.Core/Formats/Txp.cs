// SPDX-License-Identifier: GPL-2.0-or-later
using System.IO.Compression;
using Raxa.Core.Scene;

namespace Raxa.Core.Formats;

/// <summary>PSP texture bank (.txp): 16 or 256 colour pictures, stored in the PSP's 16 x 8 byte blocks.</summary>
public static class Txp
{
    public static bool Is(byte[] b)
    {
        if (b.Length < 0x20) return false;
        var r = new Bin(b); int n = r.I32(8), t = r.I32(12), m = r.I32(16), f = r.I32(20);
        return r.I32(0) == 0 && t == 0x20 && n is > 0 and < 5000 && m is > 0 and < 5000 && f == 0x20 + 16 * n && f + 0x30 * m <= b.Length;
    }

    public static Dictionary<uint, Picture> Read(byte[] b)
    {
        var r = new Bin(b); int nt = r.I32(8), to = r.I32(12), nf = r.I32(16), fo = r.I32(20);
        var pics = new Dictionary<int, Picture?>(); var o = new Dictionary<uint, Picture>();
        for (int i = 0; i < nf; i++)
        {
            int f = fo + 0x30 * i; uint type = r.U32(f), code = r.U32(f + 4) & 0xFFFFFF; int te = r.I32(f + 20);
            if (te < to || te >= to + 16 * nt) continue;
            if (!pics.TryGetValue(te, out var p)) { try { p = Decode(r, te); } catch (Exception e) when (e is FormatException or InvalidDataException) { p = null; } pics[te] = p; }
            if (p == null) continue;
            // the record names the part that is in use: pictures of odd sizes are filled up
            int w = r.U16(f + 12), h = r.U16(f + 14); if (w <= 0 || h <= 0 || w > p.W || h > p.H) (w, h) = (p.W, p.H); o[code] = new Picture(w, h, w == p.W && h == p.H ? p.Rgba : Part(p, w, h)) { Tiles = (type & 2) != 0, Adds = (type & 0x20) != 0 };
        }
        return o;
    }

    static byte[] Part(Picture p, int w, int h) { var o = new byte[4 * w * h]; for (int y = 0; y < h; y++) Buffer.BlockCopy(p.Rgba, 4 * y * p.W, o, 4 * y * w, 4 * w); return o; }

    static Picture Decode(Bin r, int e)
    {
        uint dims = r.U32(e), fmt = r.U32(e + 4); int po = r.I32(e + 8), co = r.I32(e + 12), w = (int)(dims & 0xFFF), h = (int)(dims >> 16 & 0xFFF), f = (int)(fmt & 0xF);
        if (f is not (4 or 5)) throw new FormatException($"texture format {f}");
        int bpp = f == 4 ? 4 : 8, unit = 128 / bpp, bw = (w + unit - 1) / unit * unit, rb = bw * bpp / 8;
        byte[] px;
        if ((fmt & 0x20000) != 0) { int n = r.I32(po); using var z = new ZLibStream(new MemoryStream(r.Bytes(po + 4, n)), CompressionMode.Decompress); using var m = new MemoryStream(); z.CopyTo(m); px = m.ToArray(); }
        else px = r.Bytes(po, Math.Max(0, co - po));
        int rows = (h + 7) & ~7; px = Unswizzle(px, rb, rows);
        var o = new byte[w * h * 4];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int v = bpp == 8 ? px[y * rb + x] : (px[y * rb + x / 2] >> (4 * (x & 1))) & 15, c = co + 4 * v, d = 4 * (y * w + x);
                o[d] = r.U8(c); o[d + 1] = r.U8(c + 1); o[d + 2] = r.U8(c + 2); o[d + 3] = r.U8(c + 3);
            }
        return new(w, h, o);
    }

    static byte[] Unswizzle(byte[] s, int rb, int rows)
    {
        var o = new byte[rb * rows]; int p = 0;
        for (int by = 0; by < rows; by += 8) for (int bx = 0; bx < rb; bx += 16) for (int y = 0; y < 8; y++, p += 16)
            if (p + 16 <= s.Length) Buffer.BlockCopy(s, p, o, (by + y) * rb + bx, 16);
        return o;
    }

    internal static byte[] Swizzle(byte[] s, int rb, int rows)
    {
        int r8 = (rows + 7) & ~7; var o = new byte[rb * r8]; int p = 0;
        for (int by = 0; by < r8; by += 8) for (int bx = 0; bx < rb; bx += 16) for (int y = 0; y < 8; y++, p += 16)
            if (by + y < rows) Buffer.BlockCopy(s, (by + y) * rb + bx, o, p, 16);
        return o;
    }

    public sealed record Item(uint Code, Picture Pic, int Bpp = 4);

    /// <summary>Sizes the PSP accepts: powers of two, 32 or more wide (16 colours) or 16 or more (256 colours), up to 512.</summary>
    public static (int w, int h) Fit(int w, int h, int max = 128, int bpp = 4)
    {
        static int P2(int v) { int p = 1; while (p * 1.42 < v) p *= 2; return p; }
        while ((max & (max - 1)) != 0) max += max & -max;
        return (Math.Clamp(P2(w), bpp == 4 ? 32 : 16, max), Math.Clamp(P2(h), 8, max));
    }

    public static byte[] Write(IReadOnlyList<Item> items)
    {
        int n = items.Count, tt = 0x20, ft = tt + 16 * n; var w = new Buf(ft + 0x30 * n);
        w.Set32(8, n); w.Set32(12, tt); w.Set32(16, n); w.Set32(20, ft);
        for (int i = 0; i < n; i++)
        {
            var (code, pic, bpp) = items[i]; int W = pic.W, H = pic.H;
            if (!System.Numerics.BitOperations.IsPow2(W) || !System.Numerics.BitOperations.IsPow2(H) || W < (bpp == 4 ? 32 : 16)) throw new ArgumentException($"texture {code:x6}: {W} x {H} is not a size the PSP takes");
            var (idx, pal) = Quantize(pic.Rgba, bpp == 4 ? 16 : 256); int rb = W * bpp / 8; var raw = new byte[rb * H];
            for (int k = 0; k < idx.Length; k++) if (bpp == 8) raw[k] = idx[k]; else raw[k / 2] |= (byte)(idx[k] << (4 * (k & 1)));
            w.Pad(16); int po = w.Length; w.Add(Swizzle(raw, rb, H)); int co = w.Length; w.Add(pal);
            int lw = System.Numerics.BitOperations.Log2((uint)W), lh = System.Numerics.BitOperations.Log2((uint)H), e = tt + 16 * i, f = ft + 0x30 * i;
            w.Set32(e, (uint)(W | lw << 12 | H << 16) | (uint)lh << 28); w.Set32(e + 4, bpp == 4 ? 4 : 5); w.Set32(e + 8, po); w.Set32(e + 12, co);
            bool soft = false; for (int k = 0; k < idx.Length && !soft; k++) soft = pal[4 * idx[k] + 3] < 250;
            w.Set32(f, (pic.Tiles ? 2 : 0) | (pic.Adds ? 0x20 : soft ? 0x10 : 0)); w.Set32(f + 4, code); w.Set32(f + 12, H << 16 | W); w.Set32(f + 20, e); w.SetF(f + 0x24, 1); w.SetF(f + 0x28, 1);
        }
        return w.ToArray();
    }

    /// <summary>At most n colours (k-means on alpha weighted colours); full transparency stays exact.</summary>
    public static (byte[] idx, byte[] pal) Quantize(byte[] px, int n)
    {
        int N = px.Length / 4; var idx = new byte[N]; var pal = new byte[4 * n]; var cnt = new Dictionary<uint, int>();
        bool clear = false; double cr = 0, cg = 0, cb = 0, cn = 0;
        for (int i = 0; i < N; i++)
        {
            if (px[4 * i + 3] < 4) { clear = true; continue; }
            uint c = BitConverter.ToUInt32(px, 4 * i); cnt[c] = cnt.GetValueOrDefault(c) + 1; cr += px[4 * i]; cg += px[4 * i + 1]; cb += px[4 * i + 2]; cn++;
        }
        int off = clear ? 1 : 0, k = n - off; var U = cnt.Keys.ToArray(); var F = new float[U.Length * 4]; var Wt = new float[U.Length];
        for (int i = 0; i < U.Length; i++) { float a = (U[i] >> 24) / 255f; F[4 * i] = (U[i] & 255) * a * .8f; F[4 * i + 1] = (U[i] >> 8 & 255) * a * 1.1f; F[4 * i + 2] = (U[i] >> 16 & 255) * a * .6f; F[4 * i + 3] = (U[i] >> 24) * .9f; Wt[i] = cnt[U[i]]; }
        var assign = new int[U.Length];
        if (U.Length <= k) for (int i = 0; i < U.Length; i++) { assign[i] = i; BitConverter.TryWriteBytes(pal.AsSpan(4 * (i + off)), U[i]); }
        else
        {
            var rnd = new Random(7); var C = new float[4 * k]; var d2 = new double[U.Length]; int first = Array.IndexOf(Wt, Wt.Max()); Array.Copy(F, 4 * first, C, 0, 4); Array.Fill(d2, double.MaxValue);
            for (int j = 1; j <= k; j++)
            {
                double sum = 0; for (int i = 0; i < U.Length; i++) { double d = D(F, i, C, j - 1); if (d < d2[i]) d2[i] = d; sum += d2[i] * Wt[i]; }
                if (j == k) break; double x = rnd.NextDouble() * sum; int pick = U.Length - 1; for (int i = 0; i < U.Length; i++) { x -= d2[i] * Wt[i]; if (x <= 0) { pick = i; break; } }
                Array.Copy(F, 4 * pick, C, 4 * j, 4);
            }
            var S = new double[k, 4]; var W = new double[k];
            for (int it = 0; it < (n > 16 ? 6 : 16); it++)
            {
                Array.Clear(S); Array.Clear(W); bool ch = false;
                for (int i = 0; i < U.Length; i++) { int b = 0; double bd = double.MaxValue; for (int j = 0; j < k; j++) { double d = D(F, i, C, j); if (d < bd) { bd = d; b = j; } } if (assign[i] != b) { assign[i] = b; ch = true; } for (int q = 0; q < 4; q++) S[b, q] += F[4 * i + q] * Wt[i]; W[b] += Wt[i]; }
                for (int j = 0; j < k; j++) if (W[j] > 0) for (int q = 0; q < 4; q++) C[4 * j + q] = (float)(S[j, q] / W[j]);
                if (!ch && it > 0) break;
            }
            var P = new double[k, 4]; Array.Clear(W);
            for (int i = 0; i < U.Length; i++) { double a = (U[i] >> 24) * Wt[i]; int b = assign[i]; P[b, 0] += (U[i] & 255) * a; P[b, 1] += (U[i] >> 8 & 255) * a; P[b, 2] += (U[i] >> 16 & 255) * a; P[b, 3] += a; W[b] += Wt[i]; }
            for (int j = 0; j < k; j++) if (W[j] > 0) { for (int q = 0; q < 3; q++) pal[4 * (j + off) + q] = (byte)Math.Clamp(Math.Round(P[j, q] / Math.Max(P[j, 3], 1e-9)), 0, 255); double al = P[j, 3] / W[j]; pal[4 * (j + off) + 3] = (byte)(al > 253 ? 255 : Math.Round(al)); }
        }
        if (clear && cn > 0) { pal[0] = (byte)(cr / cn); pal[1] = (byte)(cg / cn); pal[2] = (byte)(cb / cn); }
        var map = new Dictionary<uint, byte>(); for (int i = 0; i < U.Length; i++) map[U[i]] = (byte)(assign[i] + off);
        for (int i = 0; i < N; i++) idx[i] = px[4 * i + 3] < 4 ? (byte)0 : map[BitConverter.ToUInt32(px, 4 * i)];
        return (idx, pal);
        static double D(float[] a, int i, float[] b, int j) { double s = 0; for (int q = 0; q < 4; q++) { double d = a[4 * i + q] - b[4 * j + q]; s += d * d; } return s; }
    }
}
