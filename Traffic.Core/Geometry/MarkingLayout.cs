using System.Numerics;

namespace Traffic.Core;

public enum MarkingColor { White, Yellow }

/// <summary>One solid painted line; a dashed line is many short ones.</summary>
public sealed record Marking(Vector2[] Points, MarkingColor Color);

/// <summary>Which lines a road network has, where, and in what color. Views only draw them.</summary>
public static class MarkingLayout
{
    public const float LineWidth = 4f / 12 * Units.MetersPerFoot; // 4 in
    const float DashLength = 10 * Units.MetersPerFoot;
    const float DashGap = 30 * Units.MetersPerFoot;
    const float EdgeLineInset = 2 * Units.MetersPerFoot; // 2 ft of asphalt outside each edge line

    /// <summary>SingleLane roads: dashed yellow center line (passing allowed), solid white edge lines.
    /// Lines stop short of intersections so none run through them.</summary>
    public static List<Marking> For(RoadNetwork network)
    {
        var markings = new List<Marking>();
        foreach (Road road in network.Roads.Values)
        {
            RoadCurve curve = network.CurveOf(road.Id);
            var line = curve.Flatten();
            float start = Trim(network, road.NodeA), end = Polyline.Length(line) - Trim(network, road.NodeB);

            for (float s = 0; s < end; s += DashLength + DashGap)
                Add(markings, Polyline.Slice(line, Math.Max(s, start), Math.Min(s + DashLength, end)), curve, 0, MarkingColor.Yellow);

            var kept = Polyline.Slice(line, start, end);
            float edge = road.Width / 2 - EdgeLineInset;
            Add(markings, kept, curve, edge, MarkingColor.White);
            Add(markings, kept, curve, -edge, MarkingColor.White);
        }
        return markings;
    }

    static float Trim(RoadNetwork network, int nodeId) =>
        network.KindOf(nodeId) == NodeKind.Intersection ? network.JoinRadius(nodeId) : 0;

    static void Add(List<Marking> markings, List<(Vector2 Point, float T)> slice, RoadCurve curve, float offset, MarkingColor color)
    {
        if (slice.Count >= 2)
            markings.Add(new([.. slice.Select(p => p.Point + offset * curve.RightNormal(p.T))], color));
    }
}
