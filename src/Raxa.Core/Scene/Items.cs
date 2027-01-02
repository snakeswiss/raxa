// SPDX-License-Identifier: GPL-2.0-or-later
using System.Numerics;
using Raxa.Core.Formats;

namespace Raxa.Core.Scene;

/// <summary>What the game does with a model.</summary>
public enum Role { Level, Prop, Sky, Guide }
/// <summary>How collision is made from a model.</summary>
public enum ColMode { None, Faces, Box }
public enum CatchKind { Ledge = 0, Railing = 3 }
/// <summary>Parts of the stage that an item belongs to: a save writes only the parts that changed.</summary>
[Flags]
public enum Part { None = 0, Model = 1, Collision = 2, Places = 4, Light = 8, Script = 16, Textures = 32, Look = 64 }

/// <summary>One thing on the map. Items are never changed in place: MapDoc.Own gives a copy that may be changed.</summary>
public abstract class Item
{
    public int Id, Stamp;
    public string Name = "";
    public bool Hidden, Locked;
    /// <summary>Made by the automatic collision, which takes it away again when it runs anew. Gone as soon as somebody changes the thing.</summary>
    public bool Auto;
    public abstract Part Part { get; }
    public abstract V3 Position { get; set; }
    public abstract Box Bounds();
    /// <summary>Turn round the vertical axis in degrees; null: it has none.</summary>
    public virtual double? Yaw { get => null; set { } }
    public virtual Item Copy() => (Item)MemberwiseClone();
    public virtual void Move(V3 d) => Position += d;
    /// <summary>Degrees round the vertical axis through a point.</summary>
    public virtual void Turn(V3 pivot, double deg) { var p = Position - pivot; Position = pivot + Spin(p, deg); if (Yaw is { } y) Yaw = Wrap(y + deg); }
    public static double Wrap(double d) { d %= 360; return d < 0 ? d + 360 : d; }
    /// <summary>0 degrees looks along +Z, 90 along +X.</summary>
    public static V3 Spin(V3 p, double deg) { double a = deg * Math.PI / 180, c = Math.Cos(a), s = Math.Sin(a); return new(p.X * c + p.Z * s, p.Y, -p.X * s + p.Z * c); }
    public static V3 Way(double deg) => Spin(new(0, 0, 1), deg);
}

public sealed class MeshObj : Item
{
    public Soup Mesh = new();
    public Vector3 Pos, Scale = Vector3.One;
    public Quaternion Rot = Quaternion.Identity;
    public Role Role;
    public ColMode Collide;
    public uint ColMat = Surface.Auto;
    public int Sound;
    /// <summary>Prop or sky: model of the stage it shows (name without .mdp).</summary>
    public string? Model;
    /// <summary>Number of the scenery command in the scripts, -1 = new.</summary>
    public int Record = -1;
    /// <summary>Prop or sky: turn in degrees a tick round X, Y and Z.</summary>
    public Vector3 Rotor;
    /// <summary>Prop: its picture moves, 4096 = one picture width a tick.</summary>
    public Drift? Drift;
    /// <summary>Prop: all places share one model with its own colours, the lamps of the stage leave it alone. Saves memory.</summary>
    public bool Shared;
    /// <summary>The script places it as background (option X) like a sky.</summary>
    public bool Behind;
    /// <summary>Light file that the script gives it (code of its name), 0 = the one of the level.</summary>
    public uint Lamp;
    /// <summary>A light file of its own that goes along with the model, null = none.</summary>
    public byte[]? Glow;
    /// <summary>The level as it is in the file.</summary>
    public bool Original;
    /// <summary>A thing that the program makes: its statement, the named place it stands on (0 = numbers) and where it was read.</summary>
    public string? Key; public uint Seat; public V3 From;
    Box? _b;

