// SPDX-License-Identifier: GPL-2.0-or-later
using System.Numerics;
using ImGuiNET;
using Raxa.Core;
using Raxa.Core.Exchange;
using Raxa.Core.Formats;
using Raxa.Core.Scene;
using Raxa.Render;
using Raxa.Ui;

namespace Raxa;

/// <summary>Main screen: bars, list, panels of the nine steps.</summary>
sealed partial class App
{
    string _search = ""; uint _pic; string _picSearch = ""; bool _usedOnly = true; int _listStart;

    // ---------------------------------------------------------------- names
    public static string StepTitle(Step s) => s switch { Step.Model => L("Model"), Step.Pictures => L("Pictures"), Step.Collision => L("Collision"), Step.Moves => L("Movement"), Step.Zones => L("Zones"), Step.Spawns => Solo ? L("Mission") : L("Spawns"), Step.Light => L("Light and sky"), Step.Effects => L("Effects and script"), _ => L("Finish") };
    static string StepHelp(Step s) => s switch
    {
        Step.Model => L("The visible map. Bring in a model from Blender or an older game, or build with blocks. Click a thing to choose it, then move it with the arrows."), Step.Pictures => L("The textures. Choose a picture on the right, choose faces in the view, then put it on them. 128 x 128 with 16 colours is what the PSP likes."),
        Step.Collision => L("The invisible walls and floors that hold the players and stop the bullets. One button makes them from the model; after that you can correct single faces."), Step.Moves => L("Railings to climb over, ledges to hang from, ladders, and wall corners to lean round. RAXA finds most of them itself."),
        Step.Zones => L("Boxes with a rule: crawl spaces seen through the eyes of the soldier, indoor areas, places where a player dies."), Step.Spawns => Solo ? L("Where the player starts, the soldiers with their routes and weapons, the truck, and everything the script puts on the map.") : L("Where the players start and where the goals are, for every rule. Choose one in the list, then click where it belongs."),
        Step.Light => L("Sun, lamps, fog and sky. The view shows the colours that the game works out."), Step.Effects => L("Objects placed by the script, snow and breath, moving water, and the script itself. Everything goes into the US, EU and JP files."), _ => L("Draw the mini map, check the map, walk through it and export every file for US, EU and JP."),
    };
    public static string ListTitle(string l) => l switch { "DM" => L("Deathmatch"), "TDM1_A" => L("Team: first spawn, RED"), "TDM1_B" => L("Team: first spawn, BLUE"), "TDMR_A" => L("Team: respawn, RED"), "TDMR_B" => L("Team: respawn, BLUE"), "TCM1_A" => L("Team Capture: first spawn, RED"), "TCM1_B" => L("Team Capture: first spawn, BLUE"), "TCMR_A" => L("Team Capture: respawn, RED"), "TCMR_B" => L("Team Capture: respawn, BLUE"), "CM_GOAL" => L("Capture goal"), "TARGET" => L("Shooting range target"), "KEROTAN" => L("Kerotan"), "GOAL_A" => L("Team goal, red mark"), "GOAL_B" => L("Team goal, blue mark"), "CAMERA" => L("Camera of the lobby"), _ => l };
    public static string PlaceTitle(PlaceObj p) => PlaceNames.Find(p.P.Name, out int l, out int k) ? PlaceNames.Lists[l].count == 1 ? ListTitle(PlaceNames.Lists[l].list) : $"{ListTitle(PlaceNames.Lists[l].list)} {k}" : p.Name;
    public static string ZoneTitle(string key) => key switch { "zone.crawl" => "Crawl space (first person)", "zone.indoor" => "Indoor (no dust)", "zone.fence" => "Fence to hold on to", "zone.hang" => "Hang edge", "zone.hang2" => "Hang edge 2", "zone.kill" => "Deadly fall", "zone.water" => "Water", _ => key };
    static readonly string[] _zoneTexts = [L("Crawl space (first person)"), L("Indoor (no dust)"), L("Fence to hold on to"), L("Hang edge"), L("Hang edge 2"), L("Deadly fall"), L("Water"), L("Railing"), L("Ledge")];
    void WaterPanel()
    {
        W.Head(L("Water")); W.Hint(L("A surface with a level. Whoever falls in makes the splash and the rings that the game has in HARBOR.")); if (W.Btn(L("Add water"), true, -1)) AddWater(false); if (W.Btn(L("A sea under the whole map"), false, -1)) AddWater(true);
        W.Head(L("Deadly fall")); W.Hint(L("Whoever falls into this box dies at once, as in RAVINE. Place, size and height are free.")); if (W.Btn(L("Add a deadly box"), false, -1)) AddDeadly(false); if (W.Btn(L("Under the whole map"), false, -1, L("Deadly for everybody who falls off the map"))) AddDeadly(true); if (Chosen.FirstOrDefault() is not ZoneObj) RavineBase("p"); if (Doc!.Mission == null) BarrelPanel();
    }

    /// <summary>Water where the view looks, or round the whole map. The picture is the chosen one, else the water of HARBOR from the user's disc.</summary>
    public void AddWater(bool sea)
    {
        var d = Doc!; uint tex = Imported.CodeOf("harbor_water"); Picture? pic = null; if (!d.Textures.ContainsKey(tex)) pic = SeaPicture(); var b = Core.Box.Empty; foreach (var c in d.All<ColObj>()) b.Add(c.Bounds()); if (b.IsEmpty) b = d.Bounds(); int id = 0;
        Edit(L("Add water"), () =>
        {
            if (pic != null) d.SetTexture(tex, pic, "harbor_water"); else if (!d.Textures.ContainsKey(tex)) tex = d.Textures.ContainsKey(_pic) ? _pic : Plain.Use(d);
            var f = V3.From(Cam.Focus); id = sea ? Water.Add(d, new(b.Center.X, b.Lo.Y - 1000, b.Center.Z), b.Size.X + 80000, b.Size.Z + 80000, 6000, tex).Id : Water.Add(d, new(Math.Round(f.X / 250) * 250, Math.Max(f.Y, b.Lo.Y) + 500, Math.Round(f.Z / 250) * 250), 10000, 10000, 2000, tex).Id;
        }); Sel.Set(id);
    }

    void AddDeadly(bool all)
    {
        var d = Doc!; var b = Core.Box.Empty; foreach (var c in d.All<ColObj>()) b.Add(c.Bounds()); if (b.IsEmpty) b = d.Bounds(); var f = V3.From(Cam.Focus); int id = 0; int n = d.All<ZoneObj>().Count(Water.IsDeadly) + 1;
        Edit(L("Deadly fall"), () => id = d.Add(new ZoneObj { Name = L("Deadly fall") + " " + n, Z = all ? new ColZone { Id = Water.KillId, Center = new(b.Center.X, b.Lo.Y - 6000, b.Center.Z), Half = new(b.Size.X / 2 + 10000, 2000, b.Size.Z / 2 + 10000) } : new ColZone { Id = Water.KillId, Center = new(Math.Round(f.X / 250) * 250, Math.Max(f.Y, b.Lo.Y) - 500, Math.Round(f.Z / 250) * 250), Half = new(3000, 1000, 3000) } }).Id); Sel.Set(id);
    }

    StageScript? _killSc; Stage? _killOf;
    /// <summary>Only the program of RAVINE lets somebody die by a fall: one click takes it as the base.</summary>
    /// <summary>Barrels of a versus map. A mission has them in its list of people and things.</summary>
    void BarrelPanel()
    {
        W.Head(L("Explosive barrels")); W.Hint(L("It blows up when it is shot or when something explodes beside it, and sets the place on fire. Players can walk through it.")); int n = Doc!.All<ThingObj>().Count(t => t.Kind == ThingKind.Barrel); if (n > 0) W.Info(L("Explosive barrels"), L("{0} of {1}", n, Mission.Most(ThingKind.Barrel)));
        if (Doc.Base != null && Mission.CanBarrel(Doc.Base)) { if (W.Btn(L("Add a barrel"), false, -1)) AddBarrel(V3.From(Cam.Focus)); return; } BaseFor(L("The base stage of this map has no barrels."), GameOf(Doc.Base) == 2 ? "n02kai" : "n02", "SOVIET PATROL BASE", "b");
    }

    public void AddBarrel(V3 at)
    {
        var d = Doc!; if (d.All<ThingObj>().Count(t => t.Kind == ThingKind.Barrel) >= Mission.Most(ThingKind.Barrel)) { Say(L("The game's own stages have no more of these."), Grade.Warning); return; } var b = d.Bounds(); int id = 0; at = new(Math.Round(at.X / 50) * 50, Math.Max(at.Y, b.Lo.Y), Math.Round(at.Z / 50) * 50);
        Edit(L("Add a barrel"), () => id = Mission.AddBarrel(d, at).Id); Sel.Set(id); UseTool(Tool.Move);
    }

    void RavineBase(string id) { if (Doc!.All<ZoneObj>().Any(Water.IsDeadly) && BaseScript() is { } sc && !Water.CanKill(sc)) { if (GameOf(Doc.Base) == 2) BaseFor(L("The base stage of this map has no deadly falls."), "n13kai", "RAVINE", id); else W.Para(L("Deadly falls need RAVINE, which is a map of MPO+."), 0, Theme.Warm); } }

    StageScript? BaseScript()
    {
        if (Doc?.Base is not { } st) return null; if (_killOf != st) { _killOf = st; _killSc = null; foreach (var n in st.Scripts) try { _killSc = new StageScript(st.Files[n]); break; } catch (Exception e) when (Known(e)) { } } return _killSc;
    }

    /// <summary>The program of another stage is needed: one click takes it as the base.</summary>
    void BaseFor(string why, string stage, string title, string id)
    {
        int game = GameOf(Doc!.Base); W.Para(why, 0, Theme.Warm); if (Doc.Mission == null && Discs(game).Count > 0) { if (W.Btn(L("Take {0} ({1}) as the base", title, stage) + "##" + id, true, -1, L("Script, sounds and program come from {0} then. Your map stays as it is.", title))) SetBase(() => FromDiscs(game, stage)); } else W.Hint(L("Only versus maps on {0} have them.", stage));
    }

    void DeadlyInspector(ZoneObj z, string key)
    {
        double top = z.Z.Center.Y + z.Z.Half.Y; if (W.Metres(L("Deadly below"), ref top)) Edit(L("Deadly below"), () => Water.SetLevel(Doc!.Own<ZoneObj>(z.Id)!, top), key + "db"); RavineBase("d");
    }

    Picture? SeaPicture()
    {
        foreach (var i in Discs(0).OrderByDescending(i => i.Game)) try { using var disc = new Core.Formats.Disc(i.Path); if (disc.Open(i.Game == 2 ? "n14kai" : "n14") is not { } st) continue; var m = StageIo.Load(st, []); if (m.All<MeshObj>().FirstOrDefault(o => o.Model?.Contains("_sea_") == true) is { } o && o.Mesh.Count > 0 && m.Textures.TryGetValue(o.Mesh.Tex.Take(o.Mesh.Count).GroupBy(x => x).MaxBy(g => g.Count())!.Key, out var t)) return t.Pic; } catch (Exception e) when (Known(e)) { }
        return null;
    }

