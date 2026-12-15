using System.Numerics;

namespace Traffic.Core;

/// <summary>One direction of one road. Forward means driving from Node A to Node B.</summary>
public readonly record struct LaneId(int RoadId, bool Forward);

public enum Turn { Straight, Left, Right }

/// <summary>For two conflicting connectors a and b: who goes first at an uncontrolled intersection.</summary>
public enum Priority { Equal, First, Second }

/// <summary>Something a car drives along: a lane or a connector. Distances are meters from its start.</summary>
public abstract class Segment
{
    readonly float[] distances;

    protected Segment(Vector2[] points)
    {
        Points = points;
        distances = new float[points.Length];
        for (int i = 1; i < points.Length; i++)
            distances[i] = distances[i - 1] + Vector2.Distance(points[i - 1], points[i]);
    }

    public Vector2[] Points { get; }

    public float Length => distances[^1];

    /// <summary>Position and unit direction at a distance along the segment (clamped to its ends).</summary>
    public (Vector2 Point, Vector2 Direction) At(float distance)
    {
        int i = Array.BinarySearch(distances, Math.Clamp(distance, 0, Length));
        i = i < 0 ? ~i : Math.Max(i, 1);
        i = Math.Clamp(i, 1, Points.Length - 1);
        Vector2 a = Points[i - 1], b = Points[i];
        float span = distances[i] - distances[i - 1];
        float f = span > 0 ? Math.Clamp((distance - distances[i - 1]) / span, 0, 1) : 0;
        return (Vector2.Lerp(a, b, f), span > 0 ? (b - a) / span : Vector2.UnitX);
    }
}

public sealed class Lane(LaneId id, Vector2[] points, int fromNode, int toNode, IReadOnlyList<(float Distance, float Limit)> signs) : Segment(points)
{
    public LaneId Id { get; } = id;
    public int FromNode { get; } = fromNode;
    public int ToNode { get; } = toNode;

    /// <summary>Speed limit signs for this direction, sorted by distance along the lane.</summary>
    public IReadOnlyList<(float Distance, float Limit)> Signs { get; } = signs;
}

/// <summary>A path inside a Node from the end of one lane to the start of another.</summary>
public sealed class Connector(int id, int nodeId, LaneId from, LaneId to, Vector2[] points, Turn turn, bool atIntersection) : Segment(points)
{
    public int Id { get; } = id;
    public int NodeId { get; } = nodeId;
    public LaneId From { get; } = from;
    public LaneId To { get; } = to;
    public Turn Turn { get; } = turn;

    /// <summary>At a Node with 3+ roads, where the uncontrolled junction rules apply.</summary>
    public bool AtIntersection { get; } = atIntersection;

    /// <summary>Fastest comfortable speed through it, m/s (infinity when nothing limits it).</summary>
    public float MaxSpeed { get; internal set; }
}

/// <summary>
/// The lanes and connectors cars drive on, built from a RoadNetwork. Single lane roads: one lane each way,
/// centered a quarter of the width right of the centerline (right-hand traffic). Lanes stop JoinRadius short
/// of Nodes with 2+ roads, where connectors join them; at road ends they run right to the Node.
/// </summary>
public sealed class LaneGraph
{
    public const float LateralAccel = 2.5f;          // m/s², about 0.25 g: comfortable sideways in a turn
    public const float UncontrolledSpeedMph = 15;    // most anyone drives through an uncontrolled intersection
    const float StraightDegrees = 30;                // turns gentler than this count as straight on
    const float OppositeDegrees = 150;               // roads this far apart at a Node face each other
    const float MinLaneLength = 1;                   // meters; a very short road between wide Nodes keeps this much lane

    readonly Dictionary<LaneId, Lane> lanes = [];
    readonly Dictionary<LaneId, List<Connector>> from = [];
    readonly Dictionary<int, List<Connector>> atNode = [];
    readonly Dictionary<(int, int), Priority> conflicts = [];
    readonly Dictionary<int, List<Connector>> conflictsOf = [];