    public override Part Part => Role switch { Role.Level => Part.Model, Role.Guide => Part.None, _ => Part.Script };
    public Matrix4x4 Matrix => Matrix4x4.CreateScale(Scale) * Matrix4x4.CreateFromQuaternion(Rot) * Matrix4x4.CreateTranslation(Pos);
    public override V3 Position { get => V3.From(Pos); set { Pos = value.F; _b = null; } }
    public override double? Yaw { get => Wrap(Euler(Rot).Y); set { if (value is { } v) { var e = Euler(Rot); Rot = FromEuler(new(e.X, (float)v, e.Z)); _b = null; } } }
    public override void Turn(V3 pivot, double deg) { Pos = (pivot + Spin(V3.From(Pos) - pivot, deg)).F; Rot = Quaternion.Normalize(Rot * Quaternion.CreateFromAxisAngle(Vector3.UnitY, (float)(deg * Math.PI / 180))); _b = null; }
    public override Item Copy() { var m = (MeshObj)MemberwiseClone(); m._b = null; return m; }
    public void Touch() => _b = null;
    public Soup World() => Matrix.IsIdentity ? Mesh : Mesh.Transformed(Matrix);

    public override Box Bounds()
    {
        if (_b is { } b) return b; var l = Mesh.Bounds(); if (l.IsEmpty) { _b = new Box(Position, Position); return _b.Value; }
        var o = Box.Empty; var m = Matrix; for (int i = 0; i < 8; i++) o.Add(new V3((i & 1) != 0 ? l.Hi.X : l.Lo.X, (i & 2) != 0 ? l.Hi.Y : l.Lo.Y, (i & 4) != 0 ? l.Hi.Z : l.Lo.Z).Transform(m)); _b = o; return o;
    }

    /// <summary>Degrees, turned round X, then Y, then Z.</summary>
    /// <summary>Turns in degrees, written the plain way: 0 170 0, not 180 10 180.</summary>
    public static Vector3 Euler(Quaternion q)
    {
        var a = Raw(q); var b = new Vector3(a.X - 180, 180 - a.Y, a.Z - 180); static float W(float x) { x = MathF.Abs(x % 360); return MathF.Min(x, 360 - x); } if (W(a.X) + W(a.Z) <= W(b.X) + W(b.Z) + .01f) return a; static float N(float x) => x <= -180 ? x + 360 : x > 180 ? x - 360 : x; return new(N(b.X), N(b.Y), N(b.Z));
    }
    static Vector3 Raw(Quaternion q)
    {
        var m = Matrix4x4.CreateFromQuaternion(q); double sy = -m.M13; const double D = 180 / Math.PI;
        if (Math.Abs(sy) < .99999) return new((float)(Math.Atan2(m.M23, m.M33) * D), (float)(Math.Asin(sy) * D), (float)(Math.Atan2(m.M12, m.M11) * D));
        return new((float)(Math.Atan2(-m.M32, m.M22) * D), (float)(Math.Asin(Math.Clamp(sy, -1, 1)) * D), 0);
    }
    public static Quaternion FromEuler(Vector3 d) => Quaternion.CreateFromRotationMatrix(Matrix4x4.CreateRotationX(d.X * MathF.PI / 180) * Matrix4x4.CreateRotationY(d.Y * MathF.PI / 180) * Matrix4x4.CreateRotationZ(d.Z * MathF.PI / 180));
}

/// <summary>A set of collision faces.</summary>
public sealed class ColObj : Item
{
    public List<ColFace> Faces = [];
    /// <summary>Id of the model it was made from, 0 = none.</summary>
    public int From;
    Box? _b;
    public override Part Part => Part.Collision;
    public override V3 Position { get => Bounds().Center; set => Move(value - Position); }
    public override void Move(V3 d) { Faces = Faces.ConvertAll(f => new ColFace { V = Array.ConvertAll(f.V, p => p + d), Mat = f.Mat, Hash = f.Hash, Normal = f.Normal }); _b = null; }
    public override void Turn(V3 pivot, double deg) { Faces = Faces.ConvertAll(f => new ColFace { V = Array.ConvertAll(f.V, p => pivot + Spin(p - pivot, deg)), Mat = f.Mat, Hash = f.Hash, Normal = f.Normal is { } n ? Spin(n, deg) : null }); _b = null; }
    public override Item Copy() { var c = (ColObj)MemberwiseClone(); c.Faces = [.. Faces]; c._b = null; return c; }
    public override Box Bounds() { if (_b is { } b) return b; b = Box.Empty; foreach (var f in Faces) foreach (var p in f.V) b.Add(p); if (b.IsEmpty) b = new(V3.Zero, V3.Zero); _b = b; return b; }
    public void Touch() => _b = null;
}

