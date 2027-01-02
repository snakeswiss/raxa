// SPDX-License-Identifier: GPL-2.0-or-later
using System.Numerics;
using ImGuiNET;
using Raxa.Core;
using Raxa.Core.Formats;
using Raxa.Core.Scene;
using Raxa.Render;
using Raxa.Ui;

namespace Raxa;

/// <summary>Single player stages: soldiers, routes, start, truck and what the script makes.</summary>
sealed partial class App
{
    /// <summary>The open stage is a single player stage.</summary>
    public static bool Solo;
    int _soldiers = 6;

    public static string ThingTitle(ThingKind k) => k switch { ThingKind.Start => L("Player start"), ThingKind.Truck => L("Delivery truck"), ThingKind.Door => L("Door"), ThingKind.Crate => L("Breakable thing"), ThingKind.Pickup => L("Item"), ThingKind.Actor => L("Model"), ThingKind.Solid => L("Solid part"), ThingKind.Marker => L("Marker"), ThingKind.Goal => L("Goal"), ThingKind.Mine => L("Mine"), ThingKind.Claymore => L("Claymore"), ThingKind.Camera => L("Camera"), ThingKind.GunCamera => L("Gun camera"), ThingKind.Dog => L("Dog"), ThingKind.Boss => L("Boss"), ThingKind.Barrel => L("Explosive barrel"), ThingKind.Loot => L("Item with choices"), ThingKind.Kerotan => L("Kerotan"), ThingKind.Prisoner => L("Prisoner"), _ => L("Thing") };
    static string KindTitle(int k) => k switch { 0 => L("Reach the goal"), 1 => L("Rescue the prisoner"), 3 => L("All soldiers out"), 4 => L("Alert from the start"), 5 => L("Hold out until the time is up"), 6 => L("Reach the goal in time"), 7 => L("No soldiers: gun cameras, claymores and a clock"), 8 => L("Not be seen"), 9 => L("All soldiers in stealth"), 10 => L("Boss: the men with the masks"), _ => L("As the game's own list says") };
    Gear? _gear;

