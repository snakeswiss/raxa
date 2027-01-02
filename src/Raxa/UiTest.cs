// SPDX-License-Identifier: GPL-2.0-or-later
using System.Globalization;
using System.Numerics;
using ImGuiNET;
using OpenTK.Graphics.OpenGL4;
using OpenTK.Windowing.Desktop;
using Raxa.Core.Exchange;
using Raxa.Core.Scene;
using Raxa.Ui;

namespace Raxa;

/// <summary>Plays a list of actions and takes pictures: for the tests and for the pictures of the manual.</summary>
sealed class UiTest(string[] lines)
{
    readonly Queue<string> _q = new(lines.Select(l => l.Trim()).Where(l => l.Length > 0 && l[0] != '#')); int _wait; Vector2 _m = new(-100, -100); readonly Queue<Action<ImGuiIOPtr>> _acts = new(); string? _shot; public bool Failed; public readonly List<string> Report = [];

    // ---- films: every frame goes to ffmpeg, the mouse glides, the camera flies
    System.Diagnostics.Process? _film; int _frame; string _caps = ""; public float Dt => _film == null ? 1 / 30f : 1 / 25f; (Vector3 f, float d, float y, float p) _from, _to; int _fly, _flown; readonly List<string> _said = [];
    static float Ease(float t) => t * t * (3 - 2 * t);
    void Film(string file) { var i = new System.Diagnostics.ProcessStartInfo("ffmpeg") { RedirectStandardInput = true, UseShellExecute = false }; foreach (var x in $"-y -loglevel error -f rawvideo -pix_fmt rgba -s SIZE -r 25 -i - -vf vflip -c:v libx264 -preset veryfast -crf 16 -pix_fmt yuv420p".Split(' ')) i.ArgumentList.Add(x); i.ArgumentList.Add(file); _filmInfo = i; _caps = file + ".txt"; _frame = 0; _said.Clear(); }
    System.Diagnostics.ProcessStartInfo? _filmInfo;
    void Cut() { if (_film == null) return; _film.StandardInput.Close(); _film.WaitForExit(); _film = null; File.WriteAllLines(_caps, _said); }
    unsafe void Grab(NativeWindow w)
    {
        var s = w.FramebufferSize; if (_filmInfo != null) { for (int i = 0; i < _filmInfo.ArgumentList.Count; i++) if (_filmInfo.ArgumentList[i] == "SIZE") _filmInfo.ArgumentList[i] = $"{s.X}x{s.Y}"; _film = System.Diagnostics.Process.Start(_filmInfo); _filmInfo = null; ImGui.GetIO().MouseDrawCursor = true; }
        if (_film == null) return; var b = new byte[4 * s.X * s.Y]; GL.PixelStore(PixelStoreParameter.PackAlignment, 1); GL.ReadBuffer(ReadBufferMode.Back); GL.ReadPixels(0, 0, s.X, s.Y, PixelFormat.Rgba, PixelType.UnsignedByte, b); _film.StandardInput.BaseStream.Write(b); _frame++;
    }
    void Glide(Vector2 p)
    {
        if (_film == null && _filmInfo == null) { _acts.Enqueue(i => i.AddMousePosEvent(p.X, p.Y)); return; } var a = _m.X < 0 ? p - new Vector2(200, 120) : _m; int n = (int)Math.Clamp(Vector2.Distance(a, p) / 55, 3, 16); for (int k = 1; k <= n; k++) { var q = Vector2.Lerp(a, p, Ease(k / (float)n)); _acts.Enqueue(i => i.AddMousePosEvent(q.X, q.Y)); } _m = p; for (int k = 0; k < 2; k++) _acts.Enqueue(_ => { });
    }

