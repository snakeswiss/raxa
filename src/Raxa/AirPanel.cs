// SPDX-License-Identifier: GPL-2.0-or-later
using System.Numerics;
using ImGuiNET;
using Raxa.Core;
using Raxa.Core.Scene;
using Raxa.Render;
using Raxa.Ui;

namespace Raxa;

/// <summary>Mist over the floor and a colour over the whole picture.</summary>
sealed partial class App
{
    void SetFx(Fx f, string key) => Edit(L("Effects"), () => { Doc!.Fx = f; Doc.Dirty |= Part.Script; }, key);

    /// <summary>The floor that players start on.</summary>
    static double StartFloor(MapDoc d) => d.All<ThingObj>().FirstOrDefault(t => t.Kind == ThingKind.Start)?.Pos.Y ?? (d.All<PlaceObj>().FirstOrDefault(p => d.Mission != null && p.P.Name == d.Mission.Start) ?? d.All<PlaceObj>().Where(p => !p.Hidden).OrderBy(p => p.P.Pos.Y).FirstOrDefault())?.P.Pos.Y ?? 0;

    void MistPanel()
    {
        var d = Doc!; W.Head(L("Mist on the floor")); if (d.Base != null && !Effects.CanMist(d.Base) && d.Fx.Mist == null) { W.Hint(L("This base stage has nothing that could show it. Choose another one.")); return; } bool on = d.Fx.Mist != null; void Set(Mist? m, string key) => SetFx(d.Fx with { Mist = m, MistNew = true }, "mist" + key);
        if (W.Check(L("Mist lies over the floor"), ref on, L("Like in the fight against Python: it drifts over the floor and swirls round the legs of whoever walks through it"))) Set(on ? new() { Floor = Math.Round(StartFloor(d)) } : null, "on"); if (d.Fx.Mist is not { } m) return;
        var c = new Vector3(m.R, m.G, m.B); double a = m.Amount / 2.55, floor = m.Floor, high = m.Height, drift = m.Drift; bool turn = m.Swirl;
        if (W.Color(L("Colour of the mist"), ref c)) Set(m with { R = (byte)c.X, G = (byte)c.Y, B = (byte)c.Z }, "c"); if (W.Slide(L("How thick") + "##m", ref a, 5, 100, "%.0f %%")) Set(m with { Amount = (int)Math.Round(a * 2.55) }, "a");
        if (W.Metres(L("Height of the floor"), ref floor, -100000, 100000)) Set(m with { Floor = Math.Round(floor) }, "f"); if (W.Metres(L("How high it goes"), ref high, 100, 2500)) Set(m with { Height = Math.Round(high) }, "h"); if (W.Slide(L("Drift") + "##m", ref drift, -5, 5)) Set(m with { Drift = drift }, "d");
        bool moves = d.Base != null && Effects.CanMove(d.Base); if (moves) { if (W.Check(L("Swirls round the legs"), ref turn, L("A cloud that goes with the own soldier and grows when he walks"))) Set(m with { Swirl = turn }, "s"); } else W.Hint(L("This base stage cannot move things with the soldier: here the mist lies over the floor and drifts, without the swirl."));
        if (!moves && d.Base != null && !Effects.CanScroll(d.Base)) W.Hint(L("It cannot drift on this base stage either: it lies still."));
        W.Hint(L("It lies at one height: floors that are higher or lower stay free of it."));
    }

    // text: "Cold"
    // text: "Warm"
    // text: "Green"
    // text: "Old film"
    // text: "Grey"
    // text: "Dark"
    static readonly (string name, byte r, byte g, byte b, int a)[] Tints = [("Cold", 30, 60, 120, 18), ("Warm", 150, 90, 30, 16), ("Green", 20, 110, 40, 20), ("Old film", 110, 84, 50, 30), ("Grey", 100, 100, 100, 28), ("Dark", 0, 0, 0, 35)];
    void TintPanel()
    {
        var d = Doc!; W.Head(L("Colour over the picture")); bool on = d.Fx.Tint != null; void Set(Tint? t, string key) => SetFx(d.Fx with { Tint = t, TintNew = true }, "tint" + key);
        if (W.Check(L("A colour lies over the whole picture"), ref on, L("A filter like in a film: under the texts and the bars"))) Set(on ? new() : null, "on"); if (d.Fx.Tint is not { } t) return;
        float w = (W.Width - 12 * Theme.S) / 3; int i = 0; foreach (var p in Tints) { if (i++ % 3 > 0) W.Same(); if (W.Btn(L(p.name) + "##tint", false, i % 3 == 0 ? -1 : w)) Set(new() { R = p.r, G = p.g, B = p.b, Amount = p.a }, "p" + i); }
        var c = new Vector3(t.R, t.G, t.B); double a = t.Amount; if (W.Color(L("Colour of the filter"), ref c)) Set(t with { R = (byte)c.X, G = (byte)c.Y, B = (byte)c.Z }, "c"); if (W.Slide(L("How strong"), ref a, 1, 90, "%.0f %%")) Set(t with { Amount = (int)Math.Round(a) }, "a");
        W.Hint(L("The view shows it as the game does."));
    }

    /// <summary>The filter over the view.</summary>
    void DrawTint(ImDrawListPtr dl, Vector2 a, Vector2 b) { if (Doc?.Fx.Tint is { } t) dl.AddRectFilled(a, b, (uint)(t.R | t.G << 8 | t.B << 16) | (uint)Math.Clamp(t.Amount * 2.55, 0, 255) << 24); }

    /// <summary>Where the mist lies: two flat discs round the place that the camera looks at.</summary>
    void MistMarks(Lines l)
    {
        if (Doc?.Fx.Mist is not { } m || Step is not (Step.Light or Step.Effects)) return; const int n = 48; const float r = 20000; var at = Cam.Focus;
        foreach (var (up, k) in new[] { (.3, 1f), (1, .7f) }) { var c = new Vector3(at.X, (float)(m.Floor + m.Height * up), at.Z); uint full = Lines.Rgba(m.R / 255f, m.G / 255f, m.B / 255f, .6f * k * m.Amount / 255f), none = Lines.Rgba(m.R / 255f, m.G / 255f, m.B / 255f, 0); for (int i = 0; i < n; i++) { Vector3 P(int j) => c + new Vector3(r * MathF.Cos(j * MathF.Tau / n), 0, r * MathF.Sin(j * MathF.Tau / n)); l.Tri(c, P(i + 1), P(i), full, none, none); } }
    }
}
