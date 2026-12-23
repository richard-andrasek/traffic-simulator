using System.Numerics;

namespace Traffic.Core;

/// <summary>One lane of one road. Forward means driving from Node A to Node B. Index counts from the left of the
/// direction of travel (0 is next to the center line); a left pocket is −1, a right pocket the lane count.</summary>
public readonly record struct LaneId(int RoadId, bool Forward, int Index)
{
    public LinkId Link => new(RoadId, Forward);
}

/// <summary>One direction of one road: what routes are made of. Its lanes are picked as the car drives.</summary>
public readonly record struct LinkId(int RoadId, bool Forward);

public enum Turn { Straight, Left, Right }

/// <summary>For two conflicting connectors a and b: who goes first.</summary>
public enum Priority { Equal, First, Second }

/// <summary>Something a car drives along: a lane or a connector. Distances are meters from its start.</summary>
public abstract class Segment
{
    private protected readonly float[] distances;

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
        var (i, f) = Locate(distances, distance);
        Vector2 a = Points[i - 1], b = Points[i];
        float span = distances[i] - distances[i - 1];
        return (Vector2.Lerp(a, b, f), span > 0 ? (b - a) / span : Vector2.UnitX);
    }

    /// <summary>The span [i − 1, i] of a sorted array holding x, and how far along it x is (0–1).</summary>
    private protected static (int I, float F) Locate(float[] values, float x)
    {
        bool ascending = values[^1] >= values[0];
        int lo = 1, hi = values.Length - 1;
        while (lo < hi)
        {
            int mid = (lo + hi) / 2;
            if (ascending ? values[mid] < x : values[mid] > x)
                lo = mid + 1;
            else
                hi = mid;
        }
        float span = values[lo] - values[lo - 1];
        return (lo, span != 0 ? Math.Clamp((x - values[lo - 1]) / span, 0, 1) : 0);
    }
}

public sealed class Lane : Segment
{
    readonly float[] along;

    internal Lane(LaneId id, Vector2[] points, float[] along, int fromNode, int toNode, Pockets pocket) : base(points)
    {
        (Id, this.along, FromNode, ToNode, Pocket) = (id, along, fromNode, toNode, pocket);
        CurveCaps = FindCurveCaps();
    }

    public LaneId Id { get; }
    public LinkId Link => Id.Link;
    public int FromNode { get; }
    public int ToNode { get; }

    /// <summary>None for a through lane; Left or Right for a turn pocket.</summary>
    public Pockets Pocket { get; }

    /// <summary>Speed limit signs for this direction, sorted by distance along the lane.</summary>
    public IReadOnlyList<(float Distance, float Limit)> Signs { get; internal set; } = [];

    /// <summary>Where a bend along the road limits speed: (distance, m/s), only where under SpeedLimits.MaxMph.</summary>
    public IReadOnlyList<(float Distance, float MaxSpeed)> CurveCaps { get; }

    /// <summary>Distance along the road's centerline from Node A for a distance along this lane. All lanes of a road
    /// share the centerline's samples, so this is how a lane change finds the matching spot next door.</summary>
    public float Along(float distance)
    {
        var (i, f) = Locate(distances, distance);
        return along[i - 1] + f * (along[i] - along[i - 1]);
    }

    /// <summary>The lane distance at a centerline distance from Node A (clamped to the lane).</summary>
    public float FromAlong(float centerline)
    {
        var (i, f) = Locate(along, centerline);
        return distances[i - 1] + f * (distances[i] - distances[i - 1]);
    }

    /// <summary>True if the lane exists at that centerline distance (pockets only cover the end of the road).</summary>
    public bool Covers(float centerline) => centerline >= Math.Min(along[0], along[^1]) - 1e-3f && centerline <= Math.Max(along[0], along[^1]) + 1e-3f;