    public void Before(App a, ImGuiLayer g)
    {
        g.Fake = true; var io = ImGui.GetIO(); if (_fly > 0) { float t = Ease(++_flown / (float)_fly); a.Cam.Focus = Vector3.Lerp(_from.f, _to.f, t); a.Cam.Dist = _from.d + (_to.d - _from.d) * t; a.Cam.Yaw = _from.y + (_to.y - _from.y) * t; a.Cam.Pitch = _from.p + (_to.p - _from.p) * t; if (_flown >= _fly) _fly = 0; return; } if (_acts.TryDequeue(out var act)) { act(io); return; } if (_shot != null) return; if (_wait > 0) { _wait--; return; } if (a.Working) return; if (!_q.TryDequeue(out var l)) return; int s = l.IndexOf(' '); var c = s < 0 ? l : l[..s]; var r = s < 0 ? "" : l[(s + 1)..].Trim(); float F(string x) => float.Parse(x, CultureInfo.InvariantCulture);
        try
        {
            switch (c)
            {
                case "open": a.OpenAny(r); break; case "drop": a.Dropped([.. r.Split('|')]); break; case "lang": a.SetLang(r); break; case "wait": _wait = int.Parse(r); break; case "step": a.Go((Step)(int.Parse(r) - 1)); break; case "shot": _shot = r; break; case "click": Click(At(r)); break; case "double": Click(At(r)); Click(At(r)); break; case "hover": { var p = At(r); _acts.Enqueue(io => io.AddMousePosEvent(p.X, p.Y)); break; }
                case "at": { var p = r.Split(' '); var v = W.Seen["view"]; Click(v.a + (v.b - v.a) * new Vector2(F(p[0]), F(p[1]))); break; } case "drag": { var p = r.Split(' ').Select(F).ToArray(); var v = W.Seen["view"]; var x = v.a + (v.b - v.a) * new Vector2(p[0], p[1]); var y = v.a + (v.b - v.a) * new Vector2(p[2], p[3]); _acts.Enqueue(i => i.AddMousePosEvent(x.X, x.Y)); _acts.Enqueue(_ => { }); _acts.Enqueue(i => i.AddMouseButtonEvent(0, true)); for (int k = 1; k <= 8; k++) { var q = Vector2.Lerp(x, y, k / 8f); _acts.Enqueue(i => i.AddMousePosEvent(q.X, q.Y)); } _acts.Enqueue(i => i.AddMouseButtonEvent(0, false)); break; }
                case "key": Key(r, 1); break; case "hold": { var p = r.Split(' '); Key(p[0], int.Parse(p[1])); break; } case "type": _acts.Enqueue(i => i.AddInputCharactersUTF8(r)); break; case "call": Call(a, r); break; case "cam": { var p = r.Split(' ').Select(F).ToArray(); a.Cam.Focus = new(p[0], p[1], p[2]); a.Cam.Dist = p[3]; a.Cam.Yaw = p[4]; a.Cam.Pitch = p[5]; break; }
                case "rec": Film(r); break; case "cut": Cut(); break; case "cap": _said.Add($"{_frame}\t{r}"); break;
                case "fly": { var p = r.Split(' ').Select(F).ToArray(); _from = (a.Cam.Focus, a.Cam.Dist, a.Cam.Yaw, a.Cam.Pitch); _to = (new(p[0], p[1], p[2]), p[3], p[4], p[5]); _fly = (int)p[6]; _flown = 0; break; }
                case "go": Click(World(r)); break; case "over": Glide(World(r)); break; case "scroll": { var p = r.Split(' '); var v = W.Seen[p[0]]; Glide((v.a + v.b) / 2); _acts.Enqueue(i => i.AddMouseWheelEvent(0, F(p[1]))); break; }
                case "pull": { var p = r.Split(' ', 2); var x = At(p[0]); var y = World(p[1]); Glide(x); _acts.Enqueue(i => i.AddMouseButtonEvent(0, true)); int n = 22; for (int k = 1; k <= n; k++) { var q = Vector2.Lerp(x, y, Ease(k / (float)n)); _acts.Enqueue(i => i.AddMousePosEvent(q.X, q.Y)); } for (int k = 0; k < 6; k++) _acts.Enqueue(_ => { }); _acts.Enqueue(i => i.AddMouseButtonEvent(0, false)); _acts.Enqueue(_ => { }); _m = y; break; }
                case "expect": { bool ok = Expect(a, r, out var got); Report.Add($"{(ok ? "ok  " : "FAIL")} {r}{(ok ? "" : "  got " + got)}"); Failed |= !ok; break; } case "say": Report.Add(r); break; default: throw new ArgumentException("unknown action " + c);
            }
        }
        catch (Exception e) when (e is KeyNotFoundException or ArgumentException or FormatException or InvalidOperationException) { Report.Add($"FAIL {l}: {e.Message}"); Failed = true; }
        Vector2 At(string n) { if (n.EndsWith("*")) { var k = W.Seen.Keys.FirstOrDefault(q => q.StartsWith(n[..^1])); if (k != null) n = k; } if (!W.Seen.TryGetValue(n, out var b) && !W.Seen.TryGetValue(App.L(n), out b)) throw new KeyNotFoundException("not on the screen: " + n + "  (" + string.Join(", ", W.Seen.Keys.Take(60)) + ")"); return (b.a + b.b) / 2; }
        Vector2 World(string x) { var p = x.Split(' ').Select(F).ToArray(); var v = W.Seen["view"]; return a.Cam.Screen(new(p[0], p[1], p[2])) is { } q && q.X > 0 && q.Y > 0 && q.X < v.b.X - v.a.X && q.Y < v.b.Y - v.a.Y ? v.a + q : throw new ArgumentException("this point is not in the view"); }
        void Click(Vector2 p) { Glide(p); _acts.Enqueue(_ => { }); _acts.Enqueue(i => i.AddMouseButtonEvent(0, true)); _acts.Enqueue(i => i.AddMouseButtonEvent(0, false)); _acts.Enqueue(_ => { }); }
        void Key(string k, int n) { var parts = k.Split('+'); var key = Enum.Parse<ImGuiKey>(parts[^1]); bool ctrl = parts.Contains("Ctrl"), shift = parts.Contains("Shift"); _acts.Enqueue(i => { if (ctrl) i.AddKeyEvent(ImGuiKey.ModCtrl, true); if (shift) i.AddKeyEvent(ImGuiKey.ModShift, true); i.AddKeyEvent(key, true); }); for (int j = 0; j < n; j++) _acts.Enqueue(_ => { }); _acts.Enqueue(i => { i.AddKeyEvent(key, false); if (ctrl) i.AddKeyEvent(ImGuiKey.ModCtrl, false); if (shift) i.AddKeyEvent(ImGuiKey.ModShift, false); }); _acts.Enqueue(_ => { }); }
    }

