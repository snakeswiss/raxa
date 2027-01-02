// SPDX-License-Identifier: GPL-2.0-or-later
using Raxa.Core;
using Raxa.Core.Formats;
using Raxa.Core.Scene;
using Xunit;

namespace Raxa.Tests;

/// <summary>Bosses, items with choices, Kerotans and the folders of the course.</summary>
public class MissionTests
{
    static Gcx Blank() { var b = new List<byte>(); foreach (uint v in new uint[] { 0, uint.MaxValue, 16, 16, 16, 16, 0, 2 }) b.AddRange(BitConverter.GetBytes(v)); b.AddRange([0x81, 0]); return new Gcx(b.ToArray()); }
    /// <summary>A script with a player start, a boss and an item of its own.</summary>
    static Gcx Fight() { var g = Blank(); Gcl.Apply(g, "main {\n    command h5eb452 h128946 -p 0 0 5000 -r 0\n    chara hdf4cae h711568 -k hebc35d -s h2aac22 -p 100 500 200 -h 250 -f 0 -i 6 -n 1\n    chara hc4fca1 h000123 -p 1000 1000 2000 -r 0 0 0 -R hb92557\n}\n"); return new Gcx(g.Write()); }
    static MapDoc Doc(params ThingObj[] l) { var d = new MapDoc { Mission = new() }; foreach (var t in l) d.Load(t); return d; }

    [Fact]
    public void ItemsComeBackWithTheirChoices()
    {
        var d = Doc(); d.Begin("x"); Mission.AddLoot(d, ThingKind.Loot, new(10, 0, -20), [3]); Mission.AddLoot(d, ThingKind.Loot, new(1000, 250, 20), [0x205, 0x215, 0]); var frog = Mission.AddLoot(d, ThingKind.Kerotan, new(5, 0, 6), [1, 0x20A]); frog.Way = 90;
        var g = Fight(); Mission.Write(d, g, []); g = new Gcx(g.Write()); var text = g.ToText(); var b = Doc(); Mission.ReadLoot(b, g); var l = b.All<ThingObj>().ToList();
        Assert.Equal(3, l.Count); Assert.Equal([3], l.Find(t => t.Pos == new V3(10, 0, -20))!.Loot); Assert.Equal([0x205, 0x215, 0], l.Find(t => t.Pos == new V3(1000, 250, 20))!.Loot); Assert.Equal([1, 0x20A], l.Find(t => t.Kind == ThingKind.Kerotan)!.Loot); Assert.Equal([ThingKind.Loot, ThingKind.Kerotan], b.Mission!.Gears.ConvertAll(x => x.Kind));
        // written again nothing grows, and without them the script is as it was
        Mission.Write(b, g, []); Assert.Equal(text.Length, new Gcx(g.Write()).ToText().Length, 2.0); Mission.Write(Doc(), g, []); Assert.DoesNotContain("52d00", g.ToText()); Assert.Contains("711568", g.ToText());
    }

    [Fact]
    public void EveryGoodHasItsOwnNumber() { Assert.Equal(Good.All.Count, Good.All.Select(g => g.Code).Distinct().Count()); Assert.All(Good.All, g => Assert.True(g.Count > 0 && g.Name.Length > 0 && Good.Of(g.Code) == g)); }

    [Fact]
    public void ProjectKeepsBossItemsAndArena()
    {
        var d = Sample.Make(); d.Begin("x"); d.Mission = new() { Own = true, Kit = "folder", Arena = new() { Middle = new(1, 2, 3), Radius = 9000, Stops = 12, Floors = true } }; d.Add(new GuardObj { Word = 1, No = 1, Name = "a" }); var g = d.Add(new GuardObj { Word = 0xF7F777, No = 1, Name = "b" }); var h = d.Add(new GuardObj { Word = 2, No = 1, Name = "c" }); Stars.Make(d, h, new() { Name = "OCELOT", Body = "ocelot", Life = 12345 }); Mission.AddLoot(d, ThingKind.Kerotan, new(1, 2, 3), [4, 5]);
        Assert.Equal((0xF7F777u, 2, Stars.Pistol), (h.Word, h.No, h.Weapon)); Assert.Equal(["2 OCELOT 12345 30000"], Course.Lines(d)); var p = Path.GetTempFileName();
        try { ProjectFile.Save(d, p); var b = ProjectFile.Open(p); Assert.Equal(d.Mission.Arena, b.Mission!.Arena); Assert.Equal("folder", b.Mission.Kit); Assert.Equal(h.Star, b.All<GuardObj>().Single(x => x.Star != null).Star); Assert.Equal([4, 5], b.All<ThingObj>().Single(t => t.Kind == ThingKind.Kerotan).Loot); } finally { File.Delete(p); }
    }

    [Theory]
    [InlineData("City under siege", "CITY UNDER SIEGE")]
    [InlineData("Été \u30de\u30c3\u30d7 1", "T  1")]
    [InlineData("a very long name that no line of the game has room for", "A VERY LONG NAME THAT NO LINE")]
    public void TitlesFitTheGame(string from, string to) => Assert.Equal(to, Course.Title(from));

    /// <summary>A colour over the picture comes and goes without a trace, and the fades of the stage switch it off.</summary>
    [Fact]
    public void Filter()
    {
        var g = Blank(); Gcl.Apply(g, "main {\n    command h6e568b hc7afc0 -l h123456\n    $stage_714_int = ($stage_720_int * 2)\n    command hea6667 -s 0 0 0 255 -c 0 0 0 0 -t 10 -f 4\n    command hea6667 -c 0 0 0 255 -t 10 -f 4\n}\n"); g = new Gcx(g.Write()); var before = g.ToText(); Assert.Null(Effects.ReadTint(g));
        var t = new Tint { R = 30, G = 60, B = 120, Amount = 25 }; Effects.SetTint(g, t); g = new Gcx(g.Write()); Assert.Equal(t, Effects.ReadTint(g)); var text = Gcl.Write(g); Assert.Contains("$stage_1020_int = 1", text); Assert.Contains("$stage_714_int", text);
        Effects.SetTint(g, t with { Amount = 50 }); Assert.Equal(50, Effects.ReadTint(g)!.Amount); Effects.SetTint(g, null); Assert.Equal(before, new Gcx(g.Write()).ToText());
    }

    [Fact]
    public void Prisoners() { Assert.Equal(Inmate.All.Count, Inmate.All.Select(x => x.Id).Distinct().Count()); Assert.Equal(Inmate.All.Count, Inmate.All.Select(x => x.Title).Distinct().Count()); Assert.All(Inmate.All, x => Assert.NotEqual(0u, x.Near)); }

    [Fact]
    public void WhatTheModulesKnow() { Assert.True(Bases.Moves(2, "n01kai")); Assert.False(Bases.Moves(2, "n13kai")); Assert.False(Bases.Moves(2, "trneko0701")); Assert.True(Bases.Moves(2, "trneko0101")); Assert.False(Bases.Places(2, "n21")); Assert.True(Bases.Places(2, "n13")); Assert.True(Bases.Moves(1, "n01")); }
}
