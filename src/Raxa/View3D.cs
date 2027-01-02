// SPDX-License-Identifier: GPL-2.0-or-later
using System.Numerics;
using ImGuiNET;
using Raxa.Core;
using Raxa.Core.Formats;
using Raxa.Core.Scene;
using Raxa.Render;
using Raxa.Ui;

namespace Raxa;

enum Tool { Select, Move, Turn, Scale, Shape, Zone, Lamp, Rail, Ledge, Ladder, Corner, Place, Prop, ColQuad, Soldier, Stop, Gear }

/// <summary>The 3D view: camera, choosing, moving, placing.</summary>
sealed partial class App
{
    Tool _tool = Tool.Select; Vector2 _vp, _vs; bool _hover; readonly Dictionary<object, Solid> _picks = new(ReferenceEqualityComparer.Instance); readonly List<V3> _clicks = []; (V3 p, V3 n, int item)? _at; Vector2 _down; bool _moved; int _grab = -1, _grabHover = -1; V3 _grabFrom, _pivot; double _grabT, _grabTurn; int _dragNo; Dictionary<int, Item> _before = []; public double Snap = 0; public bool Snapping;
    public ShapeSpec Shape = ShapeSpec.Default(ShapeKind.Box); public int ZoneType; public LightKind LampKind = LightKind.Lamp; public string? PropModel; List<CatchObj>? _finds; Report? _report;

    public void UseTool(Tool t) { _tool = t; _clicks.Clear(); if (t is not (Tool.Select or Tool.Move or Tool.Turn or Tool.Scale)) Sel.InFaces = false; }

    // ---------------------------------------------------------------- choosing
    Solid Pick(object key, Func<Solid> make) { if (!_picks.TryGetValue(key, out var s)) { if (_picks.Count > 400) _picks.Clear(); _picks[key] = s = make(); } return s; }

    const int Cols = -1, Meshes = -2;
    /// <summary>Surface under the mouse. solidOnly: for placing, models and collision only.</summary>
    (V3 p, V3 n, int item, int face)? Hit(Vector2 mouse, bool solidOnly, int only = 0)
    {
        var (o, d) = Cam.Ray(mouse); float best = float.MaxValue; (V3, V3, int, int)? r = null; var v = View;
        foreach (var i in Doc!.Items)
        {
            if (i.Hidden || only > 0 && i.Id != only || only == Cols && i is not ColObj || only == Meshes && i is not MeshObj) continue;
            if (i is MeshObj m && m.Mesh.Count > 0 && m.Role != Role.Sky && (m.Role switch { Role.Prop => v.Props, Role.Guide => v.Guides, _ => v.Model } || only > 0))
            {
                var mt = m.Matrix; if (!Matrix4x4.Invert(mt, out var inv)) continue; var s = Pick(m.Mesh, () => Solid.Of(m.Mesh)); var lo = Vector3.Transform(o, inv); var ld = Vector3.TransformNormal(d, inv); bool side = v.OneSide && mt.GetDeterminant() > 0; var mesh = m.Mesh; if (s.Cast(lo, ld, best, out float t, out int tri, 0, side ? k => (mesh.Mode[s.Ref[k]] & (Draw.Cutout | Draw.OneSide)) == Draw.Cutout || Vector3.Dot(s.N[k], ld) < 0 : null)) { best = t; var n = Vector3.TransformNormal(s.N[tri], Matrix4x4.Transpose(inv)); n = Vector3.Normalize(n); if (Vector3.Dot(n, d) > 0) n = -n; r = (V3.From(o + d * t), V3.From(n), i.Id, s.Ref[tri]); }
            }
            else if (i is ColObj c && c.Faces.Count > 0 && (v.Collision || only != 0 || solidOnly && !Doc.All<MeshObj>().Any(q => q.Role == Role.Level && !q.Hidden))) { var s = Pick(c.Faces, () => Solid.Of(c.Faces)); if (s.Cast(o, d, best - .5f, out float t, out int tri, 1)) { best = t; r = (V3.From(o + d * t), V3.From(s.N[tri]), i.Id, s.Ref[tri]); } }
        }
        if (solidOnly && r == null && MathF.Abs(d.Y) > 1e-4f) { float t = -o.Y / d.Y; if (t > 0 && t < 400000) r = (V3.From(o + d * t), V3.Up, 0, -1); } return r;
    }

    int PickItem(Vector2 mouse)
    {
        var (o, d) = Cam.Ray(mouse); var v = View; float near = float.MaxValue; int id = 0; var wall = Hit(mouse, false); float lim = wall is { } w ? Vector3.Distance(o, w.p.F) + 300 : float.MaxValue; bool Shown(Item i) => i switch { ZoneObj => v.Zones, CornerObj => v.Corners, CatchObj or LadderObj => v.Moves, PlaceObj => v.Places, GuardObj or ThingObj => v.Places || Step == Step.Spawns || Doc!.Mission == null, LightObj => v.Lights, _ => false };
        foreach (var i in Doc!.Items)
        {
            if (i.Hidden || !Shown(i)) continue; float t = float.MaxValue; if (i is LightObj { L.Kind: not LightKind.Shade } l) { if (Cam.Screen(l.L.At.F) is { } s && Vector2.Distance(s, mouse) < 12) t = Vector3.Distance(o, l.L.At.F); }
            else if (i is CatchObj c) { if (Cam.Screen(c.A.F) is { } a && Cam.Screen(c.B.F) is { } b && SegDist(mouse, a, b) < 9 || c.Kind == CatchKind.Railing && Cam.Screen(c.A.F + Vector3.UnitY * 1000) is { } e && Cam.Screen(c.B.F + Vector3.UnitY * 1000) is { } f && SegDist(mouse, e, f) < 9) t = Vector3.Distance(o, c.Position.F); }
            else { var b = _shown.TryGetValue(i.Id, out var sh) && i is GuardObj or ThingObj { Kind: ThingKind.Dog } ? new Box(sh.at - new V3(350, 0, 350), sh.at + new V3(350, i is GuardObj ? 1850 : 1000, 350)) : i.Bounds(); if (RayBox(o, d, b.Lo.F, b.Hi.F, out float h)) t = h + (i is ZoneObj ? 400 : 0); } if (t < near && t < lim + (i is ZoneObj ? 0 : 1500)) { near = t; id = i.Id; }
        }
        if (id != 0) return id; return wall is { item: not 0 } q && Doc.Find(q.item) is { Locked: false } ? q.item : 0;
    }
    static float SegDist(Vector2 p, Vector2 a, Vector2 b) { var d = b - a; float k = Math.Clamp(Vector2.Dot(p - a, d) / MathF.Max(1e-4f, d.LengthSquared()), 0, 1); return Vector2.Distance(p, a + d * k); }
    static bool RayBox(Vector3 o, Vector3 d, Vector3 lo, Vector3 hi, out float t) { t = 0; float a = 0, b = float.MaxValue; for (int i = 0; i < 3; i++) { if (MathF.Abs(d[i]) < 1e-9f) { if (o[i] < lo[i] || o[i] > hi[i]) return false; continue; } float x = (lo[i] - o[i]) / d[i], y = (hi[i] - o[i]) / d[i]; if (x > y) (x, y) = (y, x); a = MathF.Max(a, x); b = MathF.Min(b, y); } t = a; return a <= b; }

