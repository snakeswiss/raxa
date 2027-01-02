// SPDX-License-Identifier: GPL-2.0-or-later
using System.Numerics;
using ImGuiNET;
using Raxa.Core;
using Raxa.Core.Formats;
using Raxa.Core.Scene;
using Raxa.Render;
using Raxa.Ui;

namespace Raxa;

/// <summary>Day or night: the skies of the game from the user's disc.</summary>
sealed partial class App
{
    readonly Dictionary<int, List<GameSky>> _skies = []; readonly Dictionary<string, (MapDoc d, Camera c, Target t, int left)> _skyPics = []; Scene3D? _skyScene; bool _skyDrawn; bool _skyLight = true, _skyHills = true;

    void WithSkies(Action<List<GameSky>> then)
    {
        int game = GameOf(Doc!.Base); if (_skies.TryGetValue(game, out var l)) { then(l); return; } var disc = Discs(game).FirstOrDefault(); if (disc == null) { PickDisc(); return; } var path = disc.Path;
        Run(L("Reading the skies from your disc"), t => { using var x = new Disc(path); return SkyBank.Read(x, t); }, r => { _skies[game] = r; then(r); }, true);
    }

    public void PutSky(GameSky s) { int id = 0; Edit(s.Night ? L("Night sky") : L("Day sky"), () => id = SkyBank.Put(Doc!, s, _skyLight, _skyHills)?.Id ?? 0); if (id != 0) Say(s.Night ? L("Night: the sky of {0}.", s.Stage) : L("Day: the sky of {0}.", s.Stage), Grade.Good); }
    /// <summary>The first sky of the game for the day or for the night.</summary>
    public void SkyFor(bool night) => WithSkies(l => { if (l.Find(s => s.Night == night) is { } s) PutSky(s); else Say(L("There is no such sky on the disc."), Grade.Warning); });

    void GameSkies()
    {
        var d = Doc!; W.Head(L("Day or night")); float w = (W.Width - 6 * Theme.S) / 2; if (W.Btn(L("Day") + "##sky", true, w, L("Sky, sun, its light and the fog of a stage by day"))) SkyFor(false); W.Same(); if (W.Btn(L("Night") + "##sky", true, -1, L("Night sky with moon and stars, moonlight and the fog of a stage at night"))) SkyFor(true);
        W.Check(L("With its light and fog"), ref _skyLight, L("Also takes the sun or the moon, the light on the soldiers and the fog of that stage")); W.Check(L("With the hills behind"), ref _skyHills, L("The scenery that the stage shows far away"));
        if (!_skies.TryGetValue(GameOf(d.Base), out var l)) { if (W.Btn(L("All skies of the game ..."), false, -1, L("Read once from your disc, then shown here"))) WithSkies(_ => { }); return; }
        _skyDrawn = false; var on = d.All<MeshObj>().FirstOrDefault(m => m.Role == Role.Sky)?.Model; foreach (bool night in new[] { false, true })
        {
            W.Label(night ? L("Night") : L("Day"), Theme.Muted, Theme.Small); int n = 0; float cw = (W.Width - 12 * Theme.S) / 3, ch = cw * .5f; foreach (var s in l.Where(s => s.Night == night))
            {
                if (n++ % 3 > 0) W.Same(); var p = ImGui.GetCursorScreenPos(); bool hit = ImGui.InvisibleButton("##sky" + s.Id, new(cw, ch)); W.Seen["sky:" + s.Id] = (p, p + new Vector2(cw, ch)); W.Tip(night ? L("Night: the sky of {0}.", s.Stage) : L("Day: the sky of {0}.", s.Stage)); if (!ImGui.IsItemVisible()) continue; var dl = ImGui.GetWindowDrawList(); var q = p + new Vector2(cw, ch);
                dl.AddRectFilled(p, q, Theme.X(0x30363C)); if (SkyPicture(GameOf(d.Base) + s.Id, s, cw, ch) is { } t) dl.AddImage(t, p, q, new(0, 1), new(1, 0)); bool mine = on != null && on.StartsWith($"sky_{s.Id}_");
                dl.AddRectFilled(new(p.X, q.Y - 14 * Theme.S), q, mine ? Theme.U(Theme.Accent) : Theme.X(0x10140C, .7f)); W.Fit(dl, Theme.Small, new(p.X + 3 * Theme.S, q.Y - 14 * Theme.S), cw - 6 * Theme.S, 14 * Theme.S, Theme.X(0xFFFFFF), s.Stage, .5f); if (mine || ImGui.IsItemHovered()) dl.AddRect(p, q, mine ? Theme.U(Theme.Accent) : Theme.X(0xFFFFFF, .8f), 0, ImDrawFlags.None, 2 * Theme.S); if (hit) PutSky(s);
            }
        }
    }

    /// <summary>The sky as somebody on the ground sees it, towards its sun or moon. One a frame, until its light is worked out.</summary>
    int? SkyPicture(string key, GameSky s, float w, float h)
    {
        if (!_skyPics.TryGetValue(key, out var k))
        {
            if (_skyDrawn) return null; var m = new MapDoc(); SkyBank.Put(m, s, true, true); double yaw = 0; if (m.All<MeshObj>().FirstOrDefault(x => s.Parts.Exists(q => q.Model is { } n && (n.Contains("_b_sun") || n.Contains("_b_moon")) && q.Mesh.Count == x.Mesh.Count)) is { } lamp) { var c = lamp.Bounds().Center; yaw = Math.Atan2(-c.X, -c.Z) * 180 / Math.PI; }
            var cam = new Camera { Yaw = (float)yaw, Pitch = -14, Fov = 60, Dist = 2000, W = (int)(w * 2), H = (int)(h * 2) }; cam.Focus = new Vector3(0, 1800, 0) + cam.Dir * cam.Dist; k = (m, cam, new Target(4), 400);
        }
        if (k.left > 0 && !_skyDrawn) { _skyDrawn = true; _skyScene ??= new(); k.t.Size(k.c.W, k.c.H); k.t.Begin(); _skyScene.Draw(k.d, k.c, new ViewSet { Shade = Shade.Game, Sky = true, Props = true, Fog = true, Grid = false }, new(), Vector3.Zero); k.t.End(); k.left = _skyScene.Busy ? k.left - 1 : 0; _skyPics[key] = k; }
        return k.left == 0 ? k.t.Tex : null;
    }
}
