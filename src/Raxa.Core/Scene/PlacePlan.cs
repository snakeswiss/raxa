// SPDX-License-Identifier: GPL-2.0-or-later
using System.Numerics;
using Raxa.Core.Formats;

namespace Raxa.Core.Scene;

/// <summary>A first layout of spawns and goals over the ground that players get to.</summary>
public static class PlacePlan
{
    public static List<(int id, V3 p, double? yaw)> Make(MapDoc d, CancellationToken stop = default)
    {
        var places = d.All<PlaceObj>().Where(p => PlaceNames.Find(p.P.Name, out _, out _)).ToList(); var reach = new Finder(d, stop, true).Reach; if (reach.Count < 200) { var m = d.Freeze(); var c = d.Bounds().Center; m.Items = [.. d.Items.Where(i => i is ColObj or LadderObj)]; foreach (var (x, z) in new[] { (0, 0), (3000, 0), (-3000, 0), (0, 3000), (0, -3000) }) m.Items.Add(new PlaceObj { Id = -1 - m.Items.Count, P = new ColPlace { Name = PlaceNames.Code(0, 1), Pos = new(c.X + x, d.Bounds().Hi.Y, c.Z + z) } }); reach = new Finder(m, stop).Reach; }
        if (reach.Count < 200) throw new MapError("there is not enough ground that players can walk on");
        // a spawn that stood on a roof by chance does not make the roof part of the map: what counts is the ground that hangs together
        var level = reach.GroupBy(p => (int)MathF.Round(p.Y / 200)).MaxBy(g => g.Count())!.ToList(); var c0 = level.Aggregate(Vector3.Zero, (a, b) => a + b) / level.Count; var from = V3.From(level.MinBy(p => Vector3.DistanceSquared(p, c0))); var one = d.Freeze(); one.Mission = null; one.Items = [.. d.Items.Where(i => i is ColObj or LadderObj), new PlaceObj { Id = -1, P = new ColPlace { Name = PlaceNames.Code(0, 1), Pos = from } }];
        if (new Finder(one, stop).Reach is var whole && whole.Count * 2 > reach.Count) reach = whole;
        var solid = Solid.Of(d.All<ColObj>().Where(c => c.From >= 0).SelectMany(c => c.Faces), Surface.Holds); var set = reach.Select(p => ((int)MathF.Round(p.X / 250), (int)MathF.Round(p.Y / 100), (int)MathF.Round(p.Z / 250))).ToHashSet();
        // open ground: every place round it is ground of the same height
        bool Room(Vector3 p, int r) { int x = (int)MathF.Round(p.X / 250), y = (int)MathF.Round(p.Y / 100), z = (int)MathF.Round(p.Z / 250); for (int i = -r; i <= r; i++) for (int j = -r; j <= r; j++) { bool ok = false; for (int h = -1; h <= 1 && !ok; h++) ok = set.Contains((x + i, y + h, z + j)); if (!ok) return false; } return !solid.Blocked(p + Vector3.UnitY * 200, p + Vector3.UnitY * 1800); }
        // 1.5 m to the next wall leaves room for the camera behind the player
        bool Open(Vector3 p) => Room(p, 2); var good = reach.Where(p => Room(p, 6)).ToList(); if (good.Count < 400) good = reach.Where(Open).ToList(); if (good.Count < 60) good = reach; var lo = good.Aggregate(Vector3.Min); var hi = good.Aggregate(Vector3.Max); bool alongX = hi.X - lo.X >= hi.Z - lo.Z; float A(Vector3 p) => alongX ? p.X : p.Z; var sorted = good.OrderBy(A).ToList(); var mid = good.Aggregate(Vector3.Zero, (a, b) => a + b) / good.Count;
        // far from each other: the next one is always the place with the greatest distance to the ones chosen
        List<Vector3> Spread(List<Vector3> from, int n, Vector3 first) { var o = new List<Vector3>(); if (from.Count == 0) from = good; var dist = new float[from.Count]; Array.Fill(dist, float.MaxValue); var cur = from.MinBy(p => Vector3.DistanceSquared(p, first)); for (int k = 0; k < n; k++) { o.Add(cur); int best = 0; for (int i = 0; i < from.Count; i++) { dist[i] = MathF.Min(dist[i], Vector3.DistanceSquared(from[i], cur)); if (dist[i] > dist[best]) best = i; } cur = from[best]; } return o; }
        var res = new List<(int, V3, double?)>(); double Look(Vector3 p, Vector3 at) => Item.Wrap(Math.Atan2(at.X - p.X, at.Z - p.Z) * 180 / Math.PI); void Put(int list, List<Vector3> at, bool turn) { var l = places.Where(p => PlaceNames.Find(p.P.Name, out int q, out _) && q == list).OrderBy(p => { PlaceNames.Find(p.P.Name, out _, out int k); return k; }).ToList(); for (int i = 0; i < l.Count && i < at.Count; i++) res.Add((l[i].Id, new V3(Math.Round(at[i].X), Math.Round(at[i].Y), Math.Round(at[i].Z)), turn ? Look(at[i], mid) : null)); }
        List<Vector3> Side(bool red, double share) { int n = Math.Max(8, (int)(sorted.Count * share)); return red ? sorted.Take(n).ToList() : sorted.Skip(sorted.Count - n).ToList(); } var endR = Side(true, .04); var endB = Side(false, .04); Vector3 Mid(List<Vector3> l) => l.MinBy(p => Vector3.DistanceSquared(p, l.Aggregate((a, b) => a + b) / l.Count));
        for (int l = 0; l < PlaceNames.Lists.Length; l++)
        {
            stop.ThrowIfCancellationRequested(); var (n, _, c, team) = PlaceNames.Lists[l]; switch (n)
            {
                case "DM": Put(l, Spread(good, c, Mid(endR)), true); break; case "CM_GOAL": Put(l, Spread(good, c, mid), false); break; case "TARGET": Put(l, Spread(good, c, mid), true); break; case "KEROTAN": Put(l, [good.MinBy(p => Vector3.DistanceSquared(p, mid))], false); break; case "GOAL_A": Put(l, [Mid(Side(true, .10))], false); break; case "GOAL_B": Put(l, [Mid(Side(false, .10))], false); break; case "CAMERA": break;
                default: { bool first = n.Contains('1'); var side = Side(team == 1, first ? .12 : .30); if (first) { var m = Mid(side); side = side.OrderBy(p => Vector3.DistanceSquared(p, m)).Take(Math.Max(120, side.Count / 3)).ToList(); } Put(l, Spread(side, c, Mid(side)), true); break; }
            }
        }
        return res;
    }
}