    // ---------------------------------------------------------------- frame
    void Viewport(Vector2 pos, Vector2 size, float dt)
    {
        _vp = pos; _vs = size; ImGui.SetCursorScreenPos(pos); var io = ImGui.GetIO(); float sc = io.DisplayFramebufferScale.X; _target.Size((int)(size.X * sc), (int)(size.Y * sc)); Cam.W = Math.Max(1, (int)size.X); Cam.H = Math.Max(1, (int)size.Y); Cam.Tick(dt);
        ImGui.SetNextItemAllowOverlap(); ImGui.InvisibleButton("##view", size, ImGuiButtonFlags.MouseButtonLeft | ImGuiButtonFlags.MouseButtonRight | ImGuiButtonFlags.MouseButtonMiddle); _hover = ImGui.IsItemHovered(); bool act = ImGui.IsItemActive(); W.Seen["view"] = (pos, pos + size); var m = io.MousePos - pos; if (Walking) WalkTick(dt); else { Navigate(io, act, dt); Work3D(io, m); }
        PlayCast(dt); OverMarks(m); _target.Begin(); Scene.Draw(Doc!, Cam, Walking ? WalkView : View, Sel, new(Theme.View.X, Theme.View.Y, Theme.View.Z)); _target.End(); var dl = ImGui.GetWindowDrawList(); dl.AddImage(_target.Tex, pos, pos + size, new(0, 1), new(1, 0)); DrawTint(dl, pos, pos + size); dl.PushClipRect(pos, pos + size, true); if (!Walking) { Labels(dl); Gizmo(dl, io, m); } dl.PopClipRect(); if (Scene.Busy) dl.AddText(pos + new Vector2(14, size.Y - 26 * Theme.S), 0xFFFFFFFF, Loc.Show(L("Working out the light ...")));
    }

    Vector2 _rdown; bool _flew;
    void Navigate(ImGuiIOPtr io, bool act, float dt)
    {
        if (_hover && io.MouseWheel != 0) { var h = Hit(io.MousePos - _vp, false); Cam.Zoom(io.MouseWheel, h?.p.F); }
        if (_hover && ImGui.IsMouseClicked(ImGuiMouseButton.Right)) { _rdown = io.MousePos; _flew = false; } if (_hover && ImGui.IsMouseReleased(ImGuiMouseButton.Right) && !_flew && Vector2.Distance(_rdown, io.MousePos) < 4) { if (_tool is not (Tool.Select or Tool.Move or Tool.Turn or Tool.Scale)) { UseTool(Tool.Select); return; } int id = PickItem(io.MousePos - _vp); if (id != 0 && !Sel.Has(id) && !Sel.InFaces) Sel.Set(id); _ctx = true; _ctxAt = io.MousePos - _vp; }
        if (!act) return; var d = io.MouseDelta; bool mid = ImGui.IsMouseDown(ImGuiMouseButton.Middle), left = ImGui.IsMouseDown(ImGuiMouseButton.Left); if (mid && BlenderKeys && !io.KeyShift || left && io.KeyAlt) { if (mid && io.KeyCtrl) Cam.Zoom(-d.Y * .05f); else Cam.Orbit(d.X, d.Y); } else if (mid || ImGui.IsMouseDown(ImGuiMouseButton.Right) && io.KeyShift && !_flew) Cam.Pan(d.X, d.Y);
        else if (ImGui.IsMouseDown(ImGuiMouseButton.Right)) { if (d != default && Vector2.Distance(_rdown, io.MousePos) > 3 || _flew) { _flew = true; Cam.Look(d.X, d.Y); } var v = Vector3.Zero; bool K(ImGuiKey k) => ImGui.IsKeyDown(k); if (K(ImGuiKey.W) || K(ImGuiKey.UpArrow)) v += Cam.Dir; if (K(ImGuiKey.S) || K(ImGuiKey.DownArrow)) v -= Cam.Dir; if (K(ImGuiKey.D) || K(ImGuiKey.RightArrow)) v += Cam.Right; if (K(ImGuiKey.A) || K(ImGuiKey.LeftArrow)) v -= Cam.Right; if (K(ImGuiKey.E)) v += Vector3.UnitY; if (K(ImGuiKey.Q)) v -= Vector3.UnitY; if (v != Vector3.Zero) { _flew = true; Cam.Walk(Vector3.Normalize(v) * dt * 9000 * Set.Speed * (io.KeyShift ? 4 : 1)); } }
        else if (ImGui.IsMouseDown(ImGuiMouseButton.Left) && _grab < 0 && _moved && _tool is Tool.Select or Tool.Move or Tool.Turn or Tool.Scale && _grab < 0 && ImGui.IsMouseDown(ImGuiMouseButton.Left) && _moved) Cam.Orbit(d.X, d.Y);
    }

