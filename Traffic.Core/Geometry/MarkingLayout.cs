using System.Numerics;

namespace Traffic.Core;

public enum MarkingColor { White, Yellow }

/// <summary>One solid painted line (meters wide); a dashed line is many short ones.</summary>
public sealed record Marking(Vector2[] Points, MarkingColor Color, float Width = MarkingLayout.LineWidth);

/// <summary>Pavement beyond a road's own width: a strip along a line (a turn pocket) or a disc (a cul-de-sac bulb).</summary>
public sealed record PavementStrip(Vector2[] Line, float Width);

public sealed record PavementDisc(Vector2 Center, float Radius);

/// <summary>A painted arrow: Left or Right in a turn pocket, Straight for a one-way road's direction.</summary>
public sealed record PaintedArrow(Vector2 Point, Vector2 Direction, Turn Kind);

/// <summary>Where the light of one lane into a signalized intersection hangs, facing the lane's traffic.</summary>
public sealed record SignalHead(Vector2 Point, Vector2 Direction, LaneId Lane, int NodeId, int Phase);

/// <summary>Which lines, extra pavement and arrows a road network has, where, and in what color. Views only draw them.</summary>
public static class MarkingLayout
{
    public const float LineWidth = 4f / 12 * Units.MetersPerFoot; // 4 in
    const float DashLength = 10 * Units.MetersPerFoot;
    const float DashGap = 30 * Units.MetersPerFoot;
    const float EdgeLineInset = 2 * Units.MetersPerFoot;         // 2 ft of asphalt outside each edge line
    const float OneWayArrowSpacing = 200 * Units.MetersPerFoot;
    const float PocketArrowBack = 20 * Units.MetersPerFoot;      // from the stop line
    const float StopBarWidth = 1 * Units.MetersPerFoot;
    const float StopBarBack = 2 * Units.MetersPerFoot;           // from the end of the lanes
    const float SignalHeadBack = 5 * Units.MetersPerFoot;        // from the end of the lanes: just behind the stop bar
    const float YieldDash = 2 * Units.MetersPerFoot;

    /// <summary>
    /// Per road type: single lane and cul-de-sac a dashed yellow center; two lane a double solid yellow center; one-way a
    /// yellow left edge. White edges on the right, dashed white between lanes going the same way, a white edge along
    /// each pocket and bulb. Lines stop short of intersections so none run through them.
    /// </summary>
    public static List<Marking> For(RoadNetwork network)
    {
        var markings = new List<Marking>();
        foreach (Road road in network.Roads.Values)
        {
            RoadCurve curve = network.CurveOf(road.Id);
            var line = curve.Flatten();
            float start = Trim(network, road.NodeA), end = Polyline.Length(line) - Trim(network, road.NodeB);
            var kept = Polyline.Slice(line, start, end);
            var (forward, backward) = RoadTypes.LanesEachWay(road);
            float width = road.Width, lane = width / (forward + backward), edge = width / 2 - EdgeLineInset;

            switch (road.Type)
            {
                case RoadType.TwoLane:
                    Add(markings, kept, curve, -LineWidth, MarkingColor.Yellow);
                    Add(markings, kept, curve, LineWidth, MarkingColor.Yellow);
                    break;
                case RoadType.OneWay:
                    break;
                default:
                    Dashed(markings, line, start, end, curve, 0, MarkingColor.Yellow);
                    break;
            }
            Add(markings, kept, curve, -edge, road.Type == RoadType.OneWay ? MarkingColor.Yellow : MarkingColor.White);
            Add(markings, kept, curve, edge, MarkingColor.White);
            for (int i = 0; i < forward - 1; i++)
                Dashed(markings, line, start, end, curve, -width / 2 + (backward + i + 1) * lane, MarkingColor.White);
            for (int i = 0; i < backward - 1; i++)
                Dashed(markings, line, start, end, curve, width / 2 - (forward + i + 1) * lane, MarkingColor.White);

            if (Bulb(network, road) is PavementDisc bulb)
                markings.Add(new([.. Enumerable.Range(0, 49).Select(k => bulb.Center + (bulb.Radius - EdgeLineInset)
                    * new Vector2(MathF.Cos(k * MathF.Tau / 48), MathF.Sin(k * MathF.Tau / 48)))], MarkingColor.White));
        }
        foreach (Lane pocket in PocketLanes(network))
        {
            // The road's own edge line already separates the pocket from the through lane; this is its outer edge.
            float outward = (pocket.Pocket == Pockets.Right ? 1 : -1) * (LaneWidth(network, pocket) / 2 - EdgeLineInset);
            markings.Add(new(Shift(pocket, outward), pocket.Pocket == Pockets.Right ? MarkingColor.White : MarkingColor.Yellow));
        }
        StopBars(network, markings);
        return markings;
    }