    static void Shape(App a, string r)
    {
        // KIND W H D [T N TILE] [picture name]
        var p = r.Split(' '); float F(int i) => float.Parse(p[i], CultureInfo.InvariantCulture); var s = ShapeSpec.Default(Enum.Parse<ShapeKind>(p[0])) with { W = F(1), H = F(2), D = F(3) }; if (p.Length > 4) s = s with { T = F(4) }; if (p.Length > 5) s = s with { N = (int)F(5) }; if (p.Length > 6) s = s with { Tile = F(6) }; a.Shape = s; if (p.Length > 7) a.UsePicture(p[7]); a.UseTool(Tool.Shape);
    }

    static void Call(App a, string r)
    {
        var p = r.Split(' ', 2); var x = p.Length > 1 ? p[1] : ""; switch (p[0]) { case "new": a.NewDialog(); break; case "settings": a.OpenSettings(); break; case "trygame": a.TryGame(); break; case "walk": a.StartWalk(); break; case "collision": a.MakeCollision(); break; case "catches": a.FindCatches(); break; case "addfinds": a.AddFinds(); break; case "corners": a.FindCorners(); break; case "places": a.SuggestPlaces(); break; case "check": a.CheckMap(); break; case "solo": a.SoloDialog(); break; case "solobase": a.SoloBase(x); break; case "arm": a.SetArm(int.Parse(x)); break; case "kind": a.SetKind(int.Parse(x)); break; case "minimap": a.DrawMiniMap(); break; case "commands": a.Edit(App.L("Own commands"), () => a.Doc!.Fx = a.Doc.Fx with { Commands = File.ReadAllText(x) }); break; case "gear": { var q = x.Split(" "); a.Edit(App.L("Thing"), () => { var g = a.Doc!.Mission!.Gears.First(g => g.Kind.ToString() == q[0]); a.Sel.Set(Mission.AddGear(a.Doc!, g, new(double.Parse(q[1], CultureInfo.InvariantCulture), double.Parse(q[2], CultureInfo.InvariantCulture), double.Parse(q[3], CultureInfo.InvariantCulture)), new(0, 0, 1)).Id); }); break; } case "deadly": a.Edit(App.L("Water"), () => Water.SetDeadly(a.Doc!, (ZoneObj)a.Doc!.Find(a.Sel.One)!, double.Parse(x, CultureInfo.InvariantCulture))); break; case "ring": { var q = x.Split(' ').Select(v => double.Parse(v, CultureInfo.InvariantCulture)).ToArray(); a.Edit(App.L("Move"), () => { foreach (var o in a.Doc!.All<PlaceObj>().ToList()) if (PlaceNames.Find(o.P.Name, out int li, out int k) && PlaceNames.Lists[li].list == "DM") { var w = a.Doc.Own<PlaceObj>(o.Id)!; double t = k * Math.PI / 6; w.P.Pos = new(q[0] + q[3] * Math.Sin(t), q[1], q[2] + q[3] * Math.Cos(t)); w.Yaw = Item.Wrap(k * 30 + 180); } }); break; }
            case "heads": a.Heads(x); break; case "skyfor": a.SkyFor(x == "night"); break;
            case "barrel": { var q = x.Split(' ').Select(z => double.Parse(z, CultureInfo.InvariantCulture)).ToArray(); a.AddBarrel(new(q[0], q[1], q[2])); break; }
            case "fall": a.Edit(App.L("Weather"), () => { var f = a.Doc!.Fx; a.Doc.Fx = f with { Weather = new() { Kind = Enum.Parse<Fall>(x), Opacity = 150 }, WeatherNew = true, Breath = new(), BreathNew = true }; a.Doc.Dirty |= Part.Script; }); break;
            case "water": a.AddWater(x == "sea"); break; case "level": a.Edit(App.L("Water level"), () => Water.SetLevel(a.Doc!.Own<ZoneObj>(a.Sel.One)!, double.Parse(x, CultureInfo.InvariantCulture))); break; case "drop": a.Edit(App.L("Delete"), () => { foreach (var t in a.Doc!.All<ThingObj>().Where(t => t.Kind.ToString() == x).ToList()) Mission.DropGear(a.Doc!, t); }); break; case "export": a.ExportDialog(); break; case "savemodel": a.SaveModel(x); break; case "project": a.Doc!.Path = x; a.SaveProject(false); break; case "picture": a.AddPicture(x); break; case "auto": a.AutoEverything(); break; case "music": { var q = x.Split(' ', 2); a.OpenMusic(q[1], Enum.Parse<Tune>(q[0])); break; } case "base": a.SetBase(x); break; case "import": { var q = x.Split(' ', 2); a.ImportFrom(q[0], q.Length > 1 ? q[1] : null); } break; case "undo": a.Undo(); break; case "redo": a.Redo(); break; case "select": a.Sel.Set(a.Doc!.Items.First(i => i.Name == x).Id); break; case "selectfirst": a.Sel.Set(a.Doc!.Items.First(i => i.GetType().Name == x && !i.Hidden).Id); break; case "none": a.Sel.Clear(); break; case "frame": a.FrameSel(); break; case "shade": a.View.Shade = Enum.Parse<Render.Shade>(x); break; case "exportto": a.ExportTo(x); break; case "sky": a.MakeSky(PictureFile.Read(x), "test"); break; case "shape": Shape(a, x); break; case "turn": a.TurnSel(double.Parse(x, CultureInfo.InvariantCulture)); break; case "zonesize": { var q = x.Split(' ').Select(t => double.Parse(t, CultureInfo.InvariantCulture)).ToArray(); a.Edit(App.L("Zone"), () => { foreach (var id in a.Sel.Ids.ToList()) if (a.Doc!.Own<ZoneObj>(id) is { } z) z.Z.Half = new(q[0] / 2, q[1] / 2, q[2] / 2); }); break; } case "move": { var q = x.Split(' ').Select(t => double.Parse(t, CultureInfo.InvariantCulture)).ToArray(); a.Edit(App.L("Move"), () => { foreach (var id in a.Sel.Ids.ToList()) a.Doc!.Own<Item>(id)?.Move(new(q[0], q[1], q[2])); }); break; } case "tool": a.UseTool(Enum.Parse<Tool>(x)); break; case "usepic": a.UsePicture(x); break; case "zone": a.ZoneType = Array.FindIndex(ZoneKind.Known, z => z.key == x); a.UseTool(Tool.Zone); break; case "saved": a.Doc!.SavedRev = a.Doc.Rev; break; default: throw new ArgumentException("unknown call " + p[0]); }
    }