    List<(float, float)> FindCurveCaps()
    {
        float top = Units.MphToMetersPerSecond(SpeedLimits.MaxMph);
        var caps = new List<(float, float)>();
        for (int i = 1; i < Points.Length - 1; i++)
        {
            Vector2 a = Points[i - 1], b = Points[i], c = Points[i + 1];
            float twiceArea = MathF.Abs(Polyline.Cross(b - a, c - a));
            if (twiceArea < 1e-6f)
                continue;
            float radius = Vector2.Distance(a, b) * Vector2.Distance(b, c) * Vector2.Distance(a, c) / (2 * twiceArea);
            float cap = MathF.Sqrt(LaneGraph.LateralAccel * radius);
            if (cap < top)
                caps.Add((distances[i], cap));
        }
        return caps;
    }
}

/// <summary>A path inside a Node from the end of one lane to the start of another.</summary>
public sealed class Connector(int id, int nodeId, LaneId from, LaneId to, Vector2[] points, Turn turn, bool atIntersection) : Segment(points)
{
    public int Id { get; } = id;
    public int NodeId { get; } = nodeId;
    public LaneId From { get; } = from;
    public LaneId To { get; } = to;
    public Turn Turn { get; } = turn;

    /// <summary>At an intersection, where the uncontrolled junction rules apply.</summary>
    public bool AtIntersection { get; } = atIntersection;

    /// <summary>At a merge, sharing its exit lane with a connector from another road: the side road yields.</summary>
    public bool Merging { get; internal set; }

    /// <summary>The stop or yield sign on its approach (MILESTONE_6 section 4.1).</summary>
    public JunctionSign Sign { get; internal set; }

    /// <summary>The phase of the Node's traffic light that serves it; null without a light.</summary>
    public int? Phase { get; internal set; }

    /// <summary>Fastest comfortable speed through it, m/s (infinity when nothing limits it).</summary>
    public float MaxSpeed { get; internal set; }
}

/// <summary>
/// The lanes and connectors cars drive on, built from a RoadNetwork. Each road has its type's lanes in each
/// direction (right-hand traffic), plus any turn pockets. Lanes stop JoinRadius short of Nodes with 2+ roads, where
/// connectors join them; at road ends they run right to the Node. Intersections connect lanes by turn
/// (MILESTONE_4 section 4.4); flow nodes by position (section 4.5).
/// </summary>
public sealed class LaneGraph
{
    public const float LateralAccel = 2.5f;          // m/s², about 0.25 g: comfortable sideways in a turn or bend
    public const float UncontrolledSpeedMph = 15;    // most anyone drives through an uncontrolled intersection
    const float StraightDegrees = 30;                // turns gentler than this count as straight on
    const float OppositeDegrees = 150;               // roads this far apart at a Node face each other
    const float PassingClearance = 2.2f;             // meters between the paths of two cars passing each other
    const float MinLaneLength = 1;                   // meters; a very short road between wide Nodes keeps this much lane

    readonly Dictionary<LaneId, Lane> lanes = [];
    readonly Dictionary<LinkId, List<Lane>> links = [];
    readonly Dictionary<LaneId, List<Connector>> from = [];
    readonly Dictionary<int, List<Connector>> atNode = [];
    readonly Dictionary<(int, int), Priority> conflicts = [];
    readonly Dictionary<int, List<Connector>> conflictsOf = [];
    readonly Dictionary<(int, int), float> meets = [];
    readonly HashSet<(int, int)> oppositeLeft = [];
    readonly Dictionary<LaneId, List<Connector>> into = [];
    readonly Dictionary<int, IReadOnlyList<SignalPhase>> signals = [];
    int nextConnectorId = 1;

    public IReadOnlyDictionary<LaneId, Lane> Lanes => lanes;

    /// <summary>A direction's lanes, left to right (pockets included).</summary>
    public IReadOnlyList<Lane> LanesOf(LinkId link) => links.TryGetValue(link, out var list) ? list : [];

    public bool HasLink(LinkId link) => links.ContainsKey(link);

    /// <summary>Length of a link's through lanes, for routing.</summary>
    public float LinkLength(LinkId link) => LanesOf(link).First(l => l.Pocket == Pockets.None).Length;