    void Work3D(ImGuiIOPtr io, Vector2 m)
    {
        bool placing = _tool is not (Tool.Select or Tool.Move or Tool.Turn or Tool.Scale); _at = null; if ((_hover || _drag is { kind: "cast" } && m.X > 0 && m.Y > 0 && m.X < _vs.X && m.Y < _vs.Y) && placing && Hit(m, true) is { } h) { var p = h.p; if (Snapping && Snap > 0) p = SnapTo(p); _at = (p, h.n, h.item); }
        if (_hover && ImGui.IsMouseClicked(ImGuiMouseButton.Left)) { _down = m; _moved = false; if (_grabHover >= 0 && !placing) StartGrab(m); }
        if (ImGui.IsMouseDown(ImGuiMouseButton.Left) && Vector2.Distance(_down, m) > 4) _moved = true; if (_grab >= 0) { if (ImGui.IsMouseDown(ImGuiMouseButton.Left)) DragGrab(m); else { EndGrab(); return; } }
        if (_hover && ImGui.IsMouseReleased(ImGuiMouseButton.Left) && !_moved && _grab < 0)
        {
            if (placing) { if (_at is { } a) Click(a.p, a.n, a.item); return; }
            if (Sel.InFaces) { if (Hit(m, false, Step == Step.Collision ? Cols : Meshes) is { } f) { if (f.item != Sel.One) Sel.Set(f.item); if (!io.KeyShift && !io.KeyCtrl) Sel.Faces.Clear(); if (!Sel.Faces.Add(f.face)) Sel.Faces.Remove(f.face); Sel.Rev++; } else if (!io.KeyShift) { Sel.Faces.Clear(); Sel.Rev++; } return; }
            int id = PickItem(m); if (id == 0) { if (!io.KeyShift) Sel.Clear(); } else if (io.KeyShift || io.KeyCtrl) Sel.Toggle(id); else Sel.Set(id);
        }
        if (_hover && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left) && !placing && Sel.Ids.Count > 0) { if (Sel.InFaces) GrowFaces(); else FrameSel(); }
    }
    V3 SnapTo(V3 p) { double S(double v) => Math.Round(v / Snap) * Snap; return new(S(p.X), p.Y, S(p.Z)); }

    /// <summary>From the chosen faces to every face that hangs together with them.</summary>
    public void GrowFaces()
    {
        if (Doc!.Find(Sel.One) is MeshObj m) { var pc = m.Mesh.Pieces(out _); var want = Sel.Faces.Where(f => f < pc.Length).Select(f => pc[f]).ToHashSet(); for (int t = 0; t < pc.Length; t++) if (want.Contains(pc[t])) Sel.Faces.Add(t); }
        else if (Doc.Find(Sel.One) is ColObj c) { var at = new Dictionary<V3, List<int>>(); for (int i = 0; i < c.Faces.Count; i++) foreach (var p in c.Faces[i].V) { var k = p.Round; if (!at.TryGetValue(k, out var l)) at[k] = l = []; l.Add(i); } var q = new Queue<int>(Sel.Faces); while (q.TryDequeue(out int f)) if (f < c.Faces.Count) foreach (var p in c.Faces[f].V) foreach (var g in at[p.Round]) if (Sel.Faces.Add(g)) q.Enqueue(g); } Sel.Rev++;
    }
    public void SameFaces(bool picture)
    {
        if (Doc!.Find(Sel.One) is MeshObj m) { var want = Sel.Faces.Where(f => f < m.Mesh.Count).Select(f => m.Mesh.Tex[f]).ToHashSet(); for (int t = 0; t < m.Mesh.Count; t++) if (want.Contains(m.Mesh.Tex[t])) Sel.Faces.Add(t); } else if (Doc.Find(Sel.One) is ColObj c) { var want = Sel.Faces.Where(f => f < c.Faces.Count).Select(f => c.Faces[f].Mat & 0xFFFFFF).ToHashSet(); for (int i = 0; i < c.Faces.Count; i++) if (want.Contains(c.Faces[i].Mat & 0xFFFFFF)) Sel.Faces.Add(i); } Sel.Rev++;
    }

    // ---------------------------------------------------------------- placing
    void Click(V3 p, V3 n, int item)
    {
        var d = Doc!; switch (_tool)
        {
            case Tool.Shape: PutShape(p, n); break;
            case Tool.Zone: { var (key, id, half) = ZoneKind.Known[ZoneType]; int z = 0; Edit(L("Zone"), () => z = d.Add(new ZoneObj { Name = L(ZoneTitle(key)), Z = new ColZone { Id = id, Half = half, Center = p + new V3(0, half.Y, 0) } }).Id); Sel.Set(z); if (!ImGui.GetIO().KeyShift) UseTool(Tool.Move); break; }
            case Tool.Lamp: { int l = 0; Edit(L("Lamp"), () => { var at = p + n * 200; var x = new Light { Kind = LampKind, At = at, HalfReach = 3000, Cube = 6000 }; if (LampKind == LightKind.Spot) { x.At = p + new V3(0, n.Y > .5 ? 3000 : 0, 0) + n * 200; x.Dir = new(0, -1, 0); x.HalfReach = 3500; x.CosFull = .9; x.CosOuter = .7; } if (LampKind == LightKind.Tube) { x.Dir = Math.Abs(n.Y) > .5 ? new(1, 0, 0) : new V3(n.Z, 0, -n.X).Unit; x.Length = 1500; } if (LampKind == LightKind.Shade) { x.Low = p - new V3(4000, 200, 4000); x.High = p + new V3(4000, 3500, 4000); x.At = (x.Low + x.High) / 2; x.Dir = d.Sun.SunDir; x.Rgb = [30, 30, 34]; x.Ambient = [44, 46, 54]; } l = d.Add(new LightObj { L = x, Name = L(LampTitle(LampKind)) }).Id; }); Sel.Set(l); if (!ImGui.GetIO().KeyShift) UseTool(Tool.Move); break; }
            case Tool.Rail: case Tool.Ledge:
                _clicks.Add(p); if (_clicks.Count < 2) break; { var a = _clicks[0]; var b = _clicks[1]; _clicks.Clear(); if ((b - a).Length < 500) { Say(L("The line is too short: 1 m or more."), Grade.Warning); break; } int c = 0; Edit(L("Railing or ledge"), () => c = AddCatch(a, b, _tool == Tool.Rail ? CatchKind.Railing : CatchKind.Ledge, Cam.Eye).Id); Sel.Set(c); break; }
            case Tool.Ladder: { if (Math.Abs(n.Y) > .5) { Say(L("Click the wall that the ladder stands against."), Grade.Warning); break; } int l = 0; Edit(L("Ladder"), () => { var x = new LadderObj { Name = L("Ladder {0}", d.All<LadderObj>().Count() + 1), Turn16 = (int)Math.Round(Item.Wrap(Math.Atan2(-n.X, -n.Z) * 180 / Math.PI) / 90) * 16384 & 0xFFFF, OnMap = d.All<LadderObj>().Count(q => q.OnMap) < StageScript.MaxMarks }; var (foot, h) = LadderFit(p, n); x.Base = foot; x.Height = h; NewLadderIds(x); l = d.Add(x).Id; }); Sel.Set(l); break; }
            case Tool.Corner: { if (Math.Abs(n.Y) > .5) { Say(L("Click a wall near its end."), Grade.Warning); break; } AddCorner(p, n); break; }
            case Tool.Soldier: PutSoldier(p); break; case Tool.Stop: PutStop(p); break; case Tool.Gear: PutGear(p, n); break;
            case Tool.Place: { if (Chosen.FirstOrDefault() is not PlaceObj q) { Say(L("Choose a spawn or goal in the list first."), Grade.Warning); break; } Edit(L("Move {0}", q.Name), () => { var x = d.Own<PlaceObj>(q.Id)!; x.P.Pos = new(Math.Round(p.X), Math.Round(p.Y), Math.Round(p.Z)); }); var all = d.All<PlaceObj>().Where(x => !x.Hidden).ToList(); int k = all.FindIndex(x => x.Id == q.Id); if (_placeNext && k >= 0 && k + 1 < all.Count && all[k + 1].Name.Split(' ')[0] == q.Name.Split(' ')[0]) Sel.Set(all[k + 1].Id); break; }
            case Tool.Prop: PutProp(p); break;
            case Tool.ColQuad: { _clicks.Add(p); if (_clicks.Count < 4) break; var v = _clicks.ToArray(); _clicks.Clear(); var nn = V3.Newell(v); if (nn.Dot(V3.From(Cam.Eye) - v[0]) < 0) Array.Reverse(v); Edit(L("Collision face"), () => { var c = d.All<ColObj>().FirstOrDefault(x => x.From == 0 && !x.Locked); c = c == null ? d.Add(new ColObj { Name = L("Own collision") }) : d.Own<ColObj>(c.Id)!; c.Faces = [.. c.Faces, new ColFace { V = v, Mat = Surface.For(_colMat, V3.Newell(v).Unit) & 0x0FFFFFFF | (uint)_colSound << 28 }]; c.Touch(); }); break; }
        }
    }
    bool _placeNext = true; uint _colMat = Surface.Auto; int _colSound;

    public MeshObj PutShape(V3 p, V3 n)
    {
        p = p.Round; var d = Doc!; MeshObj m = null!; Edit(L("Building block"), () => { uint tex = _pic != 0 && d.Textures.ContainsKey(_pic) ? _pic : Plain.Use(d); var s = Shape with { Tex = tex }; m = d.Add(new MeshObj { Name = ShapeTitle(Shape.Kind), Mesh = s.Make(), Pos = (Math.Abs(n.Y) < .5 && Shape.Kind == ShapeKind.Box ? p + n * (Shape.D / 2) : p).F, Collide = ColMode.Faces, Sound = _colSound }); if (Math.Abs(n.Y) < .5) m.Rot = Quaternion.CreateFromAxisAngle(Vector3.UnitY, (float)Math.Atan2(n.X, n.Z)); ColMake.Update(d, m); if (Shape.Kind == ShapeKind.Railing && Shape.H is > 700 and < 1500) Say(L("Tip: 'Find railings and ledges' in the Movement step makes it climbable."), Grade.Info); }); Sel.Set(m.Id); if (!ImGui.GetIO().KeyShift) UseTool(Tool.Move); return m;
    }

    public CatchObj AddCatch(V3 a, V3 b, CatchKind k, Vector3 eye)
    {
        var d = Doc!; double y = Math.Min(a.Y, b.Y); if (k == CatchKind.Railing) { var hold = Solid.Of(d.All<ColObj>().Where(c => c.From >= 0).SelectMany(c => c.Faces), Surface.Holds); var col = new List<(float y, int tri)>(); var m = (a + b) / 2; double best = double.NaN; foreach (var s in new[] { -1, 1 }) { var q = m + new V3(b.Z - a.Z, 0, a.X - b.X).Unit * (500 * s); hold.Column((float)q.X, (float)q.Z, col); foreach (var (h, t) in col) if (hold.N[t].Y > .5 && h < y + 200 && h > y - 1700) { if (double.IsNaN(best) || h > best) best = h; break; } } if (!double.IsNaN(best)) y = best; }
        var c = new CatchObj { Kind = k, Steps = k == CatchKind.Railing ? 3 : 2, A = new(a.X, y, a.Z), B = new(b.X, y, b.Z), Zone = d.FreeId(0x86C700), Line = d.FreeId(0x28E100) }; c.Name = $"{L(k == CatchKind.Railing ? "Railing" : "Ledge")} {d.All<CatchObj>().Count() + 1}";
        // the way out goes where it is deeper
        var solid = Solid.Of(d.All<ColObj>().Where(x => x.From >= 0).SelectMany(x => x.Faces), Surface.Holds); double Deep(V3 q) { var l = new List<(float y, int tri)>(); solid.Column((float)q.X, (float)q.Z, l); foreach (var (h, t) in l) if (h < y + 300 && solid.N[t].Y > .3) return y - h; return 1e6; } var mid = c.Position; if (Deep(mid + c.Out * 700) < Deep(mid - c.Out * 700)) (c.A, c.B) = (c.B, c.A); return d.Add(c);
    }

    (V3, int) LadderFit(V3 p, V3 n)
    {
        var solid = Solid.Of(Doc!.All<ColObj>().Where(c => c.From >= 0).SelectMany(c => c.Faces), Surface.Holds); if (solid.Count == 0) solid = Solid.Of(Doc.LevelSoup()); var l = new List<(float y, int tri)>(); double foot = p.Y, top = p.Y + 3000; var f = p + n * 500; solid.Column((float)f.X, (float)f.Z, l); foreach (var (y, t) in l) if (y < p.Y + 100 && solid.N[t].Y > .5) { foot = y; break; } var u = p - n * 500; solid.Column((float)u.X, (float)u.Z, l); double best = double.NaN; foreach (var (y, t) in l) if (y > p.Y - 100 && y - foot >= 2700 && solid.N[t].Y > .5) best = y; if (!double.IsNaN(best)) top = best; int h = Math.Max(3000, (int)Math.Round((top - foot) / 500) * 500); return (new V3(Math.Round(p.X), Math.Round(foot), Math.Round(p.Z)), h);
    }

    void AddCorner(V3 p, V3 n)
    {
        var d = Doc!; n = new V3(n.X, 0, n.Z).Unit; var faces = d.All<ColObj>().Where(c => c.From >= 0).SelectMany(c => c.Faces).Where(f => Surface.Holds(f.Mat)).ToList(); var t = new V3(n.Z, 0, -n.X); double dist = p.Dot(n); var solid = Solid.Of(faces); var l = new List<(float y, int tri)>(); var q = p + n * 400; double floor = p.Y - 1000; solid.Column((float)q.X, (float)q.Z, l); foreach (var (y, tr) in l) if (y < p.Y + 50 && solid.N[tr].Y > .5) { floor = y; break; }
        // the run of wall faces in this plane at chest height
        double c0 = p.Dot(t), lo = c0, hi = c0; var seg = faces.Where(f => Math.Abs(V3.Newell(f.V).Unit.Dot(n)) > .98 && Math.Abs(f.V[0].Dot(n) - dist) < 60 && f.V.Min(v => v.Y) < floor + 900 && f.V.Max(v => v.Y) > floor + 1000).Select(f => (a: f.V.Min(v => v.Dot(t)), b: f.V.Max(v => v.Dot(t)))).OrderBy(s => s.a).ToList(); for (bool more = true; more;) { more = false; foreach (var (a, b) in seg) { if (a <= hi + 30 && b > hi && a <= c0 + 1e9 && b >= lo - 30) { hi = b; more = true; } if (b >= lo - 30 && a < lo && a <= hi + 30) { lo = a; more = true; } } }
        if (hi - lo < 450) { Say(L("This wall is too short for a corner."), Grade.Warning); return; } bool right = hi - c0 < c0 - lo; var ids = new List<int>(); Edit(L("Wall corner"), () => { foreach (var c in WallCorner.Wall(() => d.FreeId(0x13000), n * dist + t * lo, n * dist + t * hi, floor, n, hi - lo <= 2000 || !right, hi - lo <= 2000 || right)) { c.Id = d.FreeId(0x13000); ids.Add(d.Add(new CornerObj { C = c, Name = L("Corner") + " " + (d.All<CornerObj>().Count() + 1) }).Id); } }); Sel.Set(ids);
    }

    // ---------------------------------------------------------------- moving with handles
    bool CanGrab => _tool is Tool.Move or Tool.Turn or Tool.Scale && (Sel.InFaces ? Sel.Faces.Count > 0 && _tool == Tool.Move : Sel.Ids.Count > 0);
    V3 Pivot() { var b = Box.Empty; if (Sel.InFaces) { if (Doc!.Find(Sel.One) is { } it) foreach (var p in FacePoints(it)) b.Add(p); } else { var l = Chosen.Where(i => !i.Locked).ToList(); if (l.Count == 1) return l[0] is ColObj ? l[0].Bounds().Center : l[0].Position; foreach (var i in l) b.Add(i.Position); } return b.IsEmpty ? V3.Zero : b.Center; }
    static readonly V3[] Axes = [new(1, 0, 0), new(0, 1, 0), new(0, 0, 1)]; static readonly Vector4[] AxC = [new(.93f, .36f, .28f, 1), new(.50f, .82f, .40f, 1), new(.38f, .64f, .98f, 1)];
    float HandleLen(V3 p) => Cam.Pixel(p.F) * 95 * Theme.S;
    static double AlongAxis(Vector3 o, Vector3 d, V3 p, V3 a) { var w = p - V3.From(o); var u = V3.From(d); double b = a.Dot(u), den = 1 - b * b; if (Math.Abs(den) < 1e-5) return 0; return (b * w.Dot(u) - w.Dot(a)) / den; }

    void Gizmo(ImDrawListPtr dl, ImGuiIOPtr io, Vector2 m)
    {
        _grabHover = -1; if (!CanGrab) return; m += _vp; Vector2? At(Vector3 w) => Cam.Screen(w) is { } s ? s + _vp : null; var p = _grab >= 0 && _tool != Tool.Move ? _pivot : Pivot(); if (_grab < 0) _pivot = p; if (At(p.F) is not { } c) return; float len = HandleLen(p); var all = Chosen.ToList(); bool meshes = !Sel.InFaces && all.All(i => i is MeshObj); float bestD = 10 * Theme.S;
        if (_tool is Tool.Move or Tool.Scale)
        {
            for (int k = 0; k < 3; k++) { if (At((p + Axes[k] * len).F) is not { } e || Vector2.Distance(c, e) < 6) continue; if (_hover && SegDist(m, Vector2.Lerp(c, e, .25f), e) is var q && q < bestD) { bestD = q; _grabHover = k; } }
            if (_tool == Tool.Move && _hover) for (int k = 0; k < 3; k++) { var a = (p + (Axes[(k + 1) % 3] + Axes[(k + 2) % 3]) * (len * .32)).F; if (At(a) is { } s && Vector2.Distance(s, m) < 9 * Theme.S) _grabHover = 3 + k; }
            for (int k = 0; k < 3; k++) { if (At((p + Axes[k] * len).F) is not { } e) continue; bool on = (_grab >= 0 ? _grab : _grabHover) == k; uint col = Theme.U(on ? new Vector4(1, .9f, .5f, 1) : AxC[k]); dl.AddLine(c, e, 0x90000000, 5.5f * Theme.S); dl.AddLine(c, e, col, 3 * Theme.S); if (_tool == Tool.Scale) dl.AddRectFilled(e - new Vector2(5.5f) * Theme.S, e + new Vector2(5.5f) * Theme.S, col, 1.5f); else { var d = e - c; if (d.LengthSquared() > 1) { d = Vector2.Normalize(d); var s = new Vector2(-d.Y, d.X); dl.AddTriangleFilled(e + d * 11 * Theme.S, e + s * 6 * Theme.S, e - s * 6 * Theme.S, col); } } }
            if (_tool == Tool.Move) for (int k = 0; k < 3; k++) { var a = Axes[(k + 1) % 3] * (len * .22); var b = Axes[(k + 2) % 3] * (len * .22); if (At((p + a).F) is { } q0 && At((p + a + b).F) is { } q1 && At((p + a * 1.9 + b).F) is { } q2 && At((p + a * 1.9 + b * 1.9).F) is { } q3 && At((p + a + b * 1.9).F) is { } q4) dl.AddQuadFilled(q1, q2, q3, q4, Theme.U(AxC[k], (_grab >= 0 ? _grab : _grabHover) == 3 + k ? .95f : .5f)); }
        }
        else for (int k = 0; k < 3; k++)
        {
            if (k != 1 && !meshes) continue; Vector2? last = null; var u = Axes[(k + 1) % 3]; var v = Axes[(k + 2) % 3]; bool on = (_grab >= 0 ? _grab : _grabHover) == k; float near = 1e9f; for (int pass = 0; pass < 2; pass++) { last = null; for (int i = 0; i <= 48; i++) { double a = i * Math.PI / 24; var s = At((p + (u * Math.Cos(a) + v * Math.Sin(a)) * len).F); if (s is { } x && last is { } y) { if (pass == 0) near = MathF.Min(near, SegDist(m, y, x)); else dl.AddLine(y, x, Theme.U(on ? new Vector4(1, .9f, .5f, 1) : AxC[k]), (on ? 4 : 2.6f) * Theme.S); } last = s; } if (pass == 0 && _hover && _grab < 0 && near < bestD) { bestD = near; _grabHover = k; on = true; } }
        }
        if (_grabHover >= 0 && _hover) ImGui.SetMouseCursor(ImGuiMouseCursor.Hand); if (_grab >= 0) { var t = _tool switch { Tool.Move => $"{(_pivotNow - _grabFrom).X / 1000:0.00}  {(_pivotNow - _grabFrom).Y / 1000:0.00}  {(_pivotNow - _grabFrom).Z / 1000:0.00} m", Tool.Turn => $"{_grabTurn:0} °", _ => $"x {_grabScale:0.00}" }; var ts = ImGui.CalcTextSize(t); var q = m + new Vector2(18, 14); dl.AddRectFilled(q - new Vector2(7, 4), q + ts + new Vector2(7, 4), 0xE0201C1E, 5); dl.AddText(q, 0xFFFFFFFF, t); }
    }
    V3 _pivotNow; double _grabScale = 1; V3 _planeAt;

    double Angle(Vector2 m) { var (o, d) = Cam.Ray(m); var a = Axes[_grab]; double k = a.Dot(V3.From(d)); if (Math.Abs(k) < 1e-4) return 0; double t = (_pivot - V3.From(o)).Dot(a) / k; var q = V3.From(o) + V3.From(d) * t - _pivot; return Math.Atan2(q.Dot(Axes[(_grab + 2) % 3]), q.Dot(Axes[(_grab + 1) % 3])) * 180 / Math.PI; }
    V3 OnPlane(Vector2 m, V3 n) { var (o, d) = Cam.Ray(m); double k = n.Dot(V3.From(d)); if (Math.Abs(k) < 1e-3) return _planeAt; return V3.From(o) + V3.From(d) * ((_pivot - V3.From(o)).Dot(n) / k); }

    void StartGrab(Vector2 m)
    {
        _grab = _grabHover; _pivot = Pivot(); _grabFrom = _pivotNow = _pivot; _grabTurn = 0; _grabScale = 1; var (o, d) = Cam.Ray(m); _grabT = _tool == Tool.Turn ? Angle(m) : _grab < 3 ? AlongAxis(o, d, _pivot, Axes[_grab]) : 0; if (_grab >= 3) _planeAt = OnPlane(m, Axes[_grab - 3]); _dragNo++; _before = Chosen.Where(i => !i.Locked).ToDictionary(i => i.Id, i => i.Copy());
    }

    void DragGrab(Vector2 m)
    {
        if (!_moved) return; var (o, d) = Cam.Ray(m); var key = "drag" + _dragNo; double sn = Snapping && Snap > 0 ? Snap : 1; double R(double v) => Math.Round(v / sn) * sn;
        if (_tool == Tool.Move)
        {
            V3 by; if (_grab < 3) by = Axes[_grab] * R(AlongAxis(o, d, _pivot, Axes[_grab]) - _grabT); else { var q = OnPlane(m, Axes[_grab - 3]) - _planeAt; by = new(R(q.X), R(q.Y), R(q.Z)); by = by.With(_grab - 3, 0); } if (!double.IsFinite(by.Length) || by.Length > 1e6) return; _pivotNow = _grabFrom + by; Edit(L("Move"), () => { if (Sel.InFaces) { MoveFaces(by); return; } foreach (var (id, b) in _before) Replace(id, x => x.Move(by)); }, key);
        }
        else if (_tool == Tool.Turn) { double a = Angle(m) - _grabT; a = Snapping || ImGui.GetIO().KeyCtrl ? Math.Round(a / 15) * 15 : Math.Round(a); _grabTurn = a; Edit(L("Turn"), () => { foreach (var (id, _) in _before) Replace(id, x => { if (_grab == 1) x.Turn(_pivot, a); else if (x is MeshObj q) { var r = Quaternion.CreateFromAxisAngle(Axes[_grab].F, (float)(a * Math.PI / 180)); q.Pos = Vector3.Transform(q.Pos - _pivot.F, r) + _pivot.F; q.Rot = Quaternion.Normalize(r * q.Rot); q.Touch(); } }); }, key); }
        else if (_tool == Tool.Scale) { double t = AlongAxis(o, d, _pivot, Axes[_grab]), f = Math.Clamp(1 + (t - _grabT) / Math.Max(1, HandleLen(_pivot)), .02, 100); if (Snapping) f = Math.Max(.1, Math.Round(f * 10) / 10); _grabScale = f; Edit(L("Scale"), () => { foreach (var (id, _) in _before) Replace(id, x => ScaleItem(x, _grab, f, !ImGui.GetIO().KeyShift)); }, key); }
    }
    static void ScaleItem(Item x, int axis, double f, bool one)
    {
        V3 k = one ? V3.One.With(axis, f) : V3.One * f; switch (x) { case MeshObj m: { var local = Vector3.Abs(Vector3.Transform(Axes[axis].F, Quaternion.Inverse(m.Rot))); m.Scale *= one ? Vector3.One + local * (float)(f - 1) : new Vector3((float)f); m.Touch(); break; } case ZoneObj z: z.Z.Half = z.Z.Half.Mul(k); z.Changed(); break; case LightObj l when l.L.Kind == LightKind.Shade: { var h = (l.L.High - l.L.Low) / 2; h = h.Mul(k); l.L.High = l.L.At + h; l.L.Low = l.L.At - h; break; } case LightObj l: l.L.HalfReach *= f; l.L.Cube *= f; break; case CatchObj c: { var mid = c.Position; c.A = mid + (c.A - mid) * f; c.B = mid + (c.B - mid) * f; c.Fresh(); break; } case LadderObj d: d.Height = Math.Max(3000, (int)Math.Round(d.Height * f / 500) * 500); d.Fresh(); break; }
    }
    /// <summary>Starts from the item as it was when the drag began.</summary>
    void Replace(int id, Action<Item> change) { if (Doc!.Own<Item>(id) is not { } now) return; int k = Doc.Items.IndexOf(now); var c = _before[id].Copy(); c.Stamp = now.Stamp; c.Id = id; change(c); if (c is MeshObj m) m.Original = false; Doc.Items[k] = c; }

    void MoveFaces(V3 by)
    {
        var it = Doc!.Find(Sel.One); if (it is MeshObj a)
        {
            var src = (MeshObj)_before[a.Id]; var m = Doc.Own<MeshObj>(a.Id)!; Matrix4x4.Invert(src.Matrix, out var inv); var d = Vector3.TransformNormal(by.F, inv); var s = src.Mesh.Clone(); var pts = new HashSet<Vector3>(); foreach (var f in Sel.Faces) if (f < s.Count) for (int k = 0; k < 3; k++) pts.Add(src.Mesh.P[3 * f + k]); bool weld = !ImGui.GetIO().KeyAlt; for (int i = 0; i < 3 * s.Count; i++) if (weld ? pts.Contains(src.Mesh.P[i]) : Sel.Faces.Contains(i / 3)) s.P[i] = src.Mesh.P[i] + d; m.Mesh = s; m.Original = false; m.Touch();
        }
        else if (it is ColObj c) { var src = (ColObj)_before[c.Id]; var m = Doc.Own<ColObj>(c.Id)!; var pts = Sel.Faces.Where(f => f < src.Faces.Count).SelectMany(f => src.Faces[f].V).Select(p => p.Round).ToHashSet(); m.Faces = src.Faces.ConvertAll(f => f.V.Any(p => pts.Contains(p.Round)) ? new ColFace { V = Array.ConvertAll(f.V, p => pts.Contains(p.Round) ? p + by : p), Mat = f.Mat, Hash = f.Hash } : f); m.Touch(); }
    }

    void EndGrab() { _grab = -1; Doc!.Seal(); if (!_moved) return; foreach (var id in _before.Keys) if (Doc.Find<MeshObj>(id) is { Collide: not ColMode.None } m) Edit("", () => ColMake.Update(Doc, m), "drag" + _dragNo); _before = []; }

    // ---------------------------------------------------------------- marks of the tools
    void OverMarks(Vector2 m)
    {
        var o = Scene.Over; o.Clear(); Scene.Top.Clear(); if (Doc == null || Walking) return; uint hot = Lines.Rgba(1, .55f, .2f), fill = Lines.Rgba(1, .55f, .2f, .32f);
        if (Sel.InFaces && Doc.Find(Sel.One) is { } it)
        {
            if (it is MeshObj q) { var mt = q.Matrix; int n = 0; foreach (var f in Sel.Faces) { if (f >= q.Mesh.Count || ++n > 20000) continue; var a = Vector3.Transform(q.Mesh.P[3 * f], mt); var b = Vector3.Transform(q.Mesh.P[3 * f + 1], mt); var c = Vector3.Transform(q.Mesh.P[3 * f + 2], mt); o.Tri(a, b, c, fill); if (n < 3000) o.Loop([a, b, c], hot, 1.5f); } }
            else if (it is ColObj c) { int n = 0; foreach (var f in Sel.Faces) { if (f >= c.Faces.Count || ++n > 20000) continue; var v = c.Faces[f].V.Select(p => p.F).ToArray(); for (int k = 1; k + 1 < v.Length; k++) o.Tri(v[0], v[k], v[k + 1], fill); if (n < 3000) o.Loop(v, hot, 2); } }
        }
        else foreach (var i in Chosen) if (i is MeshObj or ColObj && !i.Hidden) { var b = i.Bounds(); o.Box(b.Center.F, (b.Size / 2).F, 0, Lines.Rgba(1, .55f, .2f, .85f), 0, 1.6f); }
        if (Solo) SoloMarks(o); MistMarks(o); if (_finds != null) foreach (var c in _finds) { uint k = Lines.Rgba(c.Kind == CatchKind.Railing ? Scene3D.Hang : Scene3D.Edge); o.Line(c.A.F, c.B.F, k, 5); if (c.Kind == CatchKind.Railing) o.Line(c.A.F + Vector3.UnitY * 1000, c.B.F + Vector3.UnitY * 1000, k, 3); o.Line(c.Position.F, c.Position.F + c.Out.F * 700, k, 3); }
        if (_at is { } h)
        {
            var p = h.p.F; var nn = h.n.F; var u = Vector3.Normalize(Vector3.Cross(nn, MathF.Abs(nn.Y) > .9f ? Vector3.UnitX : Vector3.UnitY)); float r = Cam.Pixel(p) * 12; o.Circle(p + nn * 10, u, Vector3.Cross(nn, u), r, hot, 2.5f, 24); o.Line(p, p + nn * r * 2, hot, 2.5f);
            if (_tool == Tool.Shape) { var s = Shape; double hh = Math.Max(s.H, 20); o.Box(p + Vector3.UnitY * (float)(hh / 2), new Vector3((float)s.W / 2, (float)hh / 2, (float)Math.Max(s.D, 40) / 2), 0, hot, Lines.Rgba(1, .55f, .2f, .10f), 2); } else if (_tool == Tool.Zone) { var hz = ZoneKind.Known[ZoneType].half; o.Box((h.p + new V3(0, hz.Y, 0)).F, hz.F, 0, hot, Lines.Rgba(1, .55f, .2f, .10f), 2); } else if (_tool == Tool.Ladder && Math.Abs(h.n.Y) < .5) { var (b, ht) = LadderFit(h.p, h.n); var s = new Vector3(nn.Z, 0, -nn.X) * 250; for (int y = 0; y <= ht; y += 500) o.Line(b.F - s + nn * 30 + Vector3.UnitY * y, b.F + s + nn * 30 + Vector3.UnitY * y, hot, 2.5f); o.Line(b.F - s + nn * 30, b.F - s + nn * 30 + Vector3.UnitY * ht, hot, 2.5f); o.Line(b.F + s + nn * 30, b.F + s + nn * 30 + Vector3.UnitY * ht, hot, 2.5f); }
            for (int i = 0; i + 1 < _clicks.Count; i++) o.Line(_clicks[i].F, _clicks[i + 1].F, hot, 3); if (_clicks.Count > 0) { o.Line(_clicks[^1].F, p, hot, 3); if (_tool == Tool.ColQuad && _clicks.Count == 3) o.Line(p, _clicks[0].F, hot, 2); }
        }
        if (_report != null && Step == Step.Finish) foreach (var f in _report.Findings) if (f.Where is { } w) { var p = w.F; uint c = f.Grade == Grade.Error ? Lines.Rgba(.95f, .3f, .28f) : Lines.Rgba(.95f, .65f, .3f); o.Line(p, p + Vector3.UnitY * 3000, c, 3); o.Circle(p + Vector3.UnitY * 3300, Vector3.UnitX, Vector3.UnitY, 300, c, 3, 16); }
    }

    void Labels(ImDrawListPtr dl)
    {
        if (!View.Labels) return; int n = 0; ImGui.PushFont(Theme.Small); var used = new List<Vector2>(); foreach (var i in Doc!.Items)
        {
            if (i.Hidden) continue; bool on = Sel.Has(i.Id); bool show = i switch { PlaceObj q0 => View.Places && (!Solo || q0.P.Name == Doc.Mission?.Start), GuardObj or ThingObj { Kind: ThingKind.Truck or ThingKind.Start or >= ThingKind.Goal } => View.Places || Doc.Mission == null, ZoneObj => View.Zones, LadderObj => View.Moves, _ => false } || on && i is not (MeshObj or ColObj or LightObj); if (!show) continue; var p = (_shown.TryGetValue(i.Id, out var sh) ? sh.at : i.Position) + new V3(0, i is PlaceObj or GuardObj or ThingObj { Kind: ThingKind.Start or ThingKind.Boss } ? 2000 : i is ZoneObj z ? z.Z.Half.Y : 0, 0); if (Cam.Screen(p.F) is not { } s || s.X < 0 || s.Y < 0 || s.X > _vs.X || s.Y > _vs.Y) continue; if (!on && (Vector3.Distance(Cam.Eye, p.F) > 60000 || used.Exists(q => Math.Abs(q.X - s.X) < 60 && Math.Abs(q.Y - s.Y) < 15)) || ++n > 160) continue; used.Add(s);
            var t = Loc.Show(i is PlaceObj q2 ? PlaceTitle(q2) : i.Name); var ts = ImGui.CalcTextSize(t); var at = _vp + s - new Vector2(ts.X / 2, ts.Y); dl.AddRectFilled(at - new Vector2(5, 2), at + ts + new Vector2(5, 2), on ? Theme.U(Theme.Accent, .92f) : 0xB0101410); dl.AddText(at, on ? 0xFFFFFFFF : 0xFFDCE6EC, t);
        }
        StopLabels(dl); ImGui.PopFont();
    }
}