public sealed class ZoneObj : Item
{
    public ColZone Z = new();
    public override Part Part => Part.Collision;
    public override V3 Position { get => Z.Center; set { Z.Center = value; Changed(); } }
    public override double? Yaw { get => Wrap(Z.Yaw / 65536 * 360); set { Z.Yaw = (value ?? 0) / 360 * 65536; Z.Rot = null; Changed(); } }
    public void Changed() { Z.Raw = null; Z.Cells = null; }
    public override Item Copy() { var c = (ZoneObj)MemberwiseClone(); c.Z = Z.Clone(); return c; }
    public override Box Bounds() { var a = Item.Way(Yaw ?? 0).Abs; var h = new V3(Z.Half.X * a.Z + Z.Half.Z * a.X, Z.Half.Y, Z.Half.X * a.X + Z.Half.Z * a.Z); return new(Z.Center - h, Z.Center + h); }
}

/// <summary>Wall corner node (lean out and look round the end of a wall).</summary>
public sealed class CornerObj : Item
{
    public ColCorner C = new();
    public override Part Part => Part.Collision;
    public override V3 Position { get => C.Center; set { var d = value - C.Center; C.Center = value; C.Place += d; C.Cells = null; } }
    public override Item Copy() { var c = (CornerObj)MemberwiseClone(); c.C = C.Clone(); return c; }
    public override void Turn(V3 pivot, double deg)
    {
        if (C.Raw != null) return; var c = pivot + Spin(C.Center - pivot, deg); double y = C.Yaw / 65536.0 * 360 + deg; var n = Way(y); var side = Way(y + 90).Abs; double half = Math.Max(C.Half.X, C.Half.Z);
        string K(int[]? s) => s == null ? "none" : Math.Abs(new V3(s[0], 0, s[2]).Dot(new V3(1, 0, 1))) > 0 && Math.Sqrt((double)s[0] * s[0] + (double)s[2] * s[2]) > 2200 ? "along" : "end";
        C = WallCorner.Node(C.Id, c - n * 250, c.Y - C.Half.Y, n, half, K(C.A), K(C.B), C.Half.Y);
    }
    public override double? Yaw { get => C.Raw != null ? null : C.Yaw / 65536.0 * 360; set { if (value is { } v && C.Raw == null) Turn(C.Center - Way(C.Yaw / 65536.0 * 360) * 250, v - C.Yaw / 65536.0 * 360); } }
    public override Box Bounds() => new(C.Center - C.Half, C.Center + C.Half);
}

/// <summary>Railing to climb over and hang from, or open ledge that catches who falls.</summary>
public sealed class CatchObj : Item
{
    public CatchKind Kind = CatchKind.Railing;
    /// <summary>The line at the height of the floor, on the outer face; it runs to the right of who looks out.</summary>
    public V3 A, B;
    public uint Zone, Line;
    public int Steps = 3;
    // as in the file, as long as nobody changes it
    public ColZone? OldZone; public ColLine? OldLine; public List<ColFace> Rim = []; public (int Kind, int Yaw, int Steps)? OldCall;
    public V3 Out { get { var d = (B - A).Unit; return new(-d.Z, 0, d.X); } }
    public override Part Part => Part.Collision | Part.Script;
    public override V3 Position { get => (A + B) / 2; set => Move(value - Position); }
    public override void Move(V3 d) { A += d; B += d; Fresh(); }
    public override void Turn(V3 pivot, double deg) { A = pivot + Spin(A - pivot, deg); B = pivot + Spin(B - pivot, deg); Fresh(); }
    public override double? Yaw { get => Wrap(Math.Atan2(Out.X, Out.Z) * 180 / Math.PI); set { if (value is { } v) Turn(Position, v - Yaw!.Value); } }
    public void Fresh() { OldZone = null; OldLine = null; Rim = []; }
    public double Length => (B - A).Length;
    public override Box Bounds() { var b = Box.Empty; b.Add(A); b.Add(B); b.Lo -= V3.One * 100; b.Hi += new V3(100, Kind == CatchKind.Railing ? 1000 : 100, 100); return b; }
}