    /// <summary>The automatic plan of each Node with a traffic light.</summary>
    public IReadOnlyDictionary<int, IReadOnlyList<SignalPhase>> Signals => signals;

    public IReadOnlyList<Connector> ConnectorsAt(int nodeId) => atNode.TryGetValue(nodeId, out var list) ? list : [];

    public IReadOnlyList<Connector> From(LaneId lane) => from.TryGetValue(lane, out var list) ? list : [];

    /// <summary>Connectors that lead into a lane, for looking upstream.</summary>
    public IReadOnlyList<Connector> Into(LaneId lane) => into.TryGetValue(lane, out var list) ? list : [];

    /// <summary>Links reachable from the end of this one.</summary>
    public IEnumerable<LinkId> NextLinks(LinkId link) => LanesOf(link).SelectMany(l => From(l.Id)).Select(c => c.To.Link).Distinct();

    /// <summary>Whether the lane has a connector into that link: the strategic layer's target lane test.</summary>
    public bool Serves(LaneId lane, LinkId next) => From(lane).Any(c => c.To.Link == next);

    /// <summary>The lane beside this one (side −1 left, +1 right) in the same direction, or null.</summary>
    public Lane? Neighbor(LaneId lane, int side) => lanes.GetValueOrDefault(lane with { Index = lane.Index + side });

    /// <summary>Connectors at the same Node that cross this one or end in the same lane.</summary>
    public IReadOnlyList<Connector> ConflictsOf(Connector connector) => conflictsOf.TryGetValue(connector.Id, out var list) ? list : [];

    public Priority Who(Connector a, Connector b) => conflicts.TryGetValue((a.Id, b.Id), out Priority p) ? p : Priority.Equal;

    /// <summary>Distance along `a` to where it first meets conflicting connector `b` (its end if they only share an exit lane).</summary>
    public float MeetAlong(Connector a, Connector b) => meets.TryGetValue((a.Id, b.Id), out float d) ? d : a.Length;

    /// <summary>`a` turns left across `b`, which comes from the opposite approach and doesn't turn left.</summary>
    public bool OppositeLeft(Connector a, Connector b) => oppositeLeft.Contains((a.Id, b.Id));

    /// <summary>
    /// The segments a car in `lane` drives if it stays in its lane: the lane, then the connector into links[index + 1]
    /// and that lane, and so on while each lane has a connector into the next link.
    /// </summary>
    public List<Segment> Path(Lane lane, IReadOnlyList<LinkId> route, int index)
    {
        var path = new List<Segment> { lane };
        for (int k = index + 1; k < route.Count; k++)
        {
            int at = lane.Id.Index;
            Connector? next = From(lane.Id).Where(c => c.To.Link == route[k]).MinBy(c => Math.Abs(c.To.Index - at));
            if (next is null)
                break;
            lane = lanes[next.To];
            path.Add(next);
            path.Add(lane);
        }
        return path;
    }

    /// <summary>The same lane or connector (by its ids) in this graph, or null.</summary>
    public Segment? Find(Segment segment) => segment switch
    {
        Lane lane => lanes.GetValueOrDefault(lane.Id),
        Connector c => ConnectorsAt(c.NodeId).FirstOrDefault(x => x.From == c.From && x.To == c.To),
        _ => null,
    };

    /// <summary>The direction of a road that drives into / out of a Node (it may have no lanes: see HasLink).</summary>
    public static LinkId In(RoadNetwork network, int roadId, int nodeId) => new(roadId, network.Roads[roadId].NodeB == nodeId);

    public static LinkId Out(RoadNetwork network, int roadId, int nodeId) => new(roadId, network.Roads[roadId].NodeA == nodeId);

    public static LaneGraph Build(RoadNetwork network)
    {
        var graph = new LaneGraph();
        foreach (Road road in network.Roads.Values)
            graph.BuildLanes(network, road);
        foreach (int nodeId in network.Nodes.Keys)
            if (network.RoadsAt(nodeId).Count >= 2)
                graph.BuildNode(network, nodeId);
        return graph;
    }