    void WaterInspector(ZoneObj z, string key)
    {
        double y = Water.Level(z); if (W.Metres(L("Water level"), ref y)) Edit(L("Water level"), () => Water.SetLevel(Doc!.Own<ZoneObj>(z.Id)!, y), key + "wl");
        var kill = Water.Deadly(Doc!, z); bool dead = kill != null; if (W.Check(L("Who sinks in it dies"), ref dead)) Edit(L("Water"), () => Water.SetDeadly(Doc!, z, dead ? 1000 : -1));
        if (kill != null) { double deep = Water.Level(z) - (kill.Z.Center.Y + kill.Z.Half.Y); if (W.Metres(L("Dies from this depth"), ref deep, 0, 1e5)) Edit(L("Dies from this depth"), () => Water.SetDeadly(Doc!, z, Math.Max(0, deep)), key + "dd"); RavineBase("w"); }
        if (Water.Surface(Doc!, z) is { } m) { if (W.Btn(L("Show the surface"), false, -1)) Sel.Set(m.Id); }
    }

    static string ZoneHelp(string key) => key switch { "zone.crawl" => L("For vents, pipes and gaps under objects, about 0.5 m high. Lay it over the whole floor that players crawl on."), "zone.water" => L("The top of the box is the surface. Who falls in makes the splash and the rings of the game."), "zone.indoor" => L("Switches off the dust in front of the camera inside buildings."), "zone.fence" or "zone.hang" or "zone.hang2" => L("Used by the stock maps beside fences and edges. For new railings and ledges use the Movement step."), _ => L("Whoever falls into this box dies at once, as in RAVINE. Place, size and height are free.") };
    public static string LampTitle(LightKind k) => k switch { LightKind.Lamp => "Lamp", LightKind.Spot => "Spotlight", LightKind.Tube => "Neon tube", _ => "Shade box" }; static readonly string[] _lampTexts = [L("Lamp"), L("Spotlight"), L("Neon tube"), L("Shade box")];
    public static string ShapeTitle(ShapeKind k) => k switch { ShapeKind.Floor => L("Floor"), ShapeKind.Wall => L("Wall"), ShapeKind.Box => L("Box"), ShapeKind.Ramp => L("Ramp"), ShapeKind.Stairs => L("Stairs"), ShapeKind.Pillar => L("Pillar"), ShapeKind.Doorway => L("Doorway"), ShapeKind.Room => L("Room"), ShapeKind.Railing => L("Railing"), ShapeKind.Fence => L("Fence"), _ => L("Roof") };
    static string SurfaceTitle(string key) => key switch { "surface.floor" => L("Floor"), "surface.wall" => L("Wall"), "surface.fence" => L("Fence: stops players, bullets pass"), "surface.bullets" => L("Stops bullets only"), "surface.body" => L("Stops players only"), "surface.crawl" => L("Crawl opening"), _ => L("Rim of a ledge") };
    static string SoundTitle(uint h) { var n = Geom.SoundName(h); var b = n.Split('_')[0] switch { "CONC" => L("Concrete"), "IRON" => L("Metal"), "SOIL" => L("Earth"), "WOOD" => L("Wood"), "ROCK" => L("Rock"), "GRAS" => L("Grass"), "LEAF" => L("Leaves"), "MOSS" => L("Moss"), "SNOW" => L("Snow"), "WATE" => L("Water"), "PIPE" => L("Pipe"), "RUBB" => L("Rubber"), "CLOT" => L("Cloth"), "RLEF" => L("Leaves on a roof"), "RAIL" => L("Rail"), "GLAS" => L("Glass"), "PAPE" => L("Paper"), "AIR" => L("Silent"), _ => n }; return n.Contains('_') ? b + " " + n.Split('_')[1] : b; }

    // ---------------------------------------------------------------- list on the left
    static readonly string ArabicName = "\uFE94\uFEF4\uFE91\uFEAE\uFECC\uFEDF\uFE8D"; public static string LangName(string c, string n) => c == "ar" ? ArabicName : n;
    public void SetLang(string c) { Loc.Set(c); Set.Lang = c; Set.Save(); Log.Clear(); _toasts.Clear(); }