    static bool Expect(App a, string r, out string got)
    {
        var p = r.Split(' '); double v = p[0] switch { "faces" => a.Doc!.All<MeshObj>().Where(m => m.Role == Role.Level).Sum(m => m.Mesh.Count), "colfaces" => a.Doc!.All<ColObj>().Sum(c => c.Faces.Count), "items" => a.Doc!.Items.Count, "zones" => a.Doc!.All<ZoneObj>().Count(), "catches" => a.Doc!.All<CatchObj>().Count(), "ladders" => a.Doc!.All<LadderObj>().Count(), "corners" => a.Doc!.All<CornerObj>().Count(), "lamps" => a.Doc!.All<LightObj>().Count(), "models" => a.Doc!.All<MeshObj>().Count(), "pictures" => a.Doc!.Textures.Count, "music" => a.Doc!.Music.Count, "chosen" => a.Sel.Ids.Count, "chosenfaces" => a.Sel.Faces.Count, "errors" => a.Log.Count(l => l.g == Grade.Error), "missing" => Loc.Missing.Count, "walking" => a.Walking ? 1 : 0, "dirty" => (int)a.Doc!.Dirty, "file" => File.Exists(p[^1]) ? 1 : 0, _ => throw new ArgumentException("unknown value " + p[0]) };
        got = v.ToString(CultureInfo.InvariantCulture) + (p[0] == "missing" ? " " + string.Join(" | ", Loc.Missing.Take(5)) : p[0] == "errors" ? " " + a.Log.LastOrDefault(l => l.g == Grade.Error).t : ""); double w = double.Parse(p[2], CultureInfo.InvariantCulture); return p[1] switch { "=" => v == w, ">" => v > w, "<" => v < w, _ => throw new ArgumentException("unknown sign") };
    }