    void BuildLanes(RoadNetwork network, Road road)
    {
        var (forward, backward) = RoadTypes.LanesEachWay(road);
        float width = road.Width / (forward + backward);
        foreach (bool isForward in new[] { true, false })
        {
            int count = isForward ? forward : backward;
            if (count == 0)
                continue;
            Pockets pockets = isForward ? road.PocketsAtB : road.PocketsAtA;
            var list = new List<Lane>();
            if (pockets.HasFlag(Pockets.Left))
                list.Add(BuildLane(network, road, new(road.Id, isForward, -1), width, Pockets.Left));
            for (int i = 0; i < count; i++)
                list.Add(BuildLane(network, road, new(road.Id, isForward, i), width, Pockets.None));
            if (pockets.HasFlag(Pockets.Right))
                list.Add(BuildLane(network, road, new(road.Id, isForward, count), width, Pockets.Right));
            links[new(road.Id, isForward)] = list;
            foreach (Lane lane in list)
                lanes[lane.Id] = lane;
        }
    }

    /// <summary>Sideways from the centerline (right of A → B is positive) of a lane's center.</summary>
    static float Offset(Road road, LaneId id, float laneWidth)
    {
        var (forward, backward) = RoadTypes.LanesEachWay(road);
        return id.Forward
            ? -road.Width / 2 + (backward + id.Index + 0.5f) * laneWidth
            : road.Width / 2 - (forward + id.Index + 0.5f) * laneWidth;
    }

    static Lane BuildLane(RoadNetwork network, Road road, LaneId id, float laneWidth, Pockets pocket)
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
        float start = trimA, end = length - trimB;
        if (pocket != Pockets.None) // only the last PocketLength before the Node it leads into
            (start, end) = id.Forward ? (Math.Max(start, end - road.PocketLength), end) : (start, Math.Min(end, start + road.PocketLength));