/// <summary>Half ball with a picture bent round it, seen from inside.</summary>
public static class SkyDome
{
    public static Soup Make(uint tex, double radius = 90000, int sides = 16, int rings = 5)
    {
        var s = new Soup(); Vector3 P(int i, int j) { double a = 2 * Math.PI * i / sides, b = Math.PI / 2 * j / rings; return new((float)(Math.Sin(a) * Math.Cos(b) * radius), (float)(Math.Sin(b) * radius * .6), (float)(Math.Cos(a) * Math.Cos(b) * radius)); } Vector2 U(int i, int j) => new(2f * i / sides, .98f - .96f * j / rings);
        for (int j = 0; j < rings; j++) for (int i = 0; i < sides; i++) foreach (var t3 in new[] { new[] { (i, j), (i + 1, j + 1), (i + 1, j) }, [(i, j), (i, j + 1), (i + 1, j + 1)] }) { if (j == rings - 1 && t3[1] == (i, j + 1)) continue; int t = s.Add(tex, Draw.Unlit | Draw.Clear, 0); for (int k = 0; k < 3; k++) { var (a, b) = t3[k]; var p = P(a, b); s.Corner(t, k, p, -Vector3.Normalize(p), U(a, b), 255, Vector3.One); } } s.Orient(); return s;
    }
}