    void Outliner()
    {
        if (Step == Step.Finish) { FinishList(); return; } W.Search("##search", ref _search); var l = Doc!.Items.Where(i => Fits(i, Step) && (_search.Length == 0 || Title(i).Contains(_search, StringComparison.OrdinalIgnoreCase))).OrderBy(i => i switch { LadderObj => 1, CatchObj c => c.Kind == CatchKind.Railing ? 2 : 3, CornerObj => 4, _ => 0 }).ToList();
        if (l.Count == 0) { W.Gap(); W.Hint(_search.Length > 0 ? L("Nothing with this name.") : L("Nothing here yet. The panel on the right adds things.")); return; }
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, default(Vector2)); ImGui.BeginChild("##items", new(0, -20 * Theme.S), ImGuiChildFlags.None, ImGuiWindowFlags.NoNav); if (Step == Step.Spawns) { if (Solo) SoloList(l); else PlaceList(l.OfType<PlaceObj>()); } else { unsafe { var clip = new ImGuiListClipperPtr(ImGuiNative.ImGuiListClipper_ImGuiListClipper()); clip.Begin(l.Count, 24 * Theme.S); while (clip.Step()) for (int i = clip.DisplayStart; i < clip.DisplayEnd; i++) ItemRow(l[i], l, i); clip.End(); clip.Destroy(); } } ImGui.Dummy(default); ImGui.EndChild(); ImGui.PopStyleVar(); W.Cap(L("{0} chosen of {1}", Sel.Ids.Count, l.Count));
    }
    static string Title(Item i) => i is PlaceObj p ? PlaceTitle(p) : i is ZoneObj z && ZoneKind.Key(z.Z.Id) is { } k ? L(ZoneTitle(k)) + (z.Name.StartsWith("Zone ") ? " " + z.Name[5..] : "") : i.Name;
    static Ico IconOf(Item i) => i switch { MeshObj { Role: Role.Sky } => Ico.Sky, MeshObj { Role: Role.Prop } => Ico.Stage, MeshObj => Ico.Cube, ColObj => Ico.Wall, CatchObj => Ico.Rail, LadderObj => Ico.Ladder, GuardObj => Ico.Spawn, RouteObj => Ico.Rail, ThingObj => Ico.Stage, CornerObj => Ico.Corner, ZoneObj => Ico.Zone, PlaceObj p => PlaceNames.Find(p.P.Name, out int l, out _) && PlaceNames.IsSpawn(l) ? Ico.Spawn : Ico.Flag, _ => Ico.Lamp };
    void ItemRow(Item i, List<Item> l, int at)
    {
        float k = Theme.S, h = 24 * k; bool on = Sel.Has(i.Id); ImGui.PushID(i.Id); var p = ImGui.GetCursorScreenPos(); float w = W.Width; ImGui.SetNextItemAllowOverlap(); if (W.Line("row", Title(i), on, null, false, i.Hidden ? Theme.C(0xC8C8C8, .6f) : null, 24, 24, 0, (dl, q, c) => Icons.Draw(dl, IconOf(i), q - new Vector2(1, 8) * k, 16 * k, c), true, true)) { var io = ImGui.GetIO(); if (io.KeyShift && Sel.Ids.Count > 0) { int a = Math.Min(_listStart, at), b = Math.Max(_listStart, at); Sel.Set(l.Skip(a).Take(b - a + 1).Select(x => x.Id)); } else { if (io.KeyCtrl) Sel.Toggle(i.Id); else Sel.Set(i.Id); _listStart = at; } }
        W.Seen["item:" + i.Name] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax()); if (ImGui.IsItemHovered()) { if (ImGui.IsMouseDoubleClicked(0)) FrameSel(); if (ImGui.IsMouseReleased(ImGuiMouseButton.Right)) { if (!on) Sel.Set(i.Id); _ctx = true; _ctxAt = _vs / 2; } } ImGui.SetCursorScreenPos(p + new Vector2(w - 24 * k, 0)); if (W.Icon("eye" + i.Id, i.Hidden ? Ico.EyeOff : Ico.Eye, i.Hidden ? L("Show") : L("Hide"), false, 23 * k)) { var dirty = Doc!.Dirty; Edit(L("Hide"), () => Doc.Own<Item>(i.Id)!.Hidden = !i.Hidden); Doc.Dirty = dirty; } ImGui.SetCursorScreenPos(p + new Vector2(0, h)); ImGui.PopID();
    }
    void PlaceList(IEnumerable<PlaceObj> l)
    {
        foreach (var g in l.Where(p => !p.Hidden).GroupBy(p => PlaceNames.Find(p.P.Name, out int q, out _) ? q : 99).OrderBy(g => g.Key)) { if (g.Key == 99) continue; var (n, _, _, team) = PlaceNames.Lists[g.Key]; var c = team == 1 ? Theme.C(0xFFC4BC) : team == 2 ? Theme.C(0xC9DCFF) : Theme.White; bool open = W.Fold(n, ListTitle(n), c); var (a, b) = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax()); W.Seen["list:" + n] = (a, b); if (team > 0) ImGui.GetWindowDrawList().AddRectFilled(new(b.X - 6 * Theme.S, a.Y), new(b.X, b.Y - 1), Theme.U(team == 1 ? Scene3D.Red : Scene3D.Blue)); if (!open) continue; var q = g.Cast<Item>().ToList(); for (int i = 0; i < q.Count; i++) ItemRow(q[i], q, i); }
    }

    // ---------------------------------------------------------------- right side
    void RightPanel()
    {
        if (Set.Guide) { W.Hint(StepHelp(Step)); W.Gap(2); } if (Sel.InFaces && Step is Step.Model or Step.Pictures or Step.Collision && Sel.InFaces) FacePanel(); else if (Sel.Ids.Count > 0) Inspector();
        switch (Step) { case Step.Model: ModelPanel(); break; case Step.Pictures: PicturePanel(); break; case Step.Collision: CollisionPanel(); break; case Step.Moves: MovesPanel(); break; case Step.Zones: ZonesPanel(); break; case Step.Spawns: SpawnsPanel(); break; case Step.Light: LightPanel(); break; case Step.Effects: EffectsPanel(); break; default: FinishPanel(); break; }
    }

    void Inspector()
    {
        var l = Chosen.ToList(); if (l.Count == 0) return; W.Head(l.Count == 1 ? Title(l[0]) : L("{0} things", l.Count)); int one = l.Count == 1 ? l[0].Id : 0; string key = "insp" + one;
        if (l.Count == 1)
        {
            var i = l[0]; if (i is not PlaceObj) { var n = i.Name; if (W.Text(L("Name"), ref n)) Edit(L("Name"), () => { var q = Doc!.Dirty; Doc.Own<Item>(one)!.Name = n; Doc.Dirty = q; }, key + "n"); } var p = i.Position; if (i is not ColObj { From: not 0 } && W.Vec(L("Place in metres"), ref p)) Edit(L("Move"), () => Change(one, x => x.Position = p), key + "p");
            if (i.Yaw is { } y && i is not (MeshObj or LadderObj)) { double a = Math.Round(y, 1); if (W.Num(L("Direction"), ref a, 0, 360, .5f, "%.0f °")) Edit(L("Turn"), () => Change(one, x => x.Yaw = a), key + "y"); }
            switch (i)
            {
                case MeshObj m: MeshInspector(m, key); break; case ZoneObj z: { var h = z.Z.Half * 2; if (W.Vec(L("Size in metres"), ref h)) Edit(L("Scale"), () => { var x = Doc!.Own<ZoneObj>(one)!; x.Z.Half = new V3(Math.Abs(h.X), Math.Abs(h.Y), Math.Abs(h.Z)) / 2; x.Changed(); }, key + "s"); int t = Array.FindIndex(ZoneKind.Known, q => q.id == (z.Z.Id & 0xFFFFFF)); if (W.Combo(L("Kind"), ref t, ZoneKind.Known.Select(q => L(ZoneTitle(q.key))).ToList())) Edit(L("Kind"), () => { var x = Doc!.Own<ZoneObj>(one)!; x.Z.Id = ZoneKind.Known[t].id; x.Changed(); }); if (t < 0) W.Hint(L("Unknown zone {0}: the script of the stage uses it.", (z.Z.Id & 0xFFFFFF).ToString("x6"))); else W.Hint(ZoneHelp(ZoneKind.Known[t].key)); if (Water.Is(z)) WaterInspector(z, key); if (Water.IsDeadly(z)) DeadlyInspector(z, key); break; }
                case CatchObj c: { int t = c.Kind == CatchKind.Railing ? 0 : 1; if (W.Combo(L("Kind"), ref t, [L("Railing"), L("Ledge")])) Edit(L("Kind"), () => { var x = Doc!.Own<CatchObj>(one)!; x.Kind = t == 0 ? CatchKind.Railing : CatchKind.Ledge; x.Steps = t == 0 ? 3 : 2; x.Fresh(); }); W.Info(L("Length"), $"{c.Length / 1000:0.00} m"); if (W.Btn(L("Turn to the other side"), false, -1)) Edit(L("Turn to the other side"), () => { var x = Doc!.Own<CatchObj>(one)!; (x.A, x.B) = (x.B, x.A); x.Fresh(); }); W.Hint(L("The arrow shows the way out, over the drop. The line lies at the height of the floor.")); break; }
                case LadderObj d: { double h = d.Height; if (W.Metres(L("Height"), ref h, 3000, 16000, .05f)) Edit(L("Height"), () => { var x = Doc!.Own<LadderObj>(one)!; x.Height = (int)Math.Round(h / 500) * 500; x.Fresh(); }, key + "h"); int t = d.Turn16 / 16384; if (W.Combo(L("The climber looks"), ref t, ["+Z", "+X", "-Z", "-X"])) Edit(L("Turn"), () => { var x = Doc!.Own<LadderObj>(one)!; x.Turn16 = t * 16384; x.Fresh(); }); bool on = d.OnMap; if (W.Check(L("Show on the mini map"), ref on)) Edit(L("Ladder"), () => { var x = Doc!.Own<LadderObj>(one)!; x.OnMap = on; x.Fresh(); }); W.Hint(L("The two boxes at foot and top that the script watches are made with it. The rungs you see are in the model, not here.")); break; }
                case CornerObj: W.Hint(L("Here a pressed player can look and shoot round the end of the wall.")); break; case PlaceObj q: PlaceInspector(q); break; case GuardObj g2: GuardInspector(g2, key); break; case RouteObj r2: RouteInspector(r2, key); break; case ThingObj t2: ThingInspector(t2); break; case LightObj g: LampInspector(g, key); break; case ColObj c: { W.Info(L("Faces"), c.Faces.Count.ToString()); if (c.From > 0) W.Hint(L("Made from the model with the same name. It follows when the model changes.")); break; }
            }
        }
        W.Gap(2); if (l.Any(i => i is not PlaceObj)) { if (W.Btn(L("Duplicate"), false, 0, "Ctrl+D", l.Any(i => i is not (PlaceObj or ColObj { From: not 0 })))) Duplicate(); W.Same(); if (W.Btn(L("Delete"), false, 0, "Del")) DeleteSel(); }
    }
    void Change(int id, Action<Item> a) { var i = Doc!.Own<Item>(id)!; a(i); if (i is MeshObj { Collide: not ColMode.None } m) ColMake.Update(Doc, m); if (i is MeshObj q) q.Original = false; }

    void MeshInspector(MeshObj m, string key)
    {
        int id = m.Id; var r = V3.From(MeshObj.Euler(m.Rot)); r = new(Math.Round(r.X, 2) + 0.0, Math.Round(r.Y, 2) + 0.0, Math.Round(r.Z, 2) + 0.0); if (W.Vec(L("Turn in degrees"), ref r, false, .5f)) Edit(L("Turn"), () => Change(id, x => { ((MeshObj)x).Rot = MeshObj.FromEuler(r.F); ((MeshObj)x).Touch(); }), key + "r"); var s = V3.From(m.Scale); if (W.Vec(L("Scale"), ref s, false, .01f, "%.2f")) Edit(L("Scale"), () => Change(id, x => { ((MeshObj)x).Scale = s.F; ((MeshObj)x).Touch(); }), key + "s");
        W.Info(L("Faces"), m.Mesh.Count.ToString()); int role = (int)m.Role; if (W.Combo(L("Used as"), ref role, [L("Part of the map"), L("Object placed by the script"), L("Sky"), L("Template, not exported")])) Edit(L("Used as"), () => { var x = Doc!.Own<MeshObj>(id)!; Doc.Dirty |= Part.Model | Part.Script; x.Role = (Role)role; x.Original = false; if (x.Role is Role.Prop or Role.Sky && x.Model == null) x.Model = SafeName(x.Name); Doc.Dirty |= x.Part; });
        if (m.Role is Role.Prop or Role.Sky) { PropInspector(m, key); return; } if (m.Role == Role.Guide) return;
        int c = (int)m.Collide; if (W.Combo(L("Collision"), ref c, [m.Original ? L("As in the stage") : L("None"), L("From its faces"), L("A simple box")])) Edit(L("Collision"), () => { var x = Doc!.Own<MeshObj>(id)!; x.Collide = (ColMode)c; ColMake.Update(Doc, x); });
        if (m.Collide != ColMode.None) { int t = m.ColMat == Surface.Auto ? 0 : 1 + Array.FindIndex(Surface.Known, q => q.mat == m.ColMat); var names = new List<string> { L("Automatic: floors and walls") }; names.AddRange(Surface.Known.Select(q => SurfaceTitle(q.key))); if (W.Combo(L("Surface"), ref t, names)) Edit(L("Surface"), () => { var x = Doc!.Own<MeshObj>(id)!; x.ColMat = t == 0 ? Surface.Auto : Surface.Known[t - 1].mat; ColMake.Update(Doc, x); }); int so = m.Sound; if (W.Combo(L("Steps sound like"), ref so, Doc!.Sounds.Select(SoundTitle).ToList())) Edit(L("Steps sound like"), () => { var x = Doc.Own<MeshObj>(id)!; x.Sound = so; ColMake.Update(Doc, x); }); }
    }
    string SafeName(string n) { var b = new string([.. n.ToLowerInvariant().Select(c => char.IsAsciiLetterOrDigit(c) ? c : '_')]).Trim('_'); if (b.Length == 0) b = "object"; if (b.Length > 24) b = b[..24]; var o = b; int k = 1; while (Doc!.Base?.Has(o + ".mdp") == true) o = b + "_" + ++k; return o; }

    void PropInspector(MeshObj m, string key)
    {
        int id = m.Id; var r = V3.From(m.Rotor); if (m.Drift == null && W.Vec(L("Turns by itself, degrees a tick"), ref r, false, .1f, "%.0f")) Edit(L("Turns by itself, degrees a tick"), () => Doc!.Own<MeshObj>(id)!.Rotor = new(MathF.Round((float)r.X), MathF.Round((float)r.Y), MathF.Round((float)r.Z)), key + "o");
        if (m.Role == Role.Prop) { bool dr = m.Drift != null; if (W.Check(L("Its picture moves (water, clouds)"), ref dr, L("Needs a base stage whose program module knows moving pictures, such as n06kai."))) Edit(L("Its picture moves (water, clouds)"), () => { var x = Doc!.Own<MeshObj>(id)!; x.Drift = dr ? new Drift { U = 0, V = 20 } : null; if (dr) x.Record = -2; else if (x.Record == -2) x.Record = -1; }); if (m.Drift is { } q) { double u = q.U, v = q.V; if (W.Num(L("Sideways"), ref u, -400, 400, .5f)) Edit(L("Moving picture"), () => Doc!.Own<MeshObj>(id)!.Drift = q with { U = Math.Round(u) }, key + "u"); if (W.Num(L("Down"), ref v, -400, 400, .5f)) Edit(L("Moving picture"), () => Doc!.Own<MeshObj>(id)!.Drift = q with { V = Math.Round(v) }, key + "v"); W.Hint(L("4096 moves the picture once over its width in a tick; there are 30 ticks a second.")); } else { bool sh = m.Shared; if (W.Check(L("Share one model, without lamps"), ref sh, L("Many copies of one object then cost memory only once. The lamps of the map do not light them."))) Edit(L("Share one model, without lamps"), () => Doc!.Own<MeshObj>(id)!.Shared = sh); } }
        W.Hint(L("Model file: {0}", m.Model + ".mdp"));
    }

    // ---------------------------------------------------------------- 1 model
    void ModelPanel()
    {
        W.Head(L("Bring in a model")); if (W.Btn(L("File ..."), true, (W.Width - 6 * Theme.S) / 2, L("FBX, GLB, OBJ, DAE, BLEND and the model files of MGS1, 2, 3, 4, MGO and MPO"))) PickImport(); W.Same(); if (W.Btn(L("Folder ..."), false, -1, L("A folder of an older game: models, textures, collision and lamps together"))) Pick(L("Import a folder"), Need.Folder, ImportFrom);
        W.Head(L("Build with blocks")); float k = Theme.S, w = (W.Width - 3 * 6 * k) / 4; var kinds = Enum.GetValues<ShapeKind>(); for (int i = 0; i < kinds.Length; i++) { if (i % 4 > 0) W.Same(); if (ShapeButton(kinds[i], w)) { Shape = ShapeSpec.Default(kinds[i]); UseTool(Tool.Shape); } }
        W.Gap(2); var s = Shape; double a = s.W, b = s.H, c = s.D, t = s.T, ti = s.Tile; if (W.Metres(L("Width"), ref a, 50, 60000)) Shape = Shape with { W = a }; if (s.Kind != ShapeKind.Floor && W.Metres(L("Height"), ref b, 50, 40000)) Shape = Shape with { H = b }; if (s.Kind is not (ShapeKind.Fence or ShapeKind.Railing) && W.Metres(L("Depth"), ref c, 20, 60000)) Shape = Shape with { D = c }; if (s.Kind == ShapeKind.Doorway && W.Metres(L("Door width"), ref t, 600, 8000)) Shape = Shape with { T = t }; if (s.Kind == ShapeKind.Room && W.Metres(L("Wall thickness"), ref t, 50, 2000)) Shape = Shape with { T = t }; int n = s.N; if (s.Kind == ShapeKind.Stairs && W.Int(L("Steps"), ref n, 1, 64)) Shape = Shape with { N = n }; if (s.Kind == ShapeKind.Pillar && W.Int(L("Sides"), ref n, 3, 32)) Shape = Shape with { N = n }; if (W.Metres(L("Picture repeats every"), ref ti, 100, 20000)) Shape = Shape with { Tile = ti };
        W.Gap(1); PictureRow(); if (W.Btn(L("Place this block"), true, -1, null, true, _tool == Tool.Shape)) UseTool(Tool.Shape);
    }
    bool ShapeButton(ShapeKind s, float w)
    {
        float k = Theme.S, h = 54 * k; var p = ImGui.GetCursorScreenPos(); bool on = Shape.Kind == s, r = ImGui.InvisibleButton("##s" + s, new(w, h)), hot = ImGui.IsItemHovered(); var dl = ImGui.GetWindowDrawList(); dl.AddRectFilled(p, p + new Vector2(w, h), Theme.U(on || hot ? Theme.Accent : Theme.Key, hot && !on ? .8f : 1)); W.Seen["shape" + s] = (p, p + new Vector2(w, h)); var c = p + new Vector2(w / 2, h * .37f); foreach (var (a, b) in ShapeLines(s)) dl.AddLine(c + a * k * .95f, c + b * k * .95f, 0xFFFFFFFF, 1.5f * k); W.Fit(dl, Theme.Small, p + new Vector2(3 * k, h - 17 * k), w - 6 * k, 15 * k, 0xFFFFFFFF, W.V(W.Up(ShapeTitle(s))), .5f); W.Tip(L("Click it, then click in the view."), ShapeTitle(s)); return r;
    }
    static readonly Dictionary<ShapeKind, List<(Vector2, Vector2)>> _shapeLines = [];
    static List<(Vector2, Vector2)> ShapeLines(ShapeKind k)
    {
        if (_shapeLines.TryGetValue(k, out var l)) return l; var sp = ShapeSpec.Default(k) with { Detail = 1e9, N = k == ShapeKind.Stairs ? 4 : 6 }; if (k == ShapeKind.Floor) sp = sp with { H = 300 }; if (k == ShapeKind.Wall) sp = sp with { D = 700 }; if (k == ShapeKind.Doorway) sp = sp with { D = 600 }; var s = sp.Make(); var b = s.Bounds(); float f = 30 / (float)Math.Max(b.Size.X, Math.Max(b.Size.Y * 1.3, b.Size.Z)); var c = b.Center.F; Vector2 P(Vector3 v) { v = (v - c) * f; return new((v.X - v.Z) * .72f, (v.X + v.Z) * .34f - v.Y * .95f); } var e = new Dictionary<(Vector3, Vector3), (Vector3 n, int c)>(); l = [];
        for (int t = 0; t < s.Count; t++) { var n = Vector3.Normalize(s.FaceNormal(t)); for (int i = 0; i < 3; i++) { var a = s.P[3 * t + i]; var q = s.P[3 * t + (i + 1) % 3]; if (e.TryGetValue((q, a), out var o)) { if (Vector3.Dot(o.n, n) > .95f) { e.Remove((q, a)); continue; } } e[(a, q)] = (n, 1); } } foreach (var ((a, q), (n, _)) in e) if (n.X + n.Z * 1 + n.Y > .01f || k is ShapeKind.Fence) l.Add((P(a), P(q))); return _shapeLines[k] = l;
    }
    /// <summary>The picture that new blocks get: the one chosen in the files below the view.</summary>
    void PictureRow()
    {
        float k = Theme.S, h = 46 * k; var p = ImGui.GetCursorScreenPos(); float w = W.Width; var dl = ImGui.GetWindowDrawList(); bool hit = ImGui.InvisibleButton("##pr", new(w, h)); dl.AddRectFilled(p, p + new Vector2(w, h), Theme.U(ImGui.IsItemHovered() ? Theme.Accent : Theme.Row)); TexEntry? e = null; if (_pic != 0) Doc!.Textures.TryGetValue(_pic, out e); var a = p + new Vector2(3) * k; var b = a + new Vector2(40) * k; if (e != null) dl.AddImage(Scene.Icon(Doc!, _pic), a, b); else dl.AddRectFilled(a, b, Theme.X(0xA0A0A0)); W.Fit(dl, Theme.Small, new(b.X + 10 * k, p.Y + 4 * k), w - 66 * k, 16 * k, 0xFFFFFFFF, W.V(W.Up(L("Picture")))); W.Fit(dl, Theme.Body, new(b.X + 10 * k, p.Y + 21 * k), w - 66 * k, 20 * k, 0xFFFFFFFF, W.V(e?.Name ?? L("none yet, plain grey")), 0, false); if (hit) { _low3 = true; _lowTab = 0; } W.Tip(L("New blocks get the picture that is chosen in the files below the view."), L("Picture"));
    }

    // ---------------------------------------------------------------- 2 pictures
    void PicturePanel()
    {
        if (W.Btn(L("Add a picture ..."), true, -1)) Pick(L("Add a picture"), Need.File, p => AddPicture(p), "", PictureFile.Endings); W.Check(L("Only the ones in use"), ref _usedOnly); W.Search("##ps", ref _picSearch); W.Gap(1); PictureCells(false);
        float k = Theme.S; if (_pic == 0 || !Doc!.Textures.TryGetValue(_pic, out var e)) { W.Hint(L("Choose a picture to change it.")); return; } W.Head(e.Name); W.Info(L("Size"), $"{e.Pic.W} x {e.Pic.H}"); int c = e.Colors > 16 ? 1 : 0; if (W.Combo(L("Colours"), ref c, [L("16 colours, small"), L("256 colours, twice the memory")])) Edit(L("Colours"), () => { var x = Doc.SetTexture(_pic, e.Pic, e.Name); x.Colors = c == 0 ? 16 : 256; }); int z = Array.IndexOf(Sizes, Math.Max(e.Pic.W, e.Pic.H)); if (W.Combo(L("Longest side"), ref z, Sizes.Select(s => s + " px").ToList())) Edit(L("Size"), () => { double f = (double)Sizes[z] / Math.Max(e.Pic.W, e.Pic.H); static int P2(double v) { int p = 8; while (p * 1.42 < v) p *= 2; return p; } Doc.SetTexture(_pic, Turned(e.Pic, P2(e.Pic.W * f), P2(e.Pic.H * f)), e.Name); });
        bool adds = e.Pic.Adds; if (W.Check(L("Glows: adds its light"), ref adds, L("For a sun, a moon or the glow of a lamp: it brightens what is behind it"))) Edit(L("Glows: adds its light"), () => Doc.SetTexture(_pic, new Picture(e.Pic.W, e.Pic.H, e.Pic.Rgba) { Tiles = e.Pic.Tiles, Adds = adds, Name = e.Pic.Name }, e.Name));
        if (W.Btn(L("Replace ..."), false, (W.Width - 6 * k) / 2, L("Another picture for every face that shows this one"))) Pick(L("Replace the picture"), Need.File, p => Try(() => { var q = Imported.Small(PictureFile.Read(p), 256); Edit(L("Replace the picture"), () => { var x = Doc.SetTexture(e.Code, q, e.Name); if (q.HasHoles != e.Pic.HasHoles) MarkHoles(e.Code, q.HasHoles); }); }), "", PictureFile.Endings); W.Same(); if (W.Btn(L("Save as PNG ..."), false, -1)) Pick(L("Save the picture"), Need.Save, p => Try(() => File.WriteAllBytes(p.EndsWith(".png") ? p : p + ".png", PictureFile.Png(e.Pic))), e.Name + ".png", [".png"]);
        if (W.Btn(L("Find the faces that show it"), false, -1)) { var m = Doc.All<MeshObj>().FirstOrDefault(m => !m.Hidden && Enumerable.Range(0, m.Mesh.Count).Any(t => m.Mesh.Tex[t] == _pic)); if (m == null) Say(L("No face shows this picture."), Grade.Info); else { Sel.Set(m.Id); Sel.InFaces = true; for (int t = 0; t < m.Mesh.Count; t++) if (m.Mesh.Tex[t] == _pic) Sel.Faces.Add(t); FrameSel(); } }
    }
    /// <summary>The pictures as small tiles: chosen with a click, or pulled into the view.</summary>
    void PictureCells(bool low)
    {
        if (_usedRev != Doc!.Rev) { _usedRev = Doc.Rev; _used.Clear(); foreach (var m in Doc.All<MeshObj>()) if (m.Role is Role.Level or Role.Prop or Role.Sky) for (int t = 0; t < m.Mesh.Count; t++) _used.Add(m.Mesh.Tex[t]); } var l = Doc.Textures.Values.Where(t => (!_usedOnly || _used.Contains(t.Code)) && (_picSearch.Length == 0 || t.Name.Contains(_picSearch, StringComparison.OrdinalIgnoreCase))).OrderBy(t => t.File).ThenBy(t => t.Code).ToList();
        float k = Theme.S, g = 4 * k, pw = W.Width - 13 * k, want = low ? 74 : 60; int n = Math.Max(3, (int)(pw / (want * k))); float sz = MathF.Floor((pw - (n - 1) * g) / n), cap = low ? 16 * k : 0; if (!low) ImGui.BeginChild("##pics", new(0, Math.Min((l.Count + n - 1) / n * (sz + g) + 4, 300 * k))); var o0 = ImGui.GetCursorPos(); var dl = ImGui.GetWindowDrawList();
        for (int i = 0; i < l.Count; i++)
        {
            ImGui.SetCursorPos(o0 + new Vector2(i % n * (sz + g), i / n * (sz + cap + g))); var p = ImGui.GetCursorScreenPos(); ImGui.PushID((int)l[i].Code); if (ImGui.InvisibleButton("##t", new(sz, sz + cap))) { _pic = l[i].Code; } ImGui.PopID(); if (!ImGui.IsItemVisible()) continue; bool on = _pic == l[i].Code, hot = ImGui.IsItemHovered(); if (ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left, 6)) _drag = ("picture", l[i].Code, l[i].Name); var pc = l[i].Pic; float f = (sz - 2 * k) / Math.Max(pc.W, pc.H); var q = new Vector2(pc.W, pc.H) * f; var o = p + (new Vector2(sz) - q) / 2;
            dl.AddRectFilled(p, p + new Vector2(sz, sz + cap), Theme.U(on || hot ? Theme.Accent : Theme.C(0x35392F))); dl.AddImage(Scene.Icon(Doc, l[i].Code), o, o + q); if (on) dl.AddRect(p, p + new Vector2(sz, sz + cap), Theme.U(Theme.Accent), 0, ImDrawFlags.None, 3 * k); if (low) W.Fit(dl, Theme.Small, new(p.X + 3 * k, p.Y + sz), sz - 6 * k, cap, 0xFFFFFFFF, l[i].Name, 0, false); W.Seen["pic" + i] = W.Seen["pic:" + l[i].Name] = (p, p + new Vector2(sz)); W.Tip($"{pc.W} x {pc.H}, {l[i].Colors}   {l[i].File}   {L("Pull it onto a face in the view.")}", l[i].Name);
        } if (l.Count > 0) { ImGui.SetCursorPos(o0 + new Vector2(0, ((l.Count - 1) / n + 1) * (sz + cap + g) - g)); ImGui.Dummy(new(1, 1)); } if (!low) ImGui.EndChild();
    }
    static readonly int[] Sizes = [16, 32, 64, 128, 256, 512]; int _usedRev = -1; readonly HashSet<uint> _used = []; static Picture Turned(Picture p, int w, int h) { var q = p.Resized(w, h); q.Tiles = p.Tiles; return q; }
    public void AddPicture(string p) { var q = Imported.Small(PictureFile.Read(p), 256); var n = System.IO.Path.GetFileNameWithoutExtension(p); uint c = Imported.CodeOf(n); Edit(L("Add a picture"), () => Doc!.SetTexture(c, q, n)); _pic = c; _usedOnly = false; Go(Step.Pictures); }
    public void UsePicture(string name) => _pic = Doc!.Textures.Values.FirstOrDefault(t => t.Name == name)?.Code ?? 0;
    public void TurnSel(double deg) => Edit(L("Turn"), () => { foreach (var id in Sel.Ids.ToList()) if (Doc!.Own<Item>(id) is { } i) i.Turn(i.Position, deg); });
    void MarkHoles(uint code, bool holes) { foreach (var m in Doc!.All<MeshObj>().Where(m => m.Role == Role.Level && Enumerable.Range(0, m.Mesh.Count).Any(t => m.Mesh.Tex[t] == code)).ToList()) { var x = Doc.Own<MeshObj>(m.Id)!; x.Mesh = m.Mesh.Clone(); x.Original = false; for (int t = 0; t < x.Mesh.Count; t++) if (x.Mesh.Tex[t] == code) x.Mesh.Mode[t] = holes ? x.Mesh.Mode[t] | Draw.Cutout : x.Mesh.Mode[t] & ~Draw.Cutout; } }

    // ---------------------------------------------------------------- faces
    double _tile = 2000; int _fSurf, _fSound;
    void FacePanel()
    {
        W.Head(L("Faces chosen: {0}", Sel.Faces.Count)); float w = (W.Width - 6 * Theme.S) / 2; if (W.Btn(L("Hanging together"), false, w, L("Also a double click in the view"), Sel.Faces.Count > 0)) GrowFaces(); W.Same(); if (W.Btn(Step == Step.Collision ? L("Same surface") : L("Same picture"), false, -1, null, Sel.Faces.Count > 0)) SameFaces(true); if (W.Btn(L("Delete"), false, w, "Del", Sel.Faces.Count > 0)) DeleteFaces(); W.Same(); if (W.Btn(L("Leave the faces"), false, -1, "Tab")) { Sel.InFaces = false; return; }
        if (Sel.Faces.Count == 0) return; var it = Doc!.Find(Sel.One); if (it is MeshObj m)
        {
            if (W.Btn(L("Make it a thing of its own"), false, -1, L("Takes the faces out, so that they can be moved, turned and copied"))) { DetachFaces(); return; } if (W.Btn(L("Turn the faces round"), false, -1, L("The other side becomes the visible one"))) EditFaces(L("Turn the faces round"), (s, t) => { s.Flip(t); for (int k = 0; k < 3; k++) s.N[3 * t + k] = -s.N[3 * t + k]; });
            int f = Sel.Faces.First(); if (f >= m.Mesh.Count) return; var md = m.Mesh.Mode[f]; W.Cap(L("How they are drawn")); void Flag(string t, Draw d, string tip) { bool on = (md & d) != 0; if (W.Check(t, ref on, tip)) EditFaces(L("How they are drawn"), (s, q) => s.Mode[q] = on ? s.Mode[q] | d : s.Mode[q] & ~d); } Flag(L("Has holes (fence, leaves)"), Draw.Cutout, L("The clear parts of the picture let you look through.")); Flag(L("Lies on another face (poster, stain)"), Draw.Decal, L("Drawn after the wall behind it, so that it does not flicker.")); bool both = (md & Draw.OneSide) == 0; if (W.Check(L("Seen from both sides"), ref both)) EditFaces(L("How they are drawn"), (s, q) => s.Mode[q] = both ? s.Mode[q] & ~Draw.OneSide : s.Mode[q] | Draw.OneSide); Flag(L("Glows, lamps leave it alone"), Draw.Unlit, ""); Flag(L("The fog leaves it alone"), Draw.Clear, L("For a moon, a sun or hills far away")); Flag(L("Light beam (see-through, drawn last)"), Draw.Late, "");
            if (_pic != 0 && Doc.Textures.TryGetValue(_pic, out var e)) { if (W.Btn(L("Put the picture on: {0}", e.Name), true, -1)) { bool holes = e.Pic.HasHoles; EditFaces(L("Picture"), (s, t) => { s.Tex[t] = _pic; s.Mode[t] = holes ? s.Mode[t] | Draw.Cutout : s.Mode[t] & ~Draw.Cutout; }); } } else W.Hint(L("Choose a picture in the Pictures step to put it on these faces."));
            W.Metres(L("Picture repeats every"), ref _tile, 100, 40000); if (W.Btn(L("Lay the picture flat over the faces"), false, -1)) { var mt = m.Matrix; EditFaces(L("Lay the picture flat over the faces"), (s, t) => { var n = V3.From(Vector3.TransformNormal(s.FaceNormal(t), mt)).Unit; var a = n.Abs; for (int k = 0; k < 3; k++) { var p = Vector3.Transform(s.P[3 * t + k], mt); s.UV[3 * t + k] = (a.Y >= a.X && a.Y >= a.Z ? new Vector2(p.X, p.Z) : a.X > a.Z ? new Vector2(n.X > 0 ? -p.Z : p.Z, -p.Y) : new Vector2(n.Z > 0 ? p.X : -p.X, -p.Y)) / (float)_tile; } }); }
        }
        else if (it is ColObj c)
        {
            int f = Sel.Faces.First(); if (f >= c.Faces.Count) return; uint mat = c.Faces[f].Mat; _fSurf = Array.FindIndex(Surface.Known, q => q.mat == (mat & 0xFFFFFF)); if (W.Combo(L("Surface"), ref _fSurf, Surface.Known.Select(q => SurfaceTitle(q.key)).ToList())) EditCol(L("Surface"), x => x.With(x.Mat & 0xFF000000 | Surface.Known[_fSurf].mat)); if (_fSurf < 0) W.Hint($"{mat & 0xFFFFFF:x6}: " + (Surface.Holds(mat) ? L("stops players") : L("lets players through")) + ", " + (Surface.Bullets(mat) ? L("stops bullets") : L("lets bullets through")));
            _fSound = Surface.Slot(mat); if (W.Combo(L("Steps sound like"), ref _fSound, [.. Doc.Sounds.Select(SoundTitle), .. Enumerable.Repeat("-", Math.Max(0, 15 - Doc.Sounds.Count)), L("Silent")])) EditCol(L("Steps sound like"), x => x.With(Surface.WithSlot(x.Mat, _fSound))); if (W.Btn(L("Turn the faces round"), false, -1, L("A face stops only what comes from its front."))) EditCol(L("Turn the faces round"), x => new ColFace { V = [.. x.V.Reverse()], Mat = x.Mat, Hash = x.Hash });
        }
    }
    void EditFaces(string what, Action<Soup, int> a) => Edit(what, () => { var m = Doc!.Own<MeshObj>(Sel.One)!; m.Mesh = m.Mesh.Clone(); m.Original = false; foreach (var f in Sel.Faces) if (f < m.Mesh.Count) a(m.Mesh, f); });
    void EditCol(string what, Func<ColFace, ColFace> a) => Edit(what, () => { var c = Doc!.Own<ColObj>(Sel.One)!; c.Faces = c.Faces.Select((f, i) => Sel.Faces.Contains(i) ? a(f) : f).ToList(); c.Touch(); });

    // ---------------------------------------------------------------- 3 collision
    double _least = 250;
    void CollisionPanel()
    {
        var d = Doc!; W.Head(L("Everything at once")); if (W.Btn(L("Generate every collision automatically"), true, -1, L("Floors, walls, fences that bullets pass, invisible walls, railings and ledges to hang from, wall corners, ladders, crawl spaces in first person, water"))) AutoEverything();
        W.Para(L("A start, not a finished map: it can be wrong in places. Walk through it (F5), look at every edge and correct it by hand, or it will not play well. Pressed again, it makes everything anew; what you made or changed yourself stays."), 0, Theme.Warm, Theme.Small); W.Head(L("Make it from the model")); int with = d.All<MeshObj>().Count(m => m.Role == Role.Level && m.Collide != ColMode.None), all = d.All<MeshObj>().Count(m => m.Role == Role.Level); W.Hint(L("{0} of {1} parts of the map have automatic collision.", with, all)); W.Metres(L("Leave out parts under"), ref _least, 0, 3000);
        if (W.Btn(L("Make collision for everything"), true, -1, L("Replaces the collision of every part of the map. Your own faces and the zones stay."))) MakeCollision(); if (d.All<ColObj>().Any(c => c.From == 0 && c.Faces.Count > 50) && W.Btn(L("Join neighbouring faces"), false, -1, L("Fewer faces for the same shape: smaller file, faster on the PSP"))) { var l = d.All<ColObj>().Where(c => c.From == 0).ToList(); Run(L("Joining faces"), _ => l.ToDictionary(c => c.Id, c => FaceMerge.Run(c.Faces)), r => { int a = l.Sum(c => c.Faces.Count), b = r.Sum(x => x.Value.Count); Edit(L("Join neighbouring faces"), () => { foreach (var (id, f) in r) { var c = d.Own<ColObj>(id)!; c.Faces = f; c.Touch(); } }); Say(L("{0} faces became {1}.", a, b), Grade.Good); }); }
        W.Head(L("Draw a face")); int t = _colMat == Surface.Auto ? 0 : 1 + Array.FindIndex(Surface.Known, q => q.mat == _colMat); var names = new List<string> { L("Automatic: floors and walls") }; names.AddRange(Surface.Known.Select(q => SurfaceTitle(q.key))); if (W.Combo(L("Surface") + "##new", ref t, names)) _colMat = t == 0 ? Surface.Auto : Surface.Known[t - 1].mat; W.Combo(L("Steps sound like") + "##new", ref _colSound, d.Sounds.Select(SoundTitle).ToList()); if (W.Btn(L("Click four corners"), false, -1, null, true, _tool == Tool.ColQuad)) UseTool(Tool.ColQuad); if (W.Btn(L("Choose single faces"), false, -1, "Tab")) { Sel.Clear(); Sel.InFaces = false; ToggleFaces(); }
        W.Head(L("Colours in the view")); foreach (var (key, mat) in Surface.Known) { var c = Export.ColColor(mat); var p = ImGui.GetCursorScreenPos(); float h = ImGui.GetTextLineHeight(); ImGui.GetWindowDrawList().AddRectFilled(p + new Vector2(0, 2), p + new Vector2(h * 1.6f, h), Theme.U(new(c[0], c[1], c[2], 1))); ImGui.Dummy(new(h * 1.6f + 6, h)); ImGui.SameLine(); W.Label(SurfaceTitle(key)); }
    }
    public void AutoEverything()
    {
        var d = Doc!; if (!d.All<MeshObj>().Any(m => m.Role == Role.Level && m.Mesh.Count > 0)) { Say(L("The map has no level model yet."), Grade.Warning); return; } var f = d.Freeze(); double least = _least; Run(L("Making every collision"), t => AutoCollide.Run(f, least, t), r =>
        {
            Edit(L("Generate every collision automatically"), () => AutoCollide.Put(d, r, n => L(n.StartsWith("zone.") ? ZoneTitle(n) : n))); _finds = null; Views[3].Moves = true; foreach (var n in r.Notes) Say(n, Grade.Info); int rail = r.Catches.Count(c => c.Kind == CatchKind.Railing), crawl = r.Zones.Count(z => ZoneKind.Key(z.Id) == "zone.crawl");
            Say(L("{0} collision faces, {1} of them fences. {2} railings, {3} ledges, {4} wall corners, {5} ladders, {6} crawl spaces, {7} invisible walls.", r.Faces, r.Fences, rail, r.Catches.Count - rail, r.Corners.Count, r.Ladders.Count, crawl, r.Barriers.Count), Grade.Good); Say(L("Now walk through the map and correct it by hand."), Grade.Warning);
        }, true);
    }
    public void MakeCollision()
    {
        var d = Doc!; var l = d.All<MeshObj>().Where(m => m.Role == Role.Level && m.Mesh.Count > 0).ToList(); if (l.Count == 0) { Say(L("The map has no level model yet."), Grade.Warning); return; } double least = _least; Run(L("Making collision"), _ => l.Select(m => { var c = (MeshObj)m.Copy(); if (c.Collide == ColMode.None) c.Collide = ColMode.Faces; return (m.Id, c.Collide, f: ColMake.From(c, least)); }).ToList(), r => { Edit(L("Make collision for everything"), () => { foreach (var c in d.All<ColObj>().Where(c => c.From > 0 || c.From == 0 && c.Name == "Collision").ToList()) d.Remove(c.Id); foreach (var (id, mode, f) in r) { var m = d.Own<MeshObj>(id)!; m.Collide = mode; if (f.Count > 0) d.Add(new ColObj { Name = m.Name, From = id, Faces = f }); } }); Say(L("{0} collision faces made.", r.Sum(x => x.f.Count)), Grade.Good); }, true);
    }

    // ---------------------------------------------------------------- 4 movement
    void MovesPanel()
    {
        var d = Doc!; W.Head(L("Find them")); if (W.Btn(L("Find railings and ledges"), true, -1, L("Looks at every place a player gets to: railings about 1 m high and open edges, with 3.5 m or more to fall behind them"))) FindCatches();
        if (_finds != null) { int r = _finds.Count(c => c.Kind == CatchKind.Railing); W.Para(L("Found: {0} railings, {1} ledges that are not on the map yet.", r, _finds.Count - r), 0, Theme.Warm); if (_finds.Count > 0) { if (W.Btn(L("Add them"), true, (W.Width - 6 * Theme.S) / 2)) AddFinds(); W.Same(); } if (W.Btn(L("Forget them"), false, -1)) _finds = null; }
        if (W.Btn(L("Find wall corners"), false, -1, L("Free ends of walls where a player can lean round and shoot"))) FindCorners(); W.Head(L("Add by hand")); float w = (W.Width - 6 * Theme.S) / 2; void B(string t, Tool tool, float ww) { if (W.Btn(t, false, ww, null, true, _tool == tool)) UseTool(tool); } B(L("Railing"), Tool.Rail, w); W.Same(); B(L("Ledge"), Tool.Ledge, -1); B(L("Ladder"), Tool.Ladder, w); W.Same(); B(L("Wall corner"), Tool.Corner, -1);
        W.Gap(); W.Hint(L("Railing: the player climbs over it with TRIANGLE and hangs on the other side. Ledge: who walks off the edge catches it. The map now has {0} railings, {1} ledges, {2} ladders and {3} corners.", d.All<CatchObj>().Count(c => c.Kind == CatchKind.Railing), d.All<CatchObj>().Count(c => c.Kind == CatchKind.Ledge), d.All<LadderObj>().Count(), d.All<CornerObj>().Count()));
    }
    public void FindCatches() { var d = Doc!.Freeze(); if (!d.All<ColObj>().Any(c => c.Faces.Count > 0)) { Say(L("The map has no collision. Make it in the Collision step first."), Grade.Warning); return; } Run(L("Looking for railings and ledges"), t => { var f = new Finder(d, t); var old = d.All<CatchObj>().ToList(); return f.Catches(3500, 1000, t).Where(c => !old.Exists(o => o.Out.Dot(c.Out) > .97 && Math.Abs(o.A.Y - c.A.Y) < 300 && Math.Abs((c.Position - o.A).Dot(o.Out)) < 300 && (o.Position - c.Position).Length < (o.Length + c.Length) / 2 - 100)).ToList(); }, r => { _finds = r; Views[3].Moves = true; if (r.Count == 0) Say(L("There is nothing new to find. Players must be able to get to the edge, and 3.5 m must be free below it."), Grade.Info); }, true); }
    public void AddFinds() { var l = _finds!; _finds = null; var ids = new List<int>(); Edit(L("Railings and ledges"), () => { int n = Doc!.All<CatchObj>().Count(); foreach (var c in l) { c.Zone = Doc.FreeId(0x86C700); c.Line = Doc.FreeId(0x28E100); c.Name = $"{L(c.Kind == CatchKind.Railing ? "Railing" : "Ledge")} {++n}"; ids.Add(Doc.Add(c).Id); } }); Say(L("{0} added.", l.Count), Grade.Good); }
    public void FindCorners() { var d = Doc!.Freeze(); Run(L("Looking for wall corners"), t => { uint id = 0; return new Finder(d, t).Corners(d.All<CornerObj>().Select(c => c.C), () => id++, t); }, r => { Edit(L("Wall corners"), () => { int n = Doc!.All<CornerObj>().Count(); uint id = Doc.FreeId(0x13000); foreach (var c in r) { c.Id = id = Doc.FreeId(id); id++; Doc.Add(new CornerObj { C = c, Name = L("Corner") + " " + ++n }); } }); Say(L("{0} wall corners added.", r.Count), r.Count > 0 ? Grade.Good : Grade.Info); }, true); }

    // ---------------------------------------------------------------- 5 zones
    void ZonesPanel()
    {
        WaterPanel(); W.Head(L("New zone")); W.Combo(L("Kind") + "##newzone", ref ZoneType, ZoneKind.Known.Select(q => L(ZoneTitle(q.key))).ToList()); W.Hint(ZoneHelp(ZoneKind.Known[ZoneType].key)); if (W.Btn(L("Place the zone"), true, -1)) UseTool(Tool.Zone);
    }

    // ---------------------------------------------------------------- 6 spawns
    void PlaceInspector(PlaceObj p) { if (W.Btn(L("Click where it goes"), true, -1, null, true, _tool == Tool.Place)) UseTool(Tool.Place); if (p.P.Yaw != null && W.Btn(L("Look the way I look now"), false, -1)) { double y = Item.Wrap(Cam.Yaw + 180); Edit(L("Turn"), () => { foreach (var q in Chosen.OfType<PlaceObj>().ToList()) Doc!.Own<PlaceObj>(q.Id)!.Yaw = y; }); } }
    void SpawnsPanel()
    {
        if (Solo) { MissionPanel(); return; } var d = Doc!; W.Head(L("Place them")); W.Check(L("Go on to the next one after a click"), ref _placeNext); if (W.Btn(L("Click to place"), true, -1, null, true, _tool == Tool.Place)) { if (Chosen.FirstOrDefault() is not PlaceObj && d.All<PlaceObj>().FirstOrDefault(p => !p.Hidden) is { } f) Sel.Set(f.Id); UseTool(Tool.Place); }
        W.Head(L("All together")); if (W.Btn(L("Put them on the floor"), false, -1, L("Every spawn and goal drops onto the collision under it"))) DropPlaces(); if (W.Btn(L("Suggest a layout"), false, -1, L("Spreads every spawn and goal over the places that players get to: RED on one side, BLUE on the other"))) SuggestPlaces(); W.Gap(); W.Hint(L("Yellow: everybody. Red and blue: the two teams. The arrow shows where the player looks when he starts."));
    }
    void DropPlaces() { var d = Doc!; var s = Solid.Of(d.All<ColObj>().Where(c => c.From >= 0).SelectMany(c => c.Faces), Surface.Holds); var col = new List<(float y, int tri)>(); int n = 0; Edit(L("Put them on the floor"), () => { foreach (var p in (Sel.Ids.Count > 1 ? Chosen.OfType<PlaceObj>() : d.All<PlaceObj>().Where(p => !p.Hidden)).ToList()) { s.Column((float)p.P.Pos.X + .3f, (float)p.P.Pos.Z + .3f, col); foreach (var (y, t) in col) if (s.N[t].Y > .5f && y < p.P.Pos.Y + 500) { if (Math.Abs(y - p.P.Pos.Y) > 1) { d.Own<PlaceObj>(p.Id)!.P.Pos = new(p.P.Pos.X, Math.Round(y), p.P.Pos.Z); n++; } break; } } }); Say(L("{0} moved.", n), Grade.Good); }
    public void SuggestPlaces()
    {
        var d = Doc!.Freeze(); Run(L("Looking for good places"), t => PlacePlan.Make(d, t), r => { Edit(L("Suggest a layout"), () => { foreach (var (id, p, y) in r) { var q = Doc!.Own<PlaceObj>(id)!; q.P.Pos = p; if (y is { } v) q.Yaw = v; } }); Say(L("{0} spawns and goals placed.", r.Count), Grade.Good); }, true);
    }

    // ---------------------------------------------------------------- 7 light and sky
    void LampInspector(LightObj g, string key)
    {
        int id = g.Id; void E(string what, Action<Light> a, string k) => Edit(what, () => a(Doc!.Own<LightObj>(id)!.L), key + k); var L0 = g.L; var c = new Vector3(L0.Rgb[0], L0.Rgb[1], L0.Rgb[2]); if (W.Color(L("Colour"), ref c)) E(L("Colour"), x => x.Rgb = [(byte)c.X, (byte)c.Y, (byte)c.Z], "c"); if (L0.Kind == LightKind.Shade) { var a = new Vector3(L0.Ambient[0], L0.Ambient[1], L0.Ambient[2]); if (W.Color(L("Light from everywhere"), ref a)) E(L("Colour"), x => x.Ambient = [(byte)a.X, (byte)a.Y, (byte)a.Z], "a"); var s = L0.High - L0.Low; if (W.Vec(L("Size in metres"), ref s)) E(L("Scale"), x => { x.High = x.At + s / 2; x.Low = x.At - s / 2; }, "s"); W.Hint(L("Inside this box the sun is replaced by its own light: for rooms, tunnels and shadows of houses.")); return; }
        double r = 2 * L0.HalfReach; if (W.Metres(L("Reach"), ref r, 200, 60000)) E(L("Reach"), x => { x.HalfReach = r / 2; x.Cube = r; }, "r"); if (L0.Kind == LightKind.Tube) { double q = L0.Length; if (W.Metres(L("Length"), ref q, 100, 30000)) E(L("Length"), x => x.Length = q, "l"); }
        if (L0.Kind != LightKind.Lamp) { var dir = L0.Dir.Unit; double yaw = Item.Wrap(Math.Atan2(dir.X, dir.Z) * 180 / Math.PI), pit = Math.Asin(Math.Clamp(dir.Y, -1, 1)) * 180 / Math.PI; bool ch = W.Num(L("Direction"), ref yaw, 0, 360, .5f, "%.0f °"); ch |= W.Num(L("Up or down"), ref pit, -90, 90, .5f, "%.0f °"); if (ch) E(L("Turn"), x => { double p = pit * Math.PI / 180; var f = Item.Way(yaw); x.Dir = new(f.X * Math.Cos(p), Math.Sin(p), f.Z * Math.Cos(p)); }, "d"); }
        if (L0.Kind == LightKind.Spot) { double a = Math.Acos(Math.Clamp(L0.CosOuter, -1, 1)) * 360 / Math.PI; if (W.Num(L("Width of the beam"), ref a, 5, 170, .5f, "%.0f °")) E(L("Width of the beam"), x => { x.CosOuter = Math.Cos(a * Math.PI / 360); x.CosFull = Math.Cos(a * .55 * Math.PI / 360); }, "w"); } bool lev = (L0.For & 0x200) != 0, sol = (L0.For & 0x100) != 0; if (W.Check(L("Lights the map"), ref lev)) E(L("Lamp"), x => x.For = lev ? x.For | 0x200 : x.For & ~0x200u, "f"); if (W.Check(L("Lights the soldiers"), ref sol)) E(L("Lamp"), x => x.For = sol ? x.For | 0x100 : x.For & ~0x100u, "g");
    }
    void LightPanel()
    {
        GameSkies(); var d = Doc!; W.Head(L("Add a lamp")); float w = (W.Width - 6 * Theme.S) / 2; int n = 0; foreach (var k in new[] { LightKind.Lamp, LightKind.Spot, LightKind.Tube, LightKind.Shade }) { if (n++ % 2 == 1) W.Same(); if (W.Btn(L(LampTitle(k)), false, n % 2 == 1 ? w : -1, null, true, _tool == Tool.Lamp && LampKind == k)) { LampKind = k; UseTool(Tool.Lamp); } }
        W.Head(L("Sun or moon")); var s = d.Sun; var u = -s.SunDir.Unit; double yaw = Item.Wrap(Math.Atan2(u.X, u.Z) * 180 / Math.PI), pit = Math.Asin(Math.Clamp(u.Y, -1, 1)) * 180 / Math.PI; void Sun(Action<LightSet> a, string key) => Edit(L("Sun or moon"), () => { var q = new LightSet { SunDir = d.Sun.SunDir, Sun = [.. d.Sun.Sun], Ambient = [.. d.Sun.Ambient] }; a(q); d.Sun = q; d.Dirty |= Part.Light; }, key); bool ch = W.Num(L("Stands in direction"), ref yaw, 0, 360, .5f, "%.0f °"); ch |= W.Num(L("Height in the sky"), ref pit, 1, 90, .5f, "%.0f °"); if (ch) Sun(q => { double p = pit * Math.PI / 180; var f = Item.Way(yaw); q.SunDir = new(-f.X * Math.Cos(p), -Math.Sin(p), -f.Z * Math.Cos(p)); }, "sund"); byte[] c = [.. s.Sun], a2 = [.. s.Ambient]; if (W.Color(L("Its colour"), c)) Sun(q => q.Sun = c, "sunc"); if (W.Color(L("Light from everywhere"), a2)) Sun(q => q.Ambient = a2, "suna"); W.Cap(L("Ready moods")); Moods();
        W.Head(L("Fog and background")); var k0 = d.Look; void Lk(Look q, string key) => Edit(L("Fog and background"), () => { d.Look = q; d.Dirty |= Part.Look; }, key); double a1 = k0.FogNear, b = k0.FogFar, far = k0.Far; if (W.Metres(L("Fog begins"), ref a1, -100000, 400000, .3f)) Lk(k0 with { FogNear = a1 }, "fn"); if (W.Metres(L("Fog is full"), ref b, 1000, 800000, .5f)) Lk(k0 with { FogFar = b }, "ff"); var fc = k0.Fog; if (W.Color(L("Colour of the fog"), ref fc)) Lk(k0 with { Fog = fc }, "fc"); double most = k0.FogMost / 2.55; if (W.Num(L("Strongest"), ref most, 0, 100, .5f, "%.0f %%")) Lk(k0 with { FogMost = (int)Math.Round(most * 2.55) }, "fm"); var bc = k0.Back; if (W.Color(L("Background"), ref bc)) Lk(k0 with { Back = bc }, "bc"); if (W.Metres(L("View ends at"), ref far, 5000, 800000, .5f)) Lk(k0 with { Far = far }, "far");
        W.Head(L("Light on the soldiers")); var sc = k0.SoldierSun; if (W.Color(L("Main light"), ref sc)) Lk(k0 with { SoldierSun = sc }, "sc"); var sa = k0.SoldierAmbient; if (W.Color(L("Light from everywhere") + "##sol", ref sa)) Lk(k0 with { SoldierAmbient = sa }, "sa"); if (W.Btn(L("As on the map"), false, -1, L("Takes direction and colours from the sun above"))) Lk(k0 with { SoldierDir = (d.Sun.SunDir.Unit * 5000).F, SoldierSun = new(d.Sun.Sun[0], d.Sun.Sun[1], d.Sun.Sun[2]), SoldierAmbient = new(d.Sun.Ambient[0], d.Sun.Ambient[1], d.Sun.Ambient[2]) }, "sm");
        SkyPanel();
    }
    void Moods()
    {
        float w = (W.Width - 12 * Theme.S) / 3; int i = 0; void M(string t, byte[] sun, byte[] amb, double pit, Vector3 fog, double near, double far, Vector3 back) { if (i++ % 3 > 0) W.Same(); if (W.Btn(t, false, i % 3 == 0 ? -1 : w)) Edit(t, () => { double p = pit * Math.PI / 180; Doc!.Sun = new LightSet { Sun = sun, Ambient = amb, SunDir = new V3(-.6 * Math.Cos(p), -Math.Sin(p), -.8 * Math.Cos(p)) }; Doc.Look = Doc.Look with { Fog = fog, FogNear = near, FogFar = far, Back = back, FogMost = 255, SoldierSun = new(sun[0], sun[1], sun[2]), SoldierAmbient = new(amb[0], amb[1], amb[2]), SoldierDir = (Doc.Sun.SunDir * 5000).F }; Doc.Dirty |= Part.Light | Part.Look; }); }
        M(L("Day"), [128, 122, 104], [84, 88, 98], 52, new(170, 188, 205), 10000, 160000, new(150, 180, 214)); M(L("Evening"), [140, 86, 48], [66, 56, 66], 16, new(158, 100, 74), 4000, 110000, new(176, 108, 76)); M(L("Night"), [34, 42, 60], [30, 34, 48], 48, new(14, 18, 28), 2000, 80000, new(10, 13, 22)); M(L("Overcast"), [52, 54, 56], [92, 94, 98], 70, new(138, 142, 146), 2000, 80000, new(142, 146, 150)); M(L("Snow"), [84, 88, 98], [98, 104, 116], 40, new(186, 194, 204), 0, 60000, new(190, 198, 208)); M(L("Indoors"), [0, 0, 0], [58, 58, 62], 60, new(20, 20, 24), 20000, 200000, new(8, 8, 10));
    }
    void SkyPanel()
    {
        var d = Doc!; W.Head(L("Sky dome")); var sky = d.All<MeshObj>().Where(m => m.Role == Role.Sky).ToList(); foreach (var m in sky) { if (W.Btn(m.Name + "##sky" + m.Id, false, -1, L("Choose it to change turn, height, size and how it spins"))) Sel.Set(m.Id); if (Sel.Has(m.Id)) { double sp = m.Rotor.Y; if (W.Num(L("Spins, degrees a tick"), ref sp, -20, 20, .05f)) { sp = Math.Round(sp); if (sp != m.Rotor.Y) Edit(L("Sky dome"), () => Doc!.Own<MeshObj>(m.Id)!.Rotor = m.Rotor with { Y = (float)sp }, "skysp"); } W.Hint(L("The game takes whole degrees a tick: 1 is one turn in 12 seconds. The axis is above, in the box of the chosen thing.")); } }
        if (W.Btn(sky.Count == 0 ? L("Make a sky from a picture ...") : L("Another sky from a picture ..."), false, -1, L("A wide picture of a sky is bent round the map as a dome"))) Pick(L("Make a sky from a picture ..."), Need.File, p => Try(() => MakeSky(PictureFile.Read(p), System.IO.Path.GetFileNameWithoutExtension(p))), "", PictureFile.Endings);
    }
    public void MakeSky(Picture p, string name) { int id = 0; Edit(L("Sky dome"), () => { var d = Doc!; foreach (var m in d.All<MeshObj>().Where(m => m.Role == Role.Sky).ToList()) d.Remove(m.Id); var q = p.Resized(256, 128); q.Tiles = true; uint c = Imported.CodeOf("sky_" + name); d.SetTexture(c, q, "sky_" + name, 256); id = d.Add(new MeshObj { Name = L("Sky") + " " + name, Role = Role.Sky, Model = SafeName("sky_" + name), Mesh = SkyDome.Make(c), Pos = new(0, -10000, 0) }).Id; }); Sel.Set(id); }

    // ---------------------------------------------------------------- 8 effects
 string _cmdText = ""; int _cmdRev = -1, _tmpl;
    void EffectsPanel()
    {
        var d = Doc!; bool scroll = _canScroll.k == d.Base ? _canScroll.v : (_canScroll = (d.Base, d.Base != null && Effects.CanScroll(d.Base))).v; void Fx(Fx f, string key) => Edit(L("Effects"), () => { d.Fx = f; d.Dirty |= Part.Script; }, key);
        MusicPanel(); W.Head(L("Objects of the script")); W.Hint(L("Doors, crates, vehicles: models that the script puts on the map. Several copies cost little.")); if (W.Btn(L("Place an object ..."), true, -1, L("The objects of the stage are listed below the view"))) { _low3 = true; _lowTab = 1; } if (W.Btn(L("Bring in a model file ..."), false, -1)) { _importRole = Role.Prop; PickImport(); }
        bool moves = d.Base == null || Effects.CanMove(d.Base); W.Head(L("Weather")); if (!moves) W.Hint(L("This base stage cannot move things with the soldier: snow, rain and breath do not show here. Choose another base stage for them.")); var w = d.Fx.Weather; int k = w == null ? 0 : 1 + (int)w.Kind; if (W.Combo(L("Falls from the sky"), ref k, [L("Nothing"), L("Snow"), L("Rain")])) Fx(d.Fx with { Weather = k == 0 ? null : (w ?? new()) with { Kind = (Fall)(k - 1), Opacity = k == 1 ? 150 : k == 2 ? 120 : 90 }, WeatherNew = true }, "w"); if (w != null) { bool ni = w.Night; if (W.Check(L("Colours for the night"), ref ni)) Fx(d.Fx with { Weather = w with { Night = ni }, WeatherNew = true }, "wn"); double am = w.Amount, sp = w.Speed, wi = w.Wind, op = w.Opacity; if (W.Slide(L("Amount"), ref am, .25, 3)) Fx(d.Fx with { Weather = w with { Amount = am }, WeatherNew = true }, "wa"); if (W.Slide(L("Speed"), ref sp, .2, 3)) Fx(d.Fx with { Weather = w with { Speed = sp }, WeatherNew = true }, "ws"); if (W.Slide(L("Wind"), ref wi, -4, 4)) Fx(d.Fx with { Weather = w with { Wind = wi }, WeatherNew = true }, "ww"); if (W.Slide(L("Opacity"), ref op, 20, 255, "%.0f")) Fx(d.Fx with { Weather = w with { Opacity = (int)op }, WeatherNew = true }, "wo"); W.Hint(L("It falls around the own soldier, in front of the camera, and stops under a roof.")); }
        W.Head(L("Dust in the air")); bool hz = d.Fx.Haze != null; if (W.Check(L("Dust drifts past the camera"), ref hz, L("The haze of the game's own stages"))) Fx(d.Fx with { Haze = hz ? new() : null, HazeNew = true }, "h");
        if (d.Fx.Haze is { } hh) { var hc = new Vector3(hh.R, hh.G, hh.B); double ha = hh.Amount, hs = hh.Speed; if (W.Color(L("Colour of the dust"), ref hc)) Fx(d.Fx with { Haze = hh with { R = (byte)hc.X, G = (byte)hc.Y, B = (byte)hc.Z }, HazeNew = true }, "hc"); if (W.Slide(L("How thick"), ref ha, 0, 255, "%.0f")) Fx(d.Fx with { Haze = hh with { Amount = (int)ha }, HazeNew = true }, "ha"); if (W.Slide(L("Drift") + "##h", ref hs, -60, 60, "%.0f")) Fx(d.Fx with { Haze = hh with { Speed = (int)hs }, HazeNew = true }, "hs"); int rooms = d.All<ZoneObj>().Count(z => ZoneKind.Key(z.Z.Id) == "zone.indoor"); W.Hint(L("Indoor zones switch it off while the player is inside. The map has {0}.", rooms)); if (W.Btn(L("Add an indoor zone"), false, -1)) { ZoneType = Array.FindIndex(ZoneKind.Known, z => z.key == "zone.indoor"); Go(Step.Zones); UseTool(Tool.Zone); } }
        MistPanel(); TintPanel();
        W.Head(L("Breath in the cold")); bool br = d.Fx.Breath != null; if (W.Check(L("White breath at the mouth of the own soldier"), ref br)) Fx(d.Fx with { Breath = br ? new() : null, BreathNew = true }, "b"); if (d.Fx.Breath is { } b) { double op = b.Opacity, pe = b.Period / 30.0; if (W.Slide(L("Opacity") + "##b", ref op, 20, 255, "%.0f")) Fx(d.Fx with { Breath = b with { Opacity = (int)op }, BreathNew = true }, "bo"); if (W.Slide(L("Every ... seconds"), ref pe, 1.7, 8, "%.1f")) Fx(d.Fx with { Breath = b with { Period = (int)Math.Round(pe * 30) }, BreathNew = true }, "bp"); W.Hint(L("Each player sees the breath of his own soldier only.")); }
        W.Head(L("Own commands")); W.Hint(L("Lines of the stage script, added to the US, EU and JP files. The names of the commands are in the manual.")); if (_cmdRev != d.Rev && !ImGui.IsAnyItemActive()) { _cmdText = d.Fx.Commands; _cmdRev = d.Rev; } ImGui.PushFont(Theme.Mono); if (ImGui.InputTextMultiline("##cmds", ref _cmdText, 20000, new(-1, 90 * Theme.S))) { Fx(d.Fx with { Commands = _cmdText }, "cmd"); _cmdRev = d.Rev; } ImGui.PopFont(); if (W.Combo(L("Insert a template"), ref _tmpl, Templates.Select(t => t.name).ToList()) && _tmpl >= 0) { _cmdText = (_cmdText.TrimEnd() + "\n" + Templates[_tmpl].text).TrimStart(); Fx(d.Fx with { Commands = _cmdText }, "cmd"); _cmdRev = d.Rev; _tmpl = -1; } try { if (_cmdText.Length > 0) Effects.Lines(_cmdText); } catch (FormatException e) { W.Para(e.Message, 0, Theme.Bad); }
        if (W.Btn(L("Open the whole script"), false, -1, null, d.Base != null && d.Base.Scripts.Count > 0)) { _scriptOpen = true; _sections.Clear(); _scriptErr = null; }
    }
    (Stage? k, bool v) _canScroll;
    static (string name, string text)[] Templates => [(L("Object at a place"), "command h1e8d55 -m h123456 -r 0 0 0 -p 0 0 0 -s 100 100 100 -R 0 0 0"), (L("Moving picture (n06kai)"), "chara h79cd8f h558132 -m h123456 -r 0 -p 0 0 0 -s 0 20"), (L("Model that the script can move"), "chara h7a8ec1 h123456 -m h123456 -p 0 0 0 -r 0 0 0 -s 100 100 100"), (L("Fog"), "command hdde914 -n 2000 -f 80000 -r 14 18 28 -l 0 255"), (L("Background colour"), "command h91818c -r 10 13 22"), (L("Light on the soldiers"), "command h71e7d6 -d -2400 -3700 -2400 -c 62 62 42 -a 54 84 74"), (L("End of the view"), "command hb6e4d4 -f 250000")];
    Role? _importRole;
    void PutProp(V3 p) { if (PropModel == null) return; var d = Doc!; int id = 0; Edit(L("Object"), () => { var src = d.All<MeshObj>().FirstOrDefault(m => m.Model == PropModel); var s = src?.Mesh ?? new Mdp(d.Base!.Get(PropModel + ".mdp")!).Faces; id = d.Add(new MeshObj { Name = PropModel!, Model = PropModel, Mesh = s, Role = Role.Prop, Pos = p.F }).Id; }); Sel.Set(id); if (!ImGui.GetIO().KeyShift) UseTool(Tool.Move); }

   
    // ---------------------------------------------------------------- 9 finish
    Dictionary<char, int>? _miniPics; MiniMap? _mini; MapPlan? _plan;
    void FinishList()
    {
        if (_report == null) { W.Gap(); W.Hint(L("The check looks at everything that would go wrong in the game, as far as the files tell.")); if (W.Btn(L("Check the map"), true, -1)) CheckMap(); return; } if (W.Btn(L("Check again"), false, -1)) CheckMap(); if (_report == null) return; W.Label(L("Errors: {0}   Warnings: {1}", _report.Errors, _report.Warnings), _report.Errors > 0 ? Theme.Bad : _report.Warnings > 0 ? Theme.Warm : Theme.Good, Theme.Page); ImGui.BeginChild("##finds"); int n = 0;
        foreach (var f in _report.Findings) { ImGui.PushID(n++); var p = ImGui.GetCursorScreenPos(); float w = W.Width; Icons.Draw(ImGui.GetWindowDrawList(), f.Grade switch { Grade.Good => Ico.Check, Grade.Info => Ico.Info, _ => Ico.Warn }, p + new Vector2(0, 1), 15 * Theme.S, Theme.U(GradeColor(f.Grade))); ImGui.SetCursorPosX(ImGui.GetCursorPosX() + 22 * Theme.S); ImGui.BeginGroup(); W.Para(f.Text, w - 24 * Theme.S); ImGui.EndGroup(); var e = ImGui.GetItemRectMax(); if (f.Item != 0 || f.Where != null) { ImGui.SetCursorScreenPos(p); if (ImGui.InvisibleButton("##f", new(w, e.Y - p.Y))) { if (f.Item != 0 && Doc!.Find(f.Item) is { } it) { Sel.Set(it.Id); Cam.Frame(new Box(it.Position - V3.One * 3000, it.Position + V3.One * 3000)); } else if (f.Where is { } q) Cam.Frame(new Box(q - V3.One * 4000, q + V3.One * 4000)); } if (ImGui.IsItemHovered()) { ImGui.SetMouseCursor(ImGuiMouseCursor.Hand); ImGui.GetWindowDrawList().AddRectFilled(p - new Vector2(3), e + new Vector2(3), Theme.U(Theme.Text, .06f), 4); } } ImGui.PopID(); W.Gap(1); } ImGui.Dummy(default); ImGui.EndChild();
    }
    public void CheckMap() { var d = Doc!.Freeze(); _report = null; Run(L("Checking the map"), t => Checks.Run(d, t), r => _report = r, true); }
    public void DrawMiniMap() { var d = Doc!.Freeze(); var plan = _plan; Run(L("Drawing the mini map"), t => { var f = new Finder(d, t); var keys = d.Base != null ? MiniMap.Keys(d.Base) : ['1']; if (keys.Count == 0) keys = ['1']; plan ??= MiniMap.Suggest(f.Reach, keys); return (plan, MiniMap.Make(d, plan, f.Reach)); }, r => { _plan = r.plan; _mini = r.Item2; _miniPics = _mini.Pics.Keys.ToDictionary(k => k, k => Tex.Make(_mini.Picture(k), false, false)); Edit(L("Mini map"), () => { Doc!.Fx = Doc.Fx with { Map = r.plan, MapNew = true }; Doc.Dirty |= Part.Script; }); }, true); }
    void FinishPanel()
    {
        var d = Doc!; W.Head(L("1. Mini map")); if (d.Base != null && _mapKeys.k != d.Base) _mapKeys = (d.Base, MiniMap.Keys(d.Base)); if (W.Btn(L("Draw the mini map"), _mini == null, -1, L("From the collision, in the look of the stock ones: walls, blocks, ladders, one picture for each storey"))) DrawMiniMap(); if (_mini != null && _plan != null && _miniPics != null) { foreach (var s in _mini.Storeys) { W.Label(s.Key == 'B' ? L("Cellar") : L("Storey {0}", s.Key), Theme.Muted, Theme.Small); float w = W.Width, h = w * _mini.H / _mini.W; if (h > 230 * Theme.S) { h = 230 * Theme.S; w = h * _mini.W / _mini.H; } var p = ImGui.GetCursorScreenPos(); ImGui.GetWindowDrawList().AddRectFilled(p, p + new Vector2(w, h), 0xFF22281A, 4); if (_miniPics.TryGetValue(s.Key, out int t)) ImGui.GetWindowDrawList().AddImage(t, p, p + new Vector2(w, h)); ImGui.Dummy(new(w, h)); double y = s.From; if (s != _mini.Storeys[0] && W.Metres(L("Begins at") + "##" + s.Key, ref y, -100000, 100000, .05f)) _plan = _plan with { Storeys = _plan.Storeys.Select(q => q.Key == s.Key ? q with { From = (int)y } : q).ToList() }; } if (_mini.Storeys.Count > 1) W.Hint(L("Change a height, then draw again.")); if (_plan.Storeys.Count > 1 && W.Btn(L("Suggest the storeys again"), false, -1)) { _plan = null; DrawMiniMap(); } }
        if (d.Base != null && _mapKeys.v.Count == 0) W.Hint(L("This stage has no mini map to replace.")); W.Head(L("2. Check")); if (W.Btn(L("Check the map") + "##r", _report == null, -1)) CheckMap(); if (_report != null) foreach (var b in _report.Budgets) W.Bar(b.Name, b.Share, b.Limit > 100000 ? $"{b.Used / 1048576.0:0.00} / {b.Limit / 1048576.0:0.00} MB" : $"{b.Used} / {b.Limit}"); W.Head(L("3. Walk")); if (W.Btn(L("Walk on the map"), false, -1, L("With the rules of the collision: walls, railings, ladders, crawl zones") + "  F5")) StartWalk(); W.Head(L("4. Export")); if (W.Btn(L("Export the stage ..."), true, -1)) ExportDialog(); if (W.Btn(L("Save for Blender ..."), false, -1, L("GLB, FBX or OBJ with model, collision, zones and spawns"))) Pick(L("Save for Blender ..."), Need.Save, SaveModel, d.Title + ".glb", [".glb", ".fbx", ".obj"]);
    }
    (Stage? k, List<char> v) _mapKeys = (null, []);
    public void SaveModel(string p) { var d = Doc!.Freeze(); Run(L("Saving"), _ => { var o = new Export.Options { Collision = true, Zones = true, Places = true, Props = true }; if (p.EndsWith(".obj")) Export.Obj(d, o, p); else if (p.EndsWith(".fbx")) File.WriteAllBytes(p, Export.Fbx(d, o)); else File.WriteAllBytes(p = p.EndsWith(".glb") ? p : p + ".glb", Export.Glb(d, o)); return 0; }, _ => Say(L("Saved: {0}", System.IO.Path.GetFileName(p)), Grade.Good), true); }
}