    public IReadOnlyDictionary<LaneId, Lane> Lanes => lanes;

    public IReadOnlyList<Connector> ConnectorsAt(int nodeId) => atNode.TryGetValue(nodeId, out var list) ? list : [];

    public IReadOnlyList<Connector> From(LaneId lane) => from.TryGetValue(lane, out var list) ? list : [];

    /// <summary>Connectors at the same intersection that cross this one or end in the same lane.</summary>
    public IReadOnlyList<Connector> ConflictsOf(Connector connector) => conflictsOf.TryGetValue(connector.Id, out var list) ? list : [];

    public Priority Who(Connector a, Connector b) => conflicts.TryGetValue((a.Id, b.Id), out Priority p) ? p : Priority.Equal;

    /// <summary>The same lane or connector (by its ids) in this graph, or null.</summary>
    public Segment? Find(Segment segment) => segment switch
    {
        Lane lane => lanes.GetValueOrDefault(lane.Id),
        Connector c => ConnectorsAt(c.NodeId).FirstOrDefault(x => x.From == c.From && x.To == c.To),
        _ => null,
    };

    public static LaneGraph Build(RoadNetwork network)
    {
        var graph = new LaneGraph();
        foreach (Road road in network.Roads.Values)
            foreach (bool forward in new[] { true, false })
                graph.lanes.Add(new(road.Id, forward), BuildLane(network, road, forward));

        int nextId = 1;
        foreach (int nodeId in network.Nodes.Keys)
        {
            var roads = network.RoadsAt(nodeId);
            if (roads.Count < 2)
                continue;
            var list = graph.atNode[nodeId] = [];
            foreach (int inRoad in roads)
                foreach (int outRoad in roads)
                    if (inRoad != outRoad) // no U-turns
                    {
                        var c = BuildConnector(nextId++, nodeId, graph.lanes[In(network, inRoad, nodeId)], graph.lanes[Out(network, outRoad, nodeId)], roads.Count >= 3);
                        list.Add(c);
                        if (!graph.from.TryGetValue(c.From, out var fromList))
                            graph.from[c.From] = fromList = [];
                        fromList.Add(c);
                    }
            if (roads.Count >= 3)
                graph.FindConflicts(network, nodeId, list);
        }
        return graph;
    }

    /// <summary>The lane of a road that drives into / out of a Node.</summary>
    public static LaneId In(RoadNetwork network, int roadId, int nodeId) => new(roadId, network.Roads[roadId].NodeB == nodeId);

    public static LaneId Out(RoadNetwork network, int roadId, int nodeId) => new(roadId, network.Roads[roadId].NodeA == nodeId);

    static Lane BuildLane(RoadNetwork network, Road road, bool forward)
    {
        RoadCurve curve = network.CurveOf(road.Id);
        var line = curve.Flatten();
        float length = Polyline.Length(line);
        float trimA = Trim(network, road.NodeA), trimB = Trim(network, road.NodeB);
        if (trimA + trimB > length - MinLaneLength && trimA + trimB > 0)
        {
            float scale = Math.Max(0, length - MinLaneLength) / (trimA + trimB);
            (trimA, trimB) = (trimA * scale, trimB * scale);
        }
        float offset = (forward ? 1 : -1) * road.Width / (2 * RoadTypes.LaneCount(road.Type));
        var points = Polyline.Slice(line, trimA, length - trimB).Select(p => p.Point + offset * curve.RightNormal(p.T)).ToArray();
        if (!forward)
            Array.Reverse(points);

        var signs = network.Signs.Values.Where(s => s.RoadId == road.Id && s.Forward == forward).Select(s =>
        {
            float along = curve.SplitAt(s.T).First.Length; // from Node A, along the centerline
            float distance = forward ? along - trimA : length - along - trimB;
            return (Distance: distance, s.Limit);
        }).OrderBy(s => s.Distance).ToList();

        return new Lane(new(road.Id, forward), points, forward ? road.NodeA : road.NodeB, forward ? road.NodeB : road.NodeA, signs);
    }