    void SoloList(List<Item> l)
    {
        void Group(string id, string t, IEnumerable<Item> g, Vector4 c) { var q = g.ToList(); if (q.Count == 0) return; bool open = W.Fold(id, $"{t}  {q.Count}", c); W.Seen["list:" + id] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax()); if (!open) return; for (int i = 0; i < q.Count; i++) ItemRow(q[i], q, i); }
        Group("s0", L("Start and places of the script"), l.Where(i => i is PlaceObj && !PlaceNames.Find(((PlaceObj)i).P.Name, out _, out _) && (!i.Hidden || Sel.Has(i.Id)) || i is ThingObj { Kind: ThingKind.Start }), Theme.C(0xFFE27A)); Group("s1", L("Soldiers"), l.Where(i => i is GuardObj), Theme.C(0xFFC4BC));
        var used = l.OfType<GuardObj>().Select(g => g.Route).Concat(l.OfType<ThingObj>().Where(t => t.Round != 0).Select(t => t.Round)).ToHashSet(); bool own = Doc!.Mission?.Own == true; Group("s2", L("Routes"), l.Where(i => i is RouteObj r && (!own || used.Contains(r.R.Name))), Theme.C(0xFFC4BC)); if (own) Group("s3", L("Routes without a soldier"), l.Where(i => i is RouteObj r && !used.Contains(r.R.Name)), Theme.C(0xC8C8C8)); foreach (var g in l.OfType<ThingObj>().Where(t => t.Kind != ThingKind.Start).GroupBy(t => t.Kind).OrderBy(g => g.Key)) Group("t" + g.Key, ThingTitle(g.Key), g, Theme.White); Group("s9", L("Places for versus rules"), l.Where(i => i is PlaceObj p && PlaceNames.Find(p.P.Name, out _, out _)), Theme.C(0xC8C8C8));
    }

    void MissionPanel()
    {
        var d = Doc!; var m = d.Mission!; if (m.Kinds.Count > 0 || m.StockSeconds > 0)
        {
            W.Head(L("Rules of the mission")); if (m.Kinds.Count > 0) { var all = m.Kinds.Prepend(-1).ToList(); int i = Math.Max(0, all.IndexOf(m.Kind)); if (W.Combo(L("Kind of mission"), ref i, all.ConvertAll(KindTitle))) SetKind(all[i]); }
            if (m.Kind == Mission.Rescue && m.Gears.Exists(g => g.Kind == ThingKind.Prisoner)) Captive();
            if (m.StockSeconds > 0 && m.Kind is -1 or 5 or 6 or 7) { int s = m.Seconds > 0 ? m.Seconds : m.StockSeconds; if (W.Int(L("Time in seconds"), ref s, 10, 3599)) Edit(L("Time in seconds"), () => { d.Mission = d.Mission! with { Seconds = s }; d.Dirty |= Part.Script; }, "seconds"); W.Hint(L("The clock runs when the kind of mission has one: in time, hold out, no soldiers.")); }
        }
        W.Head(L("Soldiers")); W.Label(L("{0} of {1}", d.All<GuardObj>().Count(), MaxSoldiers), d.All<GuardObj>().Count() > MaxSoldiers ? Theme.Bad : null);
        W.Check(L("Show everybody on his round"), ref View.Play); if (TheCast() is { HasDisc: false }) { W.Hint(L("Weapons, the player and the claymore come from your game disc: add it to see them.")); if (W.Btn(L("Add a disc"))) PickDisc(); }
        if (m.Own) W.Hint(L("The list of soldiers is yours: exactly these stand on the map.")); else { W.Hint(L("The script of the stage chooses its soldiers, some of them at random. RAXA shows one draw. Routes can be moved; to add, take away or arm soldiers make the list your own.")); if (W.Btn(L("Make the list my own"), true, -1, null, m.Kits.Count > 0)) MakeOwn(); }
        if (m.Own)
        {
            if (W.Btn(L("Choose somebody and place him"), true, -1, L("The row below the view has everybody and everything for a mission."), true)) { _lowTab = 3; _low3 = true; }
            W.Int(L("How many"), ref _soldiers, 1, MaxSoldiers); if (W.Btn(L("Suggest start, soldiers and routes"), false, -1, L("Spreads everything over the ground that can be walked on"))) SuggestMission();
        }
        if (m.Gears.Count > 0) { W.Head(L("Cameras, mines, dogs, barrels")); foreach (var g in m.Gears.Where(g => g.Kind != ThingKind.Prisoner)) { int n = d.All<ThingObj>().Count(t => t.Kind == g.Kind), most = Mission.Most(g.Kind); if (W.Btn($"{ThingTitle(g.Kind)}  {n} / {most}##g{g.Kind}", false, -1, g.Kind is ThingKind.Camera or ThingKind.GunCamera ? L("Click on a wall, about 2.5 m up") : L("Click where it goes"), n < most, _tool == Tool.Gear && _gear == g)) { _gear = g; UseTool(Tool.Gear); } } }
        if (m.Kits.Count == 0) W.Hint(L("This stage brings no soldiers. Choose a base stage with soldiers to use them."));
        if (m.Cases.Count > 0)
        {
            W.Head(L("Cases of the script")); W.Hint(L("A stage can serve several missions. Values of the saved game decide which one: choose them to see what the script does then."));
            foreach (var (k, v) in m.Cases.OrderByDescending(c => c.Value.Length).Take(8).OrderBy(c => CaseTitle(c.Key) != L("Difficulty"))) { if (!_allCases && CaseTitle(k) != L("Difficulty")) continue; var all = v.Append(0).Distinct().Order().ToList(); int i = Math.Max(0, all.IndexOf(d.Cases.GetValueOrDefault(k))); if (W.Combo(CaseTitle(k), ref i, all.ConvertAll(x => x.ToString()))) { int val = all[i]; ReadCases(k, val); } }
            W.Check(L("Show every value of the saved game"), ref _allCases, L("With the names they have in the script"));
        }
        W.Head(L("How it works")); W.Hint(L("Player start and truck: choose them in the list and move them. The delivery truck brings the men that the player drags to it. Allies wait in cardboard boxes at the player start, the game sees to that itself. The goal of the mission comes from the script of the base stage: training stages end when every soldier is out, Infinity missions follow their own orders. The script window shows every line."));
    }
    bool _allCases; const int MaxSoldiers = Mission.MaxSoldiers;
    static string CaseTitle(long k) => GclRun.KeyName(k) switch { "game_050" => L("Difficulty"), var n => n };

    /// <summary>Reads the stage again with another value of the saved game. What was changed stays only when nothing depends on it.</summary>
    void ReadCases(long key, int value)
    {
        var d = Doc!; void Go() { var c = new Dictionary<long, int>(d.Cases) { [key] = value }; Edit(L("Cases of the script"), () => { d.Cases = c; Mission.Again(d); }); Sel.Clear(); }
        if (d.Mission!.Own || d.All<ThingObj>().Any(t => (t.Pos - t.From).Length > 1)) Ask(L("Soldiers and things are read from the script again. Your changes to them are lost."), L("Read again"), Go); else Go();
    }

    void SuggestMission()
    {
        var d = Doc!.Freeze(); int n = _soldiers; Run(L("Looking for good places"), t => { d.Begin("x"); SoloMake.Layout(d, n, [], t); return d; }, r => { Edit(L("Suggest a layout"), () => { Doc!.Items = [.. Doc.Items.Where(i => i is not (GuardObj or RouteObj or ThingObj or PlaceObj)), .. r.Items.Where(i => i is GuardObj or RouteObj or ThingObj or PlaceObj)]; Doc.Dirty |= Part.Places | Part.Script; Doc.Renumber(); }); Sel.Clear(); Say(L("{0} soldiers with routes.", n), Grade.Good); }, true);
    }

    /// <summary>Who the prisoner of a rescue mission is, and where.</summary>
    void Captive()
    {
        var d = Doc!; var m = d.Mission!; var who = d.All<ThingObj>().FirstOrDefault(t => t.Kind == ThingKind.Prisoner); var l = Inmate.All.ToList(); int i = l.FindIndex(x => x.Id == m.Captive) + 1;
        if (W.Combo(L("The prisoner is"), ref i, [L("drawn by the game"), .. l.Select(x => x.Title)])) { int id = i == 0 ? -1 : l[i - 1].Id; Edit(L("Prisoner"), () => { d.Mission = d.Mission! with { Captive = id }; d.Dirty |= Part.Script; }); }
        if (who != null) { if (!Sel.Has(who.Id) && W.Btn(L("Show the prisoner"), false, -1, L("Shows it: move it with the arrows."))) { Sel.Set(who.Id); FrameSel(); UseTool(Tool.Move); } }
        else { W.Hint(L("He stands on no place of this map yet.")); if (W.Btn(L("Place the prisoner"), true, -1, L("Click where he waits"), true, _tool == Tool.Gear && _gear?.Kind == ThingKind.Prisoner)) { _gear = m.Gears.Find(g => g.Kind == ThingKind.Prisoner); Go(Step.Spawns); UseTool(Tool.Gear); } }
        if (who == null || !Sel.Has(who.Id) || TheCast() is not { HasDisc: true } cast) return;
        W.Cap(L("Who he is")); const int row = 4; float gap = 4 * Theme.S, w = (W.Width - (row - 1) * gap) / row, h = w * 1.3f, name = 14 * Theme.S; int n = 0; foreach (var x in l)
        {
            if (n++ % row > 0) ImGui.SameLine(0, gap); var p = ImGui.GetCursorScreenPos(); var q = p + new Vector2(w, h); bool hit = ImGui.InvisibleButton("##who" + x.Id, new(w, h)); W.Seen["who:" + x.Id] = (p, q); if (!ImGui.IsItemVisible()) continue; W.Tip(x.Title); bool on = x.Id == m.Captive, hot = ImGui.IsItemHovered(); var dl = ImGui.GetWindowDrawList();
            dl.AddRectFilled(p, q, Theme.X(0x2B3226)); if (cast.Of(x) is { } f) dl.AddImage(Face("who" + x.Id, f, 20, w * 2, (h - name) * 2), p, new(q.X, q.Y - name), new(0, 1), new(1, 0)); dl.AddRectFilled(new(p.X, q.Y - name), q, on ? Theme.U(Theme.Accent) : Theme.X(0x10140C, .85f)); W.Fit(dl, Theme.Small, new(p.X + 2 * Theme.S, q.Y - name), w - 4 * Theme.S, name, Theme.X(0xFFFFFF), W.V(x.Title), .5f); if (on || hot) dl.AddRect(p, q, on ? Theme.U(Theme.Accent) : Theme.X(0xFFFFFF, .8f), 0, ImDrawFlags.None, 2 * Theme.S);
            if (hit) Edit(L("Prisoner"), () => { d.Mission = d.Mission! with { Captive = x.Id }; d.Dirty |= Part.Script; });
        }
    }

    public void SetArm(int n) => _arm = n;
    public void SetKind(int k)
    {
        var d = Doc!; void Go() => Edit(L("Kind of mission"), () => { d.Mission = d.Mission! with { Kind = k }; d.Dirty |= Part.Script; if (k != Mission.Rescue) foreach (var t in d.All<ThingObj>().Where(t => t.Kind == ThingKind.Prisoner).ToList()) Mission.DropGear(d, t); if (!d.Mission.Own) Mission.Again(d); });
        if (!d.Mission!.Own && d.All<ThingObj>().Any(t => (t.Pos - t.From).Length > 1)) Ask(L("Soldiers and things are read from the script again. Your changes to them are lost."), L("Read again"), Go); else Go();
    }

    void PutGear(V3 p, V3 n)
    {
        var d = Doc!; if (_gear is not { } g || !Mission.IsLoot(g.Kind) && g.Kind != ThingKind.Prisoner && !MakeOwn()) return; if (d.All<ThingObj>().Count(t => t.Kind == g.Kind) >= Mission.Most(g.Kind)) { Say(L("The game's own stages have no more of these."), Grade.Warning); return; }
        if (Mission.IsLoot(g.Kind)) { int got = 0; Edit(ThingTitle(g.Kind), () => got = Mission.AddLoot(d, g.Kind, new(Math.Round(p.X), Math.Round(p.Y), Math.Round(p.Z)), [3]).Id); Sel.Set(got); return; }
        bool wall = g.Kind is ThingKind.Camera or ThingKind.GunCamera; if (wall && Math.Abs(n.Y) > .5) { Say(L("Cameras hang on walls: click on a wall."), Grade.Warning); return; } int id = 0; var at = new V3(Math.Round(p.X), Math.Round(p.Y), Math.Round(p.Z)); var look = wall ? (n.Unit + new V3(0, -.4, 0)).Unit : Item.Way(Item.Wrap(Cam.Yaw + 180)); Edit(ThingTitle(g.Kind), () => id = Mission.AddGear(d, g, at + new V3(0, g.OnRoute ? 0 : 50, 0), look).Id); Sel.Set(id);
    }

    /// <summary>A unit with a weapon that the game gives to it.</summary>
    void Dress(GuardObj g, int unit, int weapon) { int game = GameOf(Doc!.Base); var a = Arsenal.Allowed(game, unit); g.Unit = unit; g.Type = Troops.Type(game, unit); g.Weapon = a.Contains(weapon) ? weapon : a[0]; }

    /// <summary>From here on the soldiers are the user's own list; the ones that are seen stay.</summary>
    bool MakeOwn() { var d = Doc!; if (d.Mission is not { Kits.Count: > 0 } m) return false; if (!m.Own) { Edit(L("Make the list my own"), () => d.Mission = m with { Own = true }); Say(L("The list of soldiers is yours now: exactly these stand on the map."), Grade.Info); } return true; }

    void PutSoldier(V3 p)
    {
        var d = Doc!; if (!MakeOwn()) return; if (d.All<GuardObj>().Count() >= MaxSoldiers) { Say(L("The game takes no more than {0} soldiers.", MaxSoldiers), Grade.Warning); return; } int id = 0; var look = Item.Way(Item.Wrap(Cam.Yaw + 180));
        Edit(L("New soldier"), () => { var at = new V3(Math.Round(p.X), Math.Round(p.Y), Math.Round(p.Z)); ColStop S(int act, int move, int time) => new() { Pos = at, Look = at + look * 10000 + new V3(0, 1500, 0), Act = act, Move = move, Time = time, Turn = (short)Math.Round(Math.Atan2(look.X, look.Z) * 32768 / Math.PI) }; var g = SoloMake.AddSoldier(d, d.Mission!.Kits[0], new ColRoute { Stops = [S(0, 0, 0), S(1, 1, 300)] }).g; Dress(g, _unit, _arm); id = g.Id; }); Sel.Set(id);
    }
    /// <summary>Next stop of the chosen route.</summary>
    void PutStop(V3 p)
    {
        var d = Doc!; if (ChosenRoute() is not { } r) { Say(L("Choose a soldier or a route first."), Grade.Warning); return; }
        Edit(L("New stop"), () => { var q = d.Own<RouteObj>(r.Id)!; var at = new V3(Math.Round(p.X), Math.Round(p.Y), Math.Round(p.Z)); var last = q.R.Stops.Count > 0 ? q.R.Stops[^1] : new ColStop { Act = 1, Move = 1, Time = 120 }; var v = at - last.Pos; double l = Math.Max(1, Math.Sqrt(v.X * v.X + v.Z * v.Z)); var w = new V3(v.X / l, 0, v.Z / l); q.R.Stops.Add(last with { Pos = at, Look = at + w * 10000 + new V3(0, 1500, 0), Act = 1, Move = 1, Time = 120, Turn = (short)Math.Round(Math.Atan2(w.X, w.Z) * 32768 / Math.PI) }); q.At = q.R.Stops.Count - 1; });
    }
    RouteObj? ChosenRoute() => Chosen.FirstOrDefault() switch { RouteObj r => r, GuardObj g => Doc!.All<RouteObj>().FirstOrDefault(r => r.R.Name == g.Route), _ => null };

    void GuardInspector(GuardObj g, string key)
    {
        var d = Doc!; var m = d.Mission!; int id = g.Id; if (!m.Own) W.Hint(L("Chosen by the script. Make the list your own to change him.")); else
        {
            int game = GameOf(d.Base); var units = Arsenal.Units(game).Append(g.Unit).Distinct().ToList(); int i = units.IndexOf(g.Unit); if (W.Combo(L("Soldier"), ref i, units.ConvertAll(u => Troops.Name(game, u)), L("What the stage does not have comes from your disc")) && i >= 0) Edit(L("Soldier"), () => Dress(d.Own<GuardObj>(id)!, units[i], g.Weapon));
            var arms = Arsenal.Allowed(game, g.Unit).Append(g.Weapon).Distinct().Order().ToList(); int a = arms.IndexOf(g.Weapon); if (W.Combo(L("Weapon"), ref a, arms.ConvertAll(Arms.Title), L("The weapons that the game gives to this soldier")) && a >= 0) Edit(L("Weapon"), () => d.Own<GuardObj>(id)!.Weapon = arms[a]);
            var rs = d.All<RouteObj>().ToList(); int ri = rs.FindIndex(r => r.R.Name == g.Route); if (W.Combo(L("Route"), ref ri, rs.ConvertAll(r => r.Name)) && ri >= 0) Edit(L("Route"), () => { var q = d.Own<GuardObj>(id)!; q.Route = rs[ri].R.Name; q.Start = 0; Mission.Seat(q, rs[ri].R); });
        }
        if (m.Own) StarPanel(g); if (ChosenRoute() is { } mine) RouteStops(mine, key);
    }
    void RouteInspector(RouteObj r, string key)
    {
        W.Info(L("Soldiers on it"), string.Join(", ", Doc!.All<GuardObj>().Where(g => g.Route == r.R.Name).Select(g => g.Name)) is { Length: > 0 } s ? s : L("nobody at the start")); RouteStops(r, key);
    }
    void RouteStops(RouteObj r, string key)
    {
        var d = Doc!; int id = r.Id; W.Head(L("Stops of the route")); if (W.Btn(L("New stop: click on the ground"), true, -1, null, true, _tool == Tool.Stop)) UseTool(Tool.Stop);
        for (int i = 0; i < r.R.Stops.Count; i++) { var s = r.R.Stops[i]; if (W.Line("stop" + i, $"{i + 1}.  {s.Pos.X / 1000:0.0}  {s.Pos.Y / 1000:0.0}  {s.Pos.Z / 1000:0.0}", r.At == i && Sel.Has(id), s.Time > 0 ? $"{s.Time / 60.0:0.#} s" : null, false, null, 0, 23, 0, null, true, true)) { r.At = r.At == i && Sel.Has(id) ? -1 : i; Sel.Set(id); Sel.Rev++; } if (i > 40) break; }
        if (r.At < 0 || r.At >= r.R.Stops.Count) { W.Hint(L("Choose a stop to move it alone or to set what he does there.")); return; }
        int at = r.At; var q0 = r.R.Stops[at]; void E(string what, Func<ColStop, ColStop> f, string k) => Edit(what, () => { var q = d.Own<RouteObj>(id)!; q.R.Stops[at] = f(q.R.Stops[at]); }, key + k + at); W.Head(L("Stop {0}", at + 1)); double t = q0.Time / 60.0; if (W.Num(L("He stays"), ref t, 0, 500, .1f, "%.1f s")) E(L("He stays"), s => s with { Time = (int)Math.Round(t * 60) }, "t");
        double turn = Item.Wrap(q0.Turn / 65536.0 * 360); if (W.Num(L("He looks to"), ref turn, 0, 360, .5f, "%.0f °")) E(L("Turn"), s => s with { Turn = (short)Math.Round(turn / 360 * 65536), Look = s.Pos + Item.Way(turn) * 10000 + new V3(0, 1500, 0) }, "y"); int act = q0.Act, mv = q0.Move; if (W.Int(L("What he does"), ref act, 0, 30)) E(L("What he does"), s => s with { Act = act }, "a"); if (W.Int(L("How he goes there"), ref mv, 0, 15)) E(L("How he goes there"), s => s with { Move = mv }, "m"); W.Hint(L("Numbers as in the stock stages: most stops have 1 and 1, the first one 0 and 0; 2 with 3 comes next."));
        if (W.Btn(L("Take this stop away"), false, -1, null, r.R.Stops.Count > 1)) { Edit(L("Take this stop away"), () => { var q = d.Own<RouteObj>(id)!; q.R.Stops.RemoveAt(at); q.At = -1; }); }
    }
    void ThingInspector(ThingObj t)
    {
        W.Info(L("Kind"), ThingTitle(t.Kind)); if (t.Seat != 0)
        {
            W.Hint(t.Kind switch { ThingKind.Goal => L("The mission ends or goes on when the player gets here. The Infinity stages use up to six goals: the way of the mission decides which of them show."), ThingKind.GunCamera => L("It shoots at whoever it sees. It turns from side to side round the way it looks."), ThingKind.Camera => L("It calls the soldiers when it sees the player."), ThingKind.Dog => L("It walks its route, hears and smells further than a soldier."), ThingKind.Prisoner => L("He waits here until a player frees him. Then he joins the team."), ThingKind.Barrel => L("It blows up when it is shot or when something explodes beside it, and sets the place on fire. Players can walk through it."), _ => L("It goes off when somebody comes near. It can be taken up lying down.") }); if (Mission.IsGear(t.Kind) && Doc!.Mission is { Own: false }) W.Hint(L("Placed by the script: it can be moved. Make the list your own to add or take away.")); if (t.OnRoute && t.Kind is not (ThingKind.Dog or ThingKind.Prisoner) && Doc!.All<RouteObj>().FirstOrDefault(r => r.R.Name == t.Seat) is { R.Stops.Count: > 0 } ro) { var v = (ro.R.Stops[0].Look - ro.R.Stops[0].Pos).Unit; double tilt = Math.Asin(Math.Clamp(-v.Y, -1, 1)) * 180 / Math.PI; int rid = ro.Id; if (W.Num(L("Looks down by"), ref tilt, -30, 80, .5f, "%.0f °")) Edit(L("Looks down by"), () => { var q = Doc!.Own<RouteObj>(rid)!; var s = q.R.Stops[0]; var f = Item.Way(Math.Atan2(v.X, v.Z) * 180 / Math.PI); double c = Math.Cos(tilt * Math.PI / 180); q.R.Stops[0] = s with { Look = s.Pos + new V3(f.X * c, -Math.Sin(tilt * Math.PI / 180), f.Z * c) * 10000 }; }, "tilt" + rid); } return;
        }
        if (t.Kind == ThingKind.Prisoner) { Captive(); if (W.Btn(L("Take him away"), false, -1)) { Edit(L("Take him away"), () => Mission.DropGear(Doc!, t)); Sel.Clear(); } return; }
        if (t.Kind == ThingKind.Boss) { BossPanel(t); return; }
        if (Mission.IsLoot(t.Kind)) { LootPanel(t); return; }
        if (t.Info.Length > 0) W.Info(t.Kind == ThingKind.Pickup ? L("Item number and count") : L("Model"), t.Info); W.Hint(t.Free ? L("Its place stands as numbers in the script: move it like anything else.") : L("The script takes its place from a named place or from another file, so it cannot be moved here."));
        if (Doc!.Mission is { } m && W.Btn(L("Take it out of the script"), false, -1)) { Edit(L("Take it out of the script"), () => { Doc.Mission = m with { Gone = [.. m.Gone, .. t.Runs] }; Doc.Remove(t.Id); }); Sel.Clear(); }
    }

    // ---------------------------------------------------------------- marks in the view
    void SoloMarks(Lines l)
    {
        if (Doc == null || Doc.Mission == null && !Doc.All<ThingObj>().Any() || !View.Places && Step != Step.Spawns) return; uint red = Lines.Rgba(Scene3D.Red), hot = Lines.Rgba(1, .55f, .2f), dim = Lines.Rgba(Scene3D.Red.X, Scene3D.Red.Y, Scene3D.Red.Z, .55f), grey = Lines.Rgba(.85f, .85f, .85f, .9f); var guards = Doc.All<GuardObj>().ToList(); var dogs = Doc.All<ThingObj>().Where(t => t.Kind == ThingKind.Dog && !t.Hidden).ToList(); var mine = ChosenRoute(); var up = Vector3.UnitY; var rounds = Doc.All<ThingObj>().Where(t => t.Round != 0).Select(t => t.Round).ToHashSet(); FieldMarks(l);
        foreach (var r in Doc.All<RouteObj>())
        {
            bool on = r == mine; bool used = guards.Exists(g => g.Route == r.R.Name && !g.Hidden) || dogs.Exists(g => g.Seat == r.R.Name) || rounds.Contains(r.R.Name); if (!on && !used) continue; uint c = on ? hot : dim; var s = r.R.Stops; float w = on ? 3 : 1.8f;
            // the way with its direction, back to the first stop at the end
            for (int i = 0; i < s.Count && s.Count > 1; i++) { var a = s[i].Pos.F + up * 60; var b = s[(i + 1) % s.Count].Pos.F + up * 60; float n = Vector3.Distance(a, b); if (n < 50) continue; var d = (b - a) / n; l.Line(a, b, i + 1 < s.Count || s.Count == 2 ? c : on ? Lines.Rgba(1, .55f, .2f, .6f) : Lines.Rgba(Scene3D.Red.X, Scene3D.Red.Y, Scene3D.Red.Z, .3f), w); var side = Vector3.Normalize(Vector3.Cross(d, up)); for (float at = Math.Min(n / 2, 1500); at < n; at += 3000) { var q = a + d * at; l.Line(q, q - d * 220 + side * 130, c, w); l.Line(q, q - d * 220 - side * 130, c, w); } }
            for (int i = 0; i < s.Count; i++) { if (i == 0 && s.Count > 1 && s[1].Pos == s[0].Pos) continue; var p = s[i].Pos.F + up * 60; bool at = r.At == i && Sel.Has(r.Id); l.Circle(p, Vector3.UnitX, Vector3.UnitZ, at ? 330 : on ? 200 : 110, c, at ? 4 : w, 16); var v = (s[i].Look - s[i].Pos).F with { Y = 0 }; if (v.LengthSquared() > 1) { v = Vector3.Normalize(v); l.Line(p, p + v * (on ? 700 : 380), c, w); if (on && s[i].Time > 0) { var t = new Vector3(v.Z, 0, -v.X); l.Tri(p, p + v * 700 - t * 280, p + v * 700 + t * 280, Lines.Rgba(1, .55f, .2f, .3f)); } } }
        }
        foreach (var g in guards)
        {
            if (g.Hidden) continue; bool on = Sel.Has(g.Id), real = _shown.TryGetValue(g.Id, out var now); uint c = on ? hot : red; float w = on ? 3.5f : 2.2f; var b = (real ? now.at : g.At).F; var f = Item.Way(real ? now.way : g.Way).F; var s = new Vector3(f.Z, 0, -f.X); l.Circle(b + up * 30, Vector3.UnitX, Vector3.UnitZ, 350, c, w, 20); if (!real) { l.Circle(b + up * 1700, Vector3.UnitX, Vector3.UnitZ, 180, c, w, 14); for (int k = 0; k < 4; k++) { var q = new Vector3(MathF.Cos(k * MathF.PI / 2), 0, MathF.Sin(k * MathF.PI / 2)); l.Line(b + q * 350 + up * 30, b + q * 180 + up * 1700, c, w * .7f); } }
            if (real) { var n = b + up * 30 + f * 350; l.Line(n, n + f * 350, c, w); l.Line(n + f * 350, n + f * 200 + s * 110, c, w); l.Line(n + f * 350, n + f * 200 - s * 110, c, w); } if (real && !on) continue;
            var e = b + up * 1600; l.Tri(e, e + f * 3500 - s * 1400, e + f * 3500 + s * 1400, on ? Lines.Rgba(1, .55f, .2f, .16f) : Lines.Rgba(Scene3D.Red.X, Scene3D.Red.Y, Scene3D.Red.Z, .14f)); l.Loop([e, e + f * 3500 - s * 1400, e + f * 3500 + s * 1400], c, w * .5f);
        }
        foreach (var t in Doc.All<ThingObj>())
        {
            if (t.Hidden) continue; bool on = Sel.Has(t.Id), real = _shown.TryGetValue(t.Id, out var now); var (h, col) = t.Kind switch { ThingKind.Start => (new Vector3(350, 900, 350), Lines.Rgba(Scene3D.Neutral)), ThingKind.Truck => (new Vector3(1300, 1400, 3400), Lines.Rgba(Scene3D.Blue)), ThingKind.Pickup or ThingKind.Loot or ThingKind.Kerotan => (new Vector3(250, 250, 250), Lines.Rgba(Scene3D.Rung)), ThingKind.Goal => (new Vector3(1000, 1000, 1000), Lines.Rgba(Scene3D.Neutral)), ThingKind.Mine or ThingKind.Claymore => (new Vector3(200, 100, 200), red), ThingKind.Camera or ThingKind.GunCamera => (new Vector3(150, 120, 300), red), ThingKind.Dog => (new Vector3(200, 450, 600), red), ThingKind.Boss => (new Vector3(500, 1000, 500), red), ThingKind.Prisoner => (new Vector3(300, 900, 300), Lines.Rgba(Scene3D.Blue)), _ => (new Vector3(400, 600, 400), grey) }; uint c = on ? hot : col; float w = on ? 3 : 1.8f; var p = (real ? now.at : t.Pos).F; var f = Item.Way(real ? now.way : t.Way).F; var s = new Vector3(f.Z, 0, -f.X);
            if (!real) l.Box(t.Pos.F + up * h.Y, h, (float)t.Way, c, 0, w); else if (t.Kind is ThingKind.Start or ThingKind.Dog or ThingKind.Boss or ThingKind.Claymore or ThingKind.Prisoner) l.Circle(p + up * 30, Vector3.UnitX, Vector3.UnitZ, h.Z + 60, c, w, 20); else if (on) l.Box(FigureOf(t) is { } fig && fig.Faces.Bounds() is var bb ? p + Vector3.Transform(bb.Center.F, Quaternion.CreateFromAxisAngle(up, (float)(t.Way * Math.PI / 180))) : p, fig2(t), (float)t.Way, c, 0, w);
            if (t.Kind is ThingKind.Camera or ThingKind.GunCamera && t.Left + t.Right > 0) { Sweep(l, t, c, on); continue; }
            if (t.Turns || t.Kind == ThingKind.Boss) { var n = p + up * 60 + f * (real ? h.Z + 60 : 0); float len = real ? 700 : h.Z + 700; l.Line(n, n + f * len, c, w + .5f); l.Line(n + f * len, n + f * (len - 220) + s * 150, c, w); l.Line(n + f * len, n + f * (len - 220) - s * 150, c, w); }
        }
        Vector3 fig2(ThingObj t) => FigureOf(t) is { } q ? (q.Faces.Bounds().Size / 2).F : new(300);
    }

    /// <summary>How far a camera turns: from its left end to its right end, as the script has it.</summary>
    void Sweep(Lines l, ThingObj t, uint c, bool on)
    {
        double tilt = 0; if (Doc!.All<RouteObj>().FirstOrDefault(r => r.R.Name == t.Seat) is { R.Stops.Count: > 0 } r) { var v = r.R.Stops[0].Look - r.R.Stops[0].Pos; tilt = Math.Atan2(v.Y, Math.Sqrt(v.X * v.X + v.Z * v.Z)); }
        const float R = 2600; Vector3 At(double way) => t.Pos.F + (Item.Way(way).F * (float)Math.Cos(tilt) + Vector3.UnitY * (float)Math.Sin(tilt)) * R; var o = t.Pos.F; double a = t.Way - t.Right, b = t.Way + t.Left; var last = At(a); uint fill = on ? Lines.Rgba(1, .55f, .2f, .22f) : Lines.Rgba(Scene3D.Red.X, Scene3D.Red.Y, Scene3D.Red.Z, .13f); int n = Math.Max(4, (int)((b - a) / 8));
        l.Line(o, last, c, on ? 2.5f : 1.4f); for (int i = 1; i <= n; i++) { var q = At(a + (b - a) * i / n); l.Tri(o, last, q, fill); l.Line(last, q, c, on ? 2.5f : 1.4f); last = q; } l.Line(o, last, c, on ? 2.5f : 1.4f); if (_shown.TryGetValue(t.Id, out var now)) l.Line(o, At(now.way), c, on ? 4 : 2.6f);
    }

    /// <summary>Numbers and waiting times at the stops of the chosen route.</summary>
    void StopLabels(ImDrawListPtr dl)
    {
        if (Doc?.Mission == null || ChosenRoute() is not { } r) return; for (int i = 0; i < r.R.Stops.Count && i < 60; i++)
        {
            var s = r.R.Stops[i]; if (i == 0 && r.R.Stops.Count > 1 && r.R.Stops[1].Pos == s.Pos || Cam.Screen(s.Pos.F + Vector3.UnitY * 300) is not { } q || q.X < 0 || q.Y < 0 || q.X > _vs.X || q.Y > _vs.Y) continue; int same = r.R.Stops.Take(i).Count(x => (x.Pos - s.Pos).Length < 50); if (same > 0 && i > 1) q.Y -= 18 * Theme.S * same;
            var t = (r.R.Stops.Count > 1 && r.R.Stops[1].Pos == r.R.Stops[0].Pos ? i : i + 1) + (s.Time > 0 ? $"   {s.Time / 60.0:0.#} s" : ""); var ts = ImGui.CalcTextSize(t); var at = _vp + q - new Vector2(ts.X / 2, ts.Y); dl.AddRectFilled(at - new Vector2(6, 2), at + ts + new Vector2(6, 2), Theme.U(Theme.Accent, .92f), 3); dl.AddText(at, 0xFFFFFFFF, t);
        }
    }
}
