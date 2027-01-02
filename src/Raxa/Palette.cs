// SPDX-License-Identifier: GPL-2.0-or-later
using System.Numerics;
using ImGuiNET;
using Raxa.Core;
using Raxa.Core.Scene;
using Raxa.Render;
using Raxa.Ui;

namespace Raxa;

/// <summary>The row below the view for missions: everybody and everything that can be put on the map, as pictures.</summary>
sealed partial class App
{
    int _unit, _arm = 5; readonly Dictionary<string, Target> _faces = [];

    void CastCells()
    {
        var d = Doc!; var m = d.Mission!; int game = GameOf(d.Base); float k = Theme.S, w = 86 * k, h = MathF.Max(70 * k, ImGui.GetContentRegionAvail().Y - 4 * k), left = 190 * k; var cast = TheCast(); var from = ImGui.GetCursorPos();
        var allowed = Arsenal.Allowed(game, _unit); if (!allowed.Contains(_arm)) _arm = allowed[0];
        ImGui.BeginChild("##armed", new(left, h)); W.Label(Troops.Name(game, _unit), null, Theme.Bold); var l = allowed.ToList(); int a = l.IndexOf(_arm); if (W.Combo(L("Weapon"), ref a, l.ConvertAll(Arms.Title), L("The weapons that the game gives to this soldier")) && a >= 0) _arm = l[a];
        W.Label(L("{0} of {1}", d.All<GuardObj>().Count(), MaxSoldiers), d.All<GuardObj>().Count() > MaxSoldiers ? Theme.Bad : Theme.Muted, Theme.Small); if (cast is { HasDisc: false }) { if (W.Btn(L("Add a disc"), true, -1, L("Weapons, the player and the claymore come from your game disc: add it to see them."))) PickDisc(); } ImGui.EndChild();
        ImGui.SetCursorPos(from + new Vector2(left + 10 * k, 0)); ImGui.BeginChild("##cells", new(0, h + 2 * k), ImGuiChildFlags.None, ImGuiWindowFlags.HorizontalScrollbar); if (ImGui.IsWindowHovered() && ImGui.GetIO().MouseWheel != 0) ImGui.SetScrollX(ImGui.GetScrollX() - ImGui.GetIO().MouseWheel * w); bool first = true;
        bool Cell(string id, string title, string tip, Figure? f, bool on, bool there, float turn, bool drag, uint back = 0x2B3226)
        {
            if (!first) ImGui.SameLine(0, 5 * k); first = false; var p = ImGui.GetCursorScreenPos(); bool hit = ImGui.InvisibleButton("##" + id, new(w, h - 8 * k)); W.Seen["cell:" + id] = (p, p + new Vector2(w, h)); if (!ImGui.IsItemVisible()) return false; bool hot = ImGui.IsItemHovered() && there; W.Tip(there ? tip : L("The base stage does not have this. Choose another base stage to use it."), title);
            var dl = ImGui.GetWindowDrawList(); var q = p + new Vector2(w, h - 8 * k); float name = 15 * k; dl.AddRectFilled(p, q, Theme.X(back)); if (f != null) { int t = Face(id, f, turn, w * 2, (h - 8 * k - name) * 2); dl.AddImage(t, p, new(q.X, q.Y - name), new(0, 1), new(1, 0), Theme.X(0xFFFFFF, there ? 1 : .35f)); } else W.Fit(dl, Theme.Bold, p, w, h - 8 * k - name, Theme.X(0xC8CEBB, there ? 1 : .4f), W.V(title), .5f);
            dl.AddRectFilled(new(p.X, q.Y - name), q, on ? Theme.U(Theme.Accent) : Theme.X(0x10140C, .85f)); W.Fit(dl, Theme.Small, new(p.X + 3 * k, q.Y - name), w - 6 * k, name, Theme.X(0xFFFFFF, there ? 1 : .5f), W.V(title), .5f); if (on || hot) dl.AddRect(p, q, on ? Theme.U(Theme.Accent) : Theme.X(0xFFFFFF, .8f), 0, ImDrawFlags.None, 2 * k);
            if (drag && there && ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left, 6)) { _drag = ("cast", 0, title); return true; } return hit && there;
        }
        void Mark(string id, string title, Item? i, string tip) { if (i != null && Cell(id, title, tip, FigureOf(i), Sel.Has(i.Id), true, 25, false, 0x3A3A24)) { Sel.Set(i.Id); FrameSel(); UseTool(Tool.Move); } }
        Mark("start", L("Player start"), d.All<ThingObj>().FirstOrDefault(t => t.Kind == ThingKind.Start) ?? (Item?)d.All<PlaceObj>().FirstOrDefault(p => p.P.Name == m.Start && m.Start != 0), L("Shows it: move it with the arrows.")); Mark("truck", L("Delivery truck"), d.All<ThingObj>().FirstOrDefault(t => t.Kind == ThingKind.Truck && !t.Hidden), L("Shows it: move it with the arrows.")); Mark("goal", L("Goal"), d.All<ThingObj>().Where(t => t.Kind == ThingKind.Goal).MinBy(t => t.No), L("Shows it: move it with the arrows."));
        if (m.Kind == Mission.Rescue && m.Gears.Find(g => g.Kind == ThingKind.Prisoner) is { } cell) { var who = Inmate.Of(m.Captive); string title = who?.Title ?? L("Prisoner"); if (d.All<ThingObj>().FirstOrDefault(t => t.Kind == ThingKind.Prisoner) is { } held) Mark("prisoner", title, held, L("The prisoner. Click shows him: move him with the arrows, choose who he is on the right.")); else if (Cell("prisoner", title, L("The prisoner. Click where he waits."), cast?.Of(who), _tool == Tool.Gear && _gear == cell, true, 25, true, 0x2C2F36)) { _gear = cell; Go(Step.Spawns); UseTool(Tool.Gear); } }
        int b = 0; foreach (var t in d.All<ThingObj>().Where(t => t.Kind == ThingKind.Boss && !t.Hidden)) Mark("boss" + b++, t.Info, t, L("Shows it: move it with the arrows."));
        foreach (int u in m.Kits.Count > 0 ? Arsenal.Units(game) : [])
        {
            var arms = Arsenal.Allowed(game, u); bool on = _tool == Tool.Soldier && _unit == u; var f = cast?.Of(new GuardObj { Unit = u }); if (!Cell("u" + u, Troops.Name(game, u), L("Click him, then click where he stands: or drag him into the view."), f, on, m.Kits.Count > 0 && (f != null || d.Base?.Has(Troops.Model(game, u) + "_def.mdp") == true), 20, true)) continue;
            _unit = u; if (!arms.Contains(_arm)) _arm = arms[0]; Go(Step.Spawns); UseTool(Tool.Soldier);
        }
        foreach (var kind in new[] { ThingKind.Loot, ThingKind.Kerotan, ThingKind.Camera, ThingKind.GunCamera, ThingKind.Claymore, ThingKind.Mine, ThingKind.Dog, ThingKind.Barrel })
        {
            var g = m.Gears.Find(x => x.Kind == kind); int n = d.All<ThingObj>().Count(t => t.Kind == kind), most = Mission.Most(kind); if (!Cell("g" + kind, ThingTitle(kind), L("{0} of {1}", n, most), cast?.Of(new ThingObj { Kind = kind, Word = g?.Word ?? 0 }), _tool == Tool.Gear && _gear?.Kind == kind, g != null && n < most, kind is ThingKind.Camera or ThingKind.GunCamera ? 0 : 35, true, 0x2C2F36)) continue;
            _gear = g; Go(Step.Spawns); UseTool(Tool.Gear);
        }
        ImGui.EndChild();
    }

    /// <summary>Picture of somebody for the row: made once for each figure and size.</summary>
    int Face(string id, Figure f, float turn, float w, float h)
    {
        int x = Math.Max(16, (int)w), y = Math.Max(16, (int)h); if (_faces.TryGetValue(id, out var t) && t.Of == f && t.W == x && t.H == y) return t.Tex; t ??= _faces[id] = new Target(4); t.Of = f; t.Size(x, y); var a = f.Make(); bool wall = f.Motions == null || !f.Moves; if (!wall) a.Pose(f.Idle, 0); else a.Head(0, 0);
        var box = Core.Box.Empty; for (int i = 0; i < a.P.Length; i++) box.Add(V3.From(a.P[i])); var size = box.Size; var c = box.Center; float half = (float)size.Y * .55f, wide = (float)Math.Sqrt(size.X * size.X + size.Z * size.Z) * .5f * h / Math.Max(1, w);
        // people: from the knees up, so that the weapon is seen
        if (!wall && size.Y > 1400) { half = (float)size.Y * .36f; c = new V3(c.X, box.Hi.Y - half * .93, c.Z); wide = 0; } var cam = new Camera { Flat = true, Focus = c.F, Dist = Math.Max(half, wide) / MathF.Tan(55 * MathF.PI / 360), Yaw = turn, Pitch = wall ? 18 : 4, W = x, H = y };
        t.Begin(); Scene.Portrait(a, cam); t.End(); return t.Tex;
    }

    /// <summary>For a test: everybody of the palette, face and whole body, into a folder.</summary>
    public void Heads(string dir)
    {
        System.IO.Directory.CreateDirectory(dir); var cast = TheCast(); if (cast == null) return; int game = GameOf(Doc!.Base); var l = new List<(string, Figure?)> { ("player", cast.Player) }; foreach (int u in Arsenal.Units(game)) for (int k = 0; k < 3; k++) l.Add(($"u{u}_{k}", cast.Of(new GuardObj { Unit = u, Look = k })));
        foreach (var w in Inmate.All) l.Add(($"p{w.Id}", cast.Of(w))); using var t = new Target(8); t.Size(480, 480); foreach (var (n, f) in l) if (f != null) { var a = f.Make(); a.Pose(f.Idle, 0); float top = a.P.Max(p => p.Y); foreach (var (w, half, y) in new[] { ("f", 190f, top - 170), ("b", 950f, top - 900) }) { var head = a.P.Where(p => p.Y > top - 250).ToList(); var c = new Vector3(head.Average(p => p.X), y, head.Average(p => p.Z)); t.Begin(); Scene.Portrait(a, new Camera { Flat = true, Focus = c, Dist = half / MathF.Tan(55 * MathF.PI / 360), Yaw = 20, Pitch = 4, W = 480, H = 480 }); t.End(); System.IO.File.WriteAllBytes($"{dir}/{n}_{w}.png", Core.Exchange.PictureFile.Png(t.Read())); } }
    }
}