    /// <summary>A solid white bar across the lanes of a stop approach or one with a traffic light, a dashed one across a yield approach's.</summary>
    static void StopBars(RoadNetwork network, List<Marking> markings)
    {
        if (!network.Roads.Values.Any(r => r.SignAtA != JunctionSign.None || r.SignAtB != JunctionSign.None) && network.Nodes.Values.All(n => n.Signal is null))
            return;
        LaneGraph graph = LaneGraph.Build(network);
        foreach (Road road in network.Roads.Values)
            foreach (int node in new[] { road.NodeA, road.NodeB })
            {
                JunctionSign sign = road.SignInto(node);
                var lanes = graph.LanesOf(LaneGraph.In(network, road.Id, node));
                bool light = network.Nodes[node].Signal is not null;
                if (sign == JunctionSign.None && !light || lanes.Count == 0)
                    continue;
                float half = LaneWidth(network, lanes[0]) / 2;
                Vector2 Edge(Lane lane, float side)
                {
                    var (point, direction) = lane.At(lane.Length - StopBarBack);
                    return point + side * half * new Vector2(-direction.Y, direction.X);
                }
                Vector2 from = Edge(lanes[0], -1), to = Edge(lanes[^1], 1), across = to - from;
                if (light || sign == JunctionSign.Stop)
                    markings.Add(new([from, to], MarkingColor.White, StopBarWidth));
                else
                    for (float d = 0; d < across.Length(); d += 2 * YieldDash)
                        markings.Add(new([from + across * (d / across.Length()), from + across * (MathF.Min(d + YieldDash, across.Length()) / across.Length())], MarkingColor.White, StopBarWidth));
            }
    }

    /// <summary>One signal head per lane into each Node with a light.</summary>
    public static IEnumerable<SignalHead> SignalHeads(LaneGraph graph)
    {
        foreach (var (nodeId, plan) in graph.Signals)
            for (int phase = 0; phase < plan.Count; phase++)
                foreach (Lane lane in graph.Lanes.Values.Where(l => l.ToNode == nodeId && plan[phase].Roads.Contains(l.Id.RoadId)))
                {
                    var (point, direction) = lane.At(lane.Length - SignalHeadBack);
                    yield return new(point, direction, lane.Id, nodeId, phase);
                }
    }

    /// <summary>Pocket lanes, which widen the pavement beyond the road's width.</summary>
    public static List<PavementStrip> PocketPavement(RoadNetwork network) =>
        [.. PocketLanes(network).Select(p => new PavementStrip(p.Points, LaneWidth(network, p)))];

    public static List<PavementDisc> Bulbs(RoadNetwork network) =>
        [.. network.Roads.Values.Select(r => Bulb(network, r)).OfType<PavementDisc>()];

    public static List<PaintedArrow> Arrows(RoadNetwork network)
    {
        var arrows = new List<PaintedArrow>();
        LaneGraph graph = LaneGraph.Build(network);
        foreach (Lane lane in graph.Lanes.Values)
        {
            if (lane.Pocket != Pockets.None)
            {
                var (point, direction) = lane.At(lane.Length - PocketArrowBack);
                arrows.Add(new(point, direction, lane.Pocket == Pockets.Left ? Turn.Left : Turn.Right));
            }
            else if (network.Roads[lane.Id.RoadId].Type == RoadType.OneWay)
                for (float d = OneWayArrowSpacing / 2; d < lane.Length - PocketArrowBack; d += OneWayArrowSpacing)
                {
                    var (point, direction) = lane.At(d);
                    arrows.Add(new(point, direction, Turn.Straight));
                }
        }
        return arrows;
    }

    /// <summary>A cul-de-sac's bulb, centered on its end Node B while that is a road end.</summary>
    static PavementDisc? Bulb(RoadNetwork network, Road road) =>
        road.Type == RoadType.CulDeSac && network.KindOf(road.NodeB) == NodeKind.RoadEnd
            ? new(network.Nodes[road.NodeB].Position, road.BulbDiameter / 2)
            : null;

    static IEnumerable<Lane> PocketLanes(RoadNetwork network) =>
        network.Roads.Values.Any(r => r.PocketsAtA != Pockets.None || r.PocketsAtB != Pockets.None)
            ? LaneGraph.Build(network).Lanes.Values.Where(l => l.Pocket != Pockets.None)
            : [];

    static float LaneWidth(RoadNetwork network, Lane lane) => network.Roads[lane.Id.RoadId] is var road ? road.Width / RoadTypes.LaneCount(road) : 0;

    /// <summary>A lane's points moved sideways (positive to the right of its travel).</summary>
    static Vector2[] Shift(Lane lane, float offset) =>
        [.. lane.Points.Select((p, i) =>
        {
            Vector2 d = lane.Points[Math.Min(i + 1, lane.Points.Length - 1)] - lane.Points[Math.Max(i - 1, 0)];
            d = d.LengthSquared() > 0 ? Vector2.Normalize(d) : Vector2.UnitX;
            return p + offset * new Vector2(-d.Y, d.X);
        })];

    static void Dashed(List<Marking> markings, IReadOnlyList<(Vector2 Point, float T)> line, float start, float end, RoadCurve curve, float offset, MarkingColor color)
    {
        for (float s = 0; s < end; s += DashLength + DashGap)
            Add(markings, Polyline.Slice(line, Math.Max(s, start), Math.Min(s + DashLength, end)), curve, offset, color);
    }

    static float Trim(RoadNetwork network, int nodeId) =>
        network.KindOf(nodeId) == NodeKind.Intersection ? network.JoinRadius(nodeId) : 0;

    static void Add(List<Marking> markings, List<(Vector2 Point, float T)> slice, RoadCurve curve, float offset, MarkingColor color)
    {
        if (slice.Count >= 2)
            markings.Add(new([.. slice.Select(p => p.Point + offset * curve.RightNormal(p.T))], color));
    }
}
