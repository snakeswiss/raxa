// SPDX-License-Identifier: GPL-2.0-or-later
using System.Text.RegularExpressions;

namespace Raxa.Core.Scene;

/// <summary>What each single player stage of the discs can serve for: words such as ladder, men3, dog, boss:Gene.</summary>
public static class Bases
{
    static readonly Dictionary<(int, string), string[]> All = Load();
    static Dictionary<(int, string), string[]> Load() { using var r = new StreamReader(typeof(Bases).Assembly.GetManifestResourceStream("bases.txt")!); var d = new Dictionary<(int, string), string[]>(); while (r.ReadLine() is { } l) if (l.Split(' ', StringSplitOptions.RemoveEmptyEntries) is [var g, var s, .. var w]) d[(g == "ops" ? 1 : 2, s)] = w; return d; }
    /// <summary>game: 1 = Portable Ops, 2 = Portable Ops Plus.</summary>
    public static string[] Of(int game, string stage) => All.GetValueOrDefault((game, stage)) ?? [];
    public static bool Has(int game, string stage, string word) => Of(game, stage).Contains(word);
    /// <summary>The stages of a game that have something.</summary>
    public static List<string> With(int game, string word) => [.. All.Where(s => s.Key.Item1 == game && s.Value.Contains(word)).Select(s => s.Key.Item2).Order()];
    /// <summary>The word for a thing that stands on a map.</summary>
    public static string? Word(ThingKind k) => k switch { ThingKind.Camera => "camera", ThingKind.GunCamera => "guncamera", ThingKind.Claymore => "claymore", ThingKind.Mine => "mine", ThingKind.Dog => "dog", ThingKind.Barrel => "barrel", _ => null };

    /// <summary>The modules without the class that moves a model while the game runs, and those that cannot even place one. Every other module of the discs knows both.</summary>
    static readonly Regex[] Still = [new("^(n13|n16|bossrush0[35].*|st0100|st04|st04m3|st07t[ns]|st10|st10_boss|st10m1|st19_boss.*)$"), new("^(n13|n13kai|n2[1-4]|bossrush0[35].*|trneko(04|07|10|12)0[0-9])$")], Bare = [new("^(n11|st10_boss|st11t[01]|st19|st19_boss.*|bossrush0[35].*)$"), new("^(n21|bossrush0[35].*|trneko1[19]0[0-9])$")];
    public static bool Moves(int game, string module) => !Still[game == 1 ? 0 : 1].IsMatch(module);
    public static bool Places(int game, string module) => !Bare[game == 1 ? 0 : 1].IsMatch(module);
}