    static float Trim(RoadNetwork network, int nodeId) => network.RoadsAt(nodeId).Count >= 2 ? network.JoinRadius(nodeId) : 0;

    static Connector BuildConnector(int id, int nodeId, Lane inLane, Lane outLane, bool atIntersection)
    {
        Vector2 p0 = inLane.Points[^1], p1 = outLane.Points[0];
        Vector2 d0 = inLane.At(inLane.Length).Direction, d1 = outLane.At(0).Direction;
        // Control point where the two lane directions cross, if that's ahead of both; otherwise a straight line.
        Vector2 control = (p0 + p1) / 2;
        float denominator = Polyline.Cross(d0, d1);
        if (MathF.Abs(denominator) > 1e-3f)
        {
            float s = Polyline.Cross(p1 - p0, d1) / denominator, u = Polyline.Cross(d0, p1 - p0) / denominator;
            if (s > 0 && u > 0)
                control = p0 + s * d0;
        }
        var points = new RoadCurve(p0, control, p1).Flatten().Select(p => p.Point).ToArray();

        float angle = MathF.Atan2(Polyline.Cross(d0, d1), Vector2.Dot(d0, d1)); // y-down: positive turns right
        Turn turn = MathF.Abs(angle) < StraightDegrees * MathF.PI / 180 ? Turn.Straight : angle > 0 ? Turn.Right : Turn.Left;
        var connector = new Connector(id, nodeId, inLane.Id, outLane.Id, points, turn, atIntersection);
        float radius = MathF.Abs(angle) > 1e-3f ? connector.Length / MathF.Abs(angle) : float.PositiveInfinity;
        connector.MaxSpeed = MathF.Min(MathF.Sqrt(LateralAccel * radius),
            atIntersection ? Units.MphToMetersPerSecond(UncontrolledSpeedMph) : float.PositiveInfinity);
        return connector;
    }

    void FindConflicts(RoadNetwork network, int nodeId, List<Connector> list)
    {
        foreach (Connector a in list)
            foreach (Connector b in list)
            {
                if (a.Id == b.Id || a.From == b.From || !(a.To == b.To || Cross(a, b)))
                    continue;
                conflicts[(a.Id, b.Id)] = Decide(network, nodeId, a, b);
                if (!conflictsOf.TryGetValue(a.Id, out var others))
                    conflictsOf[a.Id] = others = [];
                others.Add(b);
            }
    }

    static bool Cross(Connector a, Connector b)
    {
        for (int i = 1; i < a.Points.Length; i++)
            for (int j = 1; j < b.Points.Length; j++)
                if (Polyline.SegmentsMeet(a.Points[i - 1], a.Points[i], b.Points[j - 1], b.Points[j], out _, out _))
                    return true;
        return false;
    }

    /// <summary>Opposite approaches: a left turn yields to the other. Otherwise yield to the car coming from the right.</summary>
    static Priority Decide(RoadNetwork network, int nodeId, Connector a, Connector b)
    {
        Vector2 leaveA = network.DirectionFrom(a.From.RoadId, nodeId), leaveB = network.DirectionFrom(b.From.RoadId, nodeId);
        if (Polyline.AngleBetween(leaveA, leaveB) > OppositeDegrees * MathF.PI / 180)
            return (a.Turn == Turn.Left, b.Turn == Turn.Left) switch
            {
                (true, false) => Priority.Second,
                (false, true) => Priority.First,
                _ => Priority.Equal,
            };
        // a heads into the Node along -leaveA; b's road is on a's right when the cross product is positive (y-down).
        return Polyline.Cross(-leaveA, leaveB) > 0 ? Priority.Second : Priority.First;
    }
}