        var slice = Polyline.Slice(line, start, end);
        float offset = Offset(road, id, laneWidth);
        var points = slice.Select(p => p.Point + offset * curve.RightNormal(p.T)).ToArray();
        var along = new float[slice.Count];
        along[0] = start;
        for (int i = 1; i < slice.Count; i++)
            along[i] = along[i - 1] + Vector2.Distance(slice[i - 1].Point, slice[i].Point);
        if (!id.Forward)
        {
            Array.Reverse(points);
            Array.Reverse(along);
        }
        var lane = new Lane(id, points, along, id.Forward ? road.NodeA : road.NodeB, id.Forward ? road.NodeB : road.NodeA, pocket);
        lane.Signs = [.. network.Signs.Values.Where(s => s.RoadId == road.Id && s.Forward == id.Forward)
            .Select(s => (Along: curve.SplitAt(s.T).First.Length, s.Limit))
            .Where(s => lane.Covers(s.Along))
            .Select(s => (Distance: lane.FromAlong(s.Along), s.Limit))
            .OrderBy(s => s.Distance)];
        return lane;
    }

    static float Trim(RoadNetwork network, int nodeId) => network.RoadsAt(nodeId).Count >= 2 ? network.JoinRadius(nodeId) : 0;

    void BuildNode(RoadNetwork network, int nodeId)
    {
        var roads = network.RoadsAt(nodeId);
        var ins = roads.Select(r => In(network, r, nodeId)).Where(links.ContainsKey).ToList();
        var outs = roads.Select(r => Out(network, r, nodeId)).Where(links.ContainsKey).ToList();
        var list = atNode[nodeId] = [];
        NodeKind kind = network.KindOf(nodeId);
        switch (kind)
        {
            case NodeKind.Intersection:
                foreach (LinkId i in ins)
                    foreach (LinkId o in outs.Where(o => o.RoadId != i.RoadId))
                        AddIntersectionMovement(network, nodeId, i, o, list);
                FindConflicts(network, nodeId, list);
                break;
            case NodeKind.Flow when roads.Count == 2:
                foreach (LinkId i in ins)
                    foreach (LinkId o in outs.Where(o => o.RoadId != i.RoadId))
                        AddJoint(network, nodeId, i, o, list);
                break;
            case NodeKind.Flow when outs.Count == 1:
                AddMerge(network, nodeId, ins, outs[0], list);
                break;
            case NodeKind.Flow:
                AddDiverge(network, nodeId, ins[0], outs, list);
                break;
        }
        foreach (Connector c in list)
            c.Sign = network.Roads[c.From.RoadId].SignInto(nodeId);
        if (network.Nodes[nodeId].Signal is not null)
        {
            var plan = SignalPlan.Automatic(network, this, nodeId);
            signals[nodeId] = plan;
            foreach (Connector c in list)
                c.Phase = plan.FindIndex(p => p.Roads.Contains(c.From.RoadId));
            return;
        }
        // Uncontrolled intersections cap everyone; with signs, only the signed approaches (priority roads keep road speed).
        bool signed = list.Any(c => c.Sign != JunctionSign.None);
        if (kind == NodeKind.Intersection)
            foreach (Connector c in list.Where(c => !signed || c.Sign != JunctionSign.None))
                c.MaxSpeed = MathF.Min(c.MaxSpeed, Units.MphToMetersPerSecond(UncontrolledSpeedMph));
    }

    /// <summary>Signed angle turned going from road `a` into the Node and out along road `b` (y-down: positive is right).</summary>
    static float TurnAngle(RoadNetwork network, int nodeId, LinkId a, LinkId b)
    {
        Vector2 into = -network.DirectionFrom(a.RoadId, nodeId), outOf = network.DirectionFrom(b.RoadId, nodeId);
        return MathF.Atan2(Polyline.Cross(into, outOf), Vector2.Dot(into, outOf));
    }

    static Turn TurnOf(float angle) => MathF.Abs(angle) < StraightDegrees * MathF.PI / 180 ? Turn.Straight : angle > 0 ? Turn.Right : Turn.Left;

    List<Lane> Through(LinkId link) => [.. LanesOf(link).Where(l => l.Pocket == Pockets.None)];

    /// <summary>Lefts from lane 0 (or only the left pocket), rights from the rightmost lane (or only the right pocket),
    /// straight on from every through lane. Lefts land in lane 0, rights in the rightmost lane, straight keeps position.</summary>
    void AddIntersectionMovement(RoadNetwork network, int nodeId, LinkId inLink, LinkId outLink, List<Connector> list)
    {
        Turn turn = TurnOf(TurnAngle(network, nodeId, inLink, outLink));
        var through = Through(inLink);
        var exit = Through(outLink);
        Lane? leftPocket = LanesOf(inLink).FirstOrDefault(l => l.Pocket == Pockets.Left);
        Lane? rightPocket = LanesOf(inLink).FirstOrDefault(l => l.Pocket == Pockets.Right);
        switch (turn)
        {
            case Turn.Left:
                Add(list, nodeId, leftPocket ?? through[0], exit[0], turn, true);
                break;
            case Turn.Right:
                Add(list, nodeId, rightPocket ?? through[^1], exit[^1], turn, true);
                break;
            default:
                for (int i = 0; i < through.Count; i++)
                    Add(list, nodeId, through[i], exit[Math.Min(i, exit.Count - 1)], turn, true);
                break;
        }
    }

    /// <summary>Lanes matched from the left. Extra incoming lanes end here (a lane drop); extra outgoing lanes are all
    /// fed from the rightmost incoming lane (a lane add).</summary>
    void AddJoint(RoadNetwork network, int nodeId, LinkId inLink, LinkId outLink, List<Connector> list)
    {
        Turn turn = TurnOf(TurnAngle(network, nodeId, inLink, outLink));
        var through = Through(inLink);
        var exit = Through(outLink);
        for (int i = 0; i < Math.Min(through.Count, exit.Count); i++)
            Add(list, nodeId, through[i], exit[i], turn, false);
        for (int j = through.Count; j < exit.Count; j++)
            Add(list, nodeId, through[^1], exit[j], turn, false);
    }

    /// <summary>
    /// Several one-way roads into one. The straightest is the main road; side roads' lanes are stacked on their side
    /// of it. The main road keeps its lanes, aligned to the side away from the ramps; ramp lanes take the outgoing
    /// lanes left on their side, or join the outermost one and yield to the main road. At a traffic light the roads take
    /// turns, so ramps that don't get lanes of their own use all of the outgoing ones, from their side.
    /// </summary>
    void AddMerge(RoadNetwork network, int nodeId, List<LinkId> ins, LinkId outLink, List<Connector> list)
    {
        var angles = ins.ToDictionary(i => i, i => TurnAngle(network, nodeId, i, outLink));
        LinkId main = ins.MinBy(i => MathF.Abs(angles[i]));
        // Left to right across the road: a ramp from the right turns right to join it (positive angle).
        var stack = ins.OrderBy(i => i == main ? 0 : angles[i]).ToList();
        var stacked = stack.SelectMany(i => Through(i).Select(lane => (Link: i, Lane: lane))).ToList();
        var exit = Through(outLink);
        int left = stack.TakeWhile(i => i != main).Sum(i => Through(i).Count);
        int mainCount = Through(main).Count, right = stacked.Count - left - mainCount;
        int shift = Math.Clamp(exit.Count - mainCount - right, 0, left) - left;
        bool light = network.Nodes[nodeId].Signal is not null, takeTurns = light && stacked.Count > exit.Count;
        var added = new List<Connector>();
        for (int s = 0; s < stacked.Count; s++)
        {
            var (link, lane) = stacked[s];
            int to = !takeTurns || link == main ? s + shift : angles[link] < 0 ? lane.Id.Index : exit.Count - Through(link).Count + lane.Id.Index;
            added.Add(Add(list, nodeId, lane, exit[Math.Clamp(to, 0, exit.Count - 1)], TurnOf(angles[link]), false));
        }
        for (int j = stacked.Count + shift; j < exit.Count; j++)
            added.Add(Add(list, nodeId, stacked[^1].Lane, exit[j], TurnOf(angles[stacked[^1].Link]), false));
        if (light)
        {
            FindConflicts(network, nodeId, list);
            return;
        }

        foreach (Connector a in added)
            foreach (Connector b in added.Where(b => b.To == a.To && b.From.Link != a.From.Link))
            {
                a.Merging = a.From.Link != main; // the main road never waits (or reserves): it doesn't yield
                conflicts[(a.Id, b.Id)] = a.From.Link == main ? Priority.First : b.From.Link == main ? Priority.Second : Priority.Equal;
                AddConflict(a, b);
            }
    }

    /// <summary>One one-way road into several: the mirror of a merge. The straightest road is the main one; side roads
    /// take the incoming lanes on their side, or share the outermost one (an option lane).</summary>
    void AddDiverge(RoadNetwork network, int nodeId, LinkId inLink, List<LinkId> outs, List<Connector> list)
    {
        var angles = outs.ToDictionary(o => o, o => TurnAngle(network, nodeId, inLink, o));
        LinkId main = outs.MinBy(o => MathF.Abs(angles[o]));
        var stack = outs.OrderBy(o => o == main ? 0 : angles[o]).ToList(); // left to right: an exit to the right turns right
        var stacked = stack.SelectMany(o => Through(o).Select(lane => (Link: o, Lane: lane))).ToList();
        var through = Through(inLink);
        int left = stack.TakeWhile(o => o != main).Sum(o => Through(o).Count);
        int mainCount = Through(main).Count, right = stacked.Count - left - mainCount;
        int shift = Math.Clamp(through.Count - mainCount - right, 0, left) - left;
        for (int s = 0; s < stacked.Count; s++)
            Add(list, nodeId, through[Math.Clamp(s + shift, 0, through.Count - 1)], stacked[s].Lane, TurnOf(angles[stacked[s].Link]), false);
    }

    Connector Add(List<Connector> list, int nodeId, Lane inLane, Lane outLane, Turn turn, bool atIntersection)
    {
        var c = BuildConnector(nextConnectorId++, nodeId, inLane, outLane, turn, atIntersection);
        list.Add(c);
        if (!from.TryGetValue(c.From, out var fromList))
            from[c.From] = fromList = [];
        fromList.Add(c);
        if (!into.TryGetValue(c.To, out var intoList))
            into[c.To] = intoList = [];
        intoList.Add(c);
        return c;
    }

    static Connector BuildConnector(int id, int nodeId, Lane inLane, Lane outLane, Turn turn, bool atIntersection)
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
        var connector = new Connector(id, nodeId, inLane.Id, outLane.Id, points, turn, atIntersection);
        float angle = MathF.Abs(MathF.Atan2(Polyline.Cross(d0, d1), Vector2.Dot(d0, d1)));
        float radius = angle > 1e-3f ? connector.Length / angle : float.PositiveInfinity;
        connector.MaxSpeed = MathF.Sqrt(LateralAccel * radius);
        return connector;
    }

    void FindConflicts(RoadNetwork network, int nodeId, List<Connector> list)
    {
        foreach (Connector a in list)
            foreach (Connector b in list)
            {
                if (a.Id == b.Id || a.From == b.From || !(a.To == b.To || Meet(a, b) is not null || LeftsTooClose(network, nodeId, a, b)))
                    continue;
                conflicts[(a.Id, b.Id)] = Decide(network, nodeId, a, b);
                AddConflict(a, b);
                if (a.Turn == Turn.Left && b.Turn != Turn.Left && Opposite(network, nodeId, a.From.RoadId, b.From.RoadId))
                    oppositeLeft.Add((a.Id, b.Id));
            }
    }

    /// <summary>Opposite left turns whose paths pass each other without crossing, but too close for two cars.</summary>
    static bool LeftsTooClose(RoadNetwork network, int nodeId, Connector a, Connector b) =>
        a.Turn == Turn.Left && b.Turn == Turn.Left && Opposite(network, nodeId, a.From.RoadId, b.From.RoadId)
        && a.Points.Any(p => b.Points.Any(q => Vector2.Distance(p, q) < PassingClearance));

    void AddConflict(Connector a, Connector b)
    {
        if (!conflictsOf.TryGetValue(a.Id, out var others))
            conflictsOf[a.Id] = others = [];
        others.Add(b);
        if (Meet(a, b) is float d)
            meets[(a.Id, b.Id)] = d;
    }

    /// <summary>Distance along `a` to the first point where it crosses `b`, or null if they don't cross.</summary>
    static float? Meet(Connector a, Connector b)
    {
        float along = 0;
        for (int i = 1; i < a.Points.Length; i++)
        {
            for (int j = 1; j < b.Points.Length; j++)
                if (Polyline.SegmentsMeet(a.Points[i - 1], a.Points[i], b.Points[j - 1], b.Points[j], out float s, out _))
                    return along + s * Vector2.Distance(a.Points[i - 1], a.Points[i]);
            along += Vector2.Distance(a.Points[i - 1], a.Points[i]);
        }
        return null;
    }

    /// <summary>The two roads face each other across the Node.</summary>
    internal static bool Opposite(RoadNetwork network, int nodeId, int roadA, int roadB) =>
        Polyline.AngleBetween(network.DirectionFrom(roadA, nodeId), network.DirectionFrom(roadB, nodeId)) > OppositeDegrees * MathF.PI / 180;

    /// <summary>Opposite approaches: a left turn yields to the other. Otherwise yield to the car coming from the right.</summary>
    static Priority Decide(RoadNetwork network, int nodeId, Connector a, Connector b)
    {
        Vector2 leaveA = network.DirectionFrom(a.From.RoadId, nodeId), leaveB = network.DirectionFrom(b.From.RoadId, nodeId);
        if (Opposite(network, nodeId, a.From.RoadId, b.From.RoadId))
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