public sealed class LadderObj : Item
{
    public V3 Base; public int Height = 3000, Turn16;
    public uint Key, FootZone, TopZone;
    public bool OnMap;
    public ColZone? OldFoot, OldTop;
    public override Part Part => Part.Collision | Part.Script;
    public override V3 Position { get => Base; set { Base = value; Fresh(); } }
    /// <summary>The way the climber looks; the game takes quarter turns only.</summary>
    public override double? Yaw { get => Wrap(Turn16 / 65536.0 * 360); set { Turn16 = (int)Math.Round((value ?? 0) / 90) * 16384 & 0xFFFF; Fresh(); } }
    public void Fresh() { OldFoot = OldTop = null; }
    /// <summary>Names that no other ladder of the map has.</summary>
    public static void NewIds(MapDoc d, LadderObj l) { var used = d.All<LadderObj>().Where(x => x != l).Select(x => x.Key).ToHashSet(); for (uint k = 0; k < StageScript.MaxLadders + 8; k++) { uint key = (k + 1) << 24 | 0x65E832; if (used.Contains(key)) continue; l.Key = key; l.FootZone = d.FreeId(0x018784 + 0x8000 * k); l.TopZone = d.FreeId(0x159B54 + 2 * k); l.Fresh(); return; } }
    public override Box Bounds() => new(Base - new V3(300, 0, 300), Base + new V3(300, Height, 300));
}

public sealed class PlaceObj : Item
{
    public ColPlace P = new();
    public override Part Part => Part.Places;
    public override V3 Position { get => P.Pos; set => P.Pos = value; }
    public override double? Yaw { get => P.Yaw is { } y ? y / 65536.0 * 360 : null; set { if (value is { } v) P.Yaw = (int)Math.Round(Wrap(v) / 360 * 65536) & 0xFFFF; } }
    public override Item Copy() { var c = (PlaceObj)MemberwiseClone(); c.P = new ColPlace { Name = P.Name, Pos = P.Pos, Yaw = P.Yaw }; return c; }
    public override Box Bounds() => new(P.Pos - new V3(300, 0, 300), P.Pos + new V3(300, 1800, 300));
}

public sealed class LightObj : Item
{
    public Light L = new();
    public override Part Part => Part.Light;
    public override V3 Position { get => L.At; set { var d = value - L.At; L.At = value; L.High += d; L.Low += d; } }
    public override Item Copy() { var c = (LightObj)MemberwiseClone(); c.L = L.Clone(); return c; }
    public override void Turn(V3 pivot, double deg) { Position = pivot + Spin(Position - pivot, deg); L.Dir = Spin(L.Dir, deg); }
    public override Box Bounds()
    {
        if (L.Kind == LightKind.Shade) return new(L.Low, L.High); var b = new Box(L.At - V3.One * 200, L.At + V3.One * 200); if (L.Kind == LightKind.Tube) b.Add(L.At + L.Dir * L.Length); return b;
    }
}

/// <summary>A picture of the stage.</summary>
public sealed class TexEntry
{
    public uint Code; public Picture Pic = null!; public string Name = ""; public string? File; public int Colors = 16; public bool Changed;
    public TexEntry Copy() => (TexEntry)MemberwiseClone();
}

/// <summary>Fog, background and light of the soldiers, from the stage script.</summary>
public sealed record Look
{
    public double FogNear { get; init; } = 10000; public double FogFar { get; init; } = 60000;
    public Vector3 Fog { get; init; } = new(40, 44, 52); public int FogLeast { get; init; } public int FogMost { get; init; } = 100;
    public Vector3 Back { get; init; } = new(20, 22, 28);
    public Vector3 SoldierDir { get; init; } = new(-30, -80, -40); public Vector3 SoldierSun { get; init; } = new(110, 110, 100); public Vector3 SoldierAmbient { get; init; } = new(70, 74, 82);
    public double Far { get; init; } = 100000;
}