    /// <summary>True when the list is at its end.</summary>
    public bool After(App a, NativeWindow w)
    {
        Grab(w); if (_q.Count == 0 && _acts.Count == 0 && _wait == 0 && _fly == 0 && !a.Working && _shot == null) Cut(); if (_fly > 0) return false;
        if (_shot != null && !a.Working) { if (a.Scene.Busy) return false; if (++_hold < 4) return false; _hold = 0; var s = w.FramebufferSize; var b = new byte[4 * s.X * s.Y]; GL.PixelStore(PixelStoreParameter.PackAlignment, 1); GL.ReadBuffer(ReadBufferMode.Back); GL.ReadPixels(0, 0, s.X, s.Y, PixelFormat.Rgba, PixelType.UnsignedByte, b); var o = new byte[b.Length]; for (int y = 0; y < s.Y; y++) System.Buffer.BlockCopy(b, 4 * s.X * (s.Y - 1 - y), o, 4 * s.X * y, 4 * s.X); for (int i = 3; i < o.Length; i += 4) o[i] = 255; File.WriteAllBytes(_shot, PictureFile.Png(new Picture(s.X, s.Y, o))); _shot = null; } return _q.Count == 0 && _acts.Count == 0 && _wait == 0 && !a.Working && _shot == null;
    }
    int _hold;
}
