using System.Numerics;

namespace Traffic.Core;

/// <summary>Nodes and roads. Only NetworkEditor and MapFile change it.</summary>
public sealed class RoadNetwork
{
    readonly Dictionary<int, Node> nodes = [];
    readonly Dictionary<int, Road> roads = [];
    readonly Dictionary<int, List<int>> roadsAt = [];
    readonly Dictionary<int, SpeedSign> signs = [];
    int nextNodeId = 1;
    int nextRoadId = 1;
    int nextSignId = 1;

    public IReadOnlyDictionary<int, Node> Nodes => nodes;
    public IReadOnlyDictionary<int, Road> Roads => roads;
    public IReadOnlyDictionary<int, SpeedSign> Signs => signs;

    /// <summary>Goes up by one on every edit. Views redraw and the File menu tracks unsaved changes with it.</summary>
    public long Version { get; private set; }

    public IReadOnlyList<int> RoadsAt(int nodeId) => roadsAt.TryGetValue(nodeId, out var list) ? list : [];

    public NodeKind KindOf(int nodeId)
    {
        var at = RoadsAt(nodeId);
        if (at.Count <= 1)
            return NodeKind.RoadEnd;
        if (at.Count == 2)
            return NodeKind.Flow;
        if (at.Any(id => roads[id].Type != RoadType.OneWay))
            return NodeKind.Intersection;
        int leadingIn = at.Count(id => roads[id].NodeB == nodeId);
        return leadingIn == 1 || leadingIn == at.Count - 1 ? NodeKind.Flow : NodeKind.Intersection;
    }

    /// <summary>Where stop and yield signs can go: intersections, joints and merges, not road ends or diverges,
    /// and not where a traffic light is.</summary>
    public bool TakesJunctionSigns(int nodeId) => nodes[nodeId].Signal is null && TakesControl(nodeId);

    bool TakesControl(int nodeId)
    {
        var at = RoadsAt(nodeId);
        return at.Count >= 2 && !(at.Count >= 3 && KindOf(nodeId) == NodeKind.Flow && at.Count(id => roads[id].NodeB == nodeId) == 1);
    }

    /// <summary>Traffic lights go on the same Nodes, if any road drives in.</summary>
    public bool TakesSignal(int nodeId) => TakesControl(nodeId) && ApproachesTo(nodeId).Any();

    /// <summary>The roads that drive into the Node: its approaches.</summary>
    public IEnumerable<Road> ApproachesTo(int nodeId) => RoadsAt(nodeId).Select(id => roads[id]).Where(r => r.DrivesInto(nodeId));

    /// <summary>Every approach has a stop sign.</summary>
    public bool IsAllWayStop(int nodeId) => TakesJunctionSigns(nodeId) && ApproachesTo(nodeId).ToList() is { Count: > 0 } a && a.All(r => r.SignInto(nodeId) == JunctionSign.Stop);

    public RoadCurve CurveOf(int roadId)
    {
        Road road = roads[roadId];
        return RoadCurve.Through(nodes[road.NodeA].Position, road.CurvePoint, nodes[road.NodeB].Position);
    }

    /// <summary>Unit direction the road leaves the Node in.</summary>
    public Vector2 DirectionFrom(int roadId, int nodeId)
    {
        RoadCurve curve = CurveOf(roadId);
        return roads[roadId].NodeA == nodeId ? curve.DirectionAt(0) : -curve.DirectionAt(1);
    }

    /// <summary>Half the widest road at the Node: the radius of the pavement disc that fills joints and intersections.</summary>
    public float JoinRadius(int nodeId) => RoadsAt(nodeId).Select(id => roads[id].Width).DefaultIfEmpty(0).Max() / 2;

    public RoadNetwork Clone()
    {
        var copy = new RoadNetwork { nextNodeId = nextNodeId, nextRoadId = nextRoadId, nextSignId = nextSignId, Version = Version };
        foreach (Node node in nodes.Values)
            copy.nodes.Add(node.Id, new Node(node.Id, node.Position, node.Elevation) { End = node.End, Signal = node.Signal });
        foreach (Road road in roads.Values)
            copy.roads.Add(road.Id, road.With(road.Id, road.NodeA, road.NodeB, road.CurvePoint));
        foreach (var (nodeId, list) in roadsAt)
            copy.roadsAt.Add(nodeId, [.. list]);
        foreach (SpeedSign sign in signs.Values)
            copy.signs.Add(sign.Id, sign);
        return copy;
    }

    /// <summary>Takes over an edited clone's contents as one new version.</summary>
    internal void ReplaceWith(RoadNetwork edited)
    {
        nodes.Clear();
        roads.Clear();
        roadsAt.Clear();
        signs.Clear();
        foreach (var (id, node) in edited.nodes) nodes.Add(id, node);
        foreach (var (id, sign) in edited.signs) signs.Add(id, sign);
        foreach (var (id, road) in edited.roads) roads.Add(id, road);
        foreach (var (id, list) in edited.roadsAt) roadsAt.Add(id, list);
        nextNodeId = edited.nextNodeId;
        nextRoadId = edited.nextRoadId;
        nextSignId = edited.nextSignId;
        Version++;
    }

    /// <summary>A null id takes the next free one; ids are never reused.</summary>
    internal Node AddNode(Vector2 position, int? id = null, float elevation = 0)
    {
        var node = new Node(id ?? nextNodeId, position, elevation);
        nodes.Add(node.Id, node);
        nextNodeId = Math.Max(nextNodeId, node.Id + 1);
        return node;
    }

    internal Road AddRoad(int nodeA, int nodeB, Vector2 curvePoint, RoadType type, float width, int? id = null) =>
        AddRoad(new Road(id ?? nextRoadId, nodeA, nodeB, curvePoint, type, width));

    /// <summary>A road with every property of `like`, but new ends and Curve point.</summary>
    internal Road AddRoadLike(Road like, int nodeA, int nodeB, Vector2 curvePoint) => AddRoad(like.With(nextRoadId, nodeA, nodeB, curvePoint));

    internal Road AddRoad(Road road)
    {
        roads.Add(road.Id, road);
        nextRoadId = Math.Max(nextRoadId, road.Id + 1);
        foreach (int nodeId in new[] { road.NodeA, road.NodeB })
        {
            if (!roadsAt.TryGetValue(nodeId, out var list))
                roadsAt[nodeId] = list = [];
            list.Add(road.Id);
        }
        return road;
    }

    /// <summary>Also removes the road's signs, and returns them so a split or merge can put them back.</summary>
    internal List<SpeedSign> RemoveRoad(int roadId)
    {
        Road road = roads[roadId];
        roads.Remove(roadId);
        roadsAt[road.NodeA].Remove(roadId);
        roadsAt[road.NodeB].Remove(roadId);
        var removed = signs.Values.Where(s => s.RoadId == roadId).ToList();
        foreach (SpeedSign sign in removed)
            signs.Remove(sign.Id);
        return removed;
    }

    /// <summary>Adds or replaces a sign. Id 0 takes the next free one.</summary>
    internal SpeedSign SetSign(SpeedSign sign)
    {
        if (sign.Id == 0)
            sign = sign with { Id = nextSignId };
        signs[sign.Id] = sign;
        nextSignId = Math.Max(nextSignId, sign.Id + 1);
        return sign;
    }

    internal void RemoveSign(int signId) => signs.Remove(signId);

    /// <summary>After every edit and load. Road ends get default values if they have none (a cul-de-sac's bulb end
    /// the cul-de-sac ones); other Nodes lose theirs. Pockets only stay on ends that are intersections and that the
    /// road type allows; stop and yield signs only on approaches into Nodes that take them.
    /// A light goes when its Node stops taking one; its greens reset when its number of phases changes. One-way roads only keep
    /// speed signs for their own direction.</summary>
    internal void Normalize()
    {
        foreach (Node node in nodes.Values)
        {
            node.End = KindOf(node.Id) != NodeKind.RoadEnd ? null
                : node.End ?? (RoadsAt(node.Id) is [int r] && roads[r] is { Type: RoadType.CulDeSac } road && road.NodeB == node.Id ? RoadEnd.CulDeSac : RoadEnd.Default);
            if (node.Signal is not null && !TakesSignal(node.Id))
                node.Signal = null;
            if (node.Signal is not null && SignalPlan.Phases(this, node.Id).Count is var phases && phases != node.Signal.Greens.Count)
                node.Signal = SignalSettings.Default(phases);
        }
        foreach (Road road in roads.Values)
        {
            road.PocketsAtA = Allowed(road, road.NodeA, road.PocketsAtA);
            road.PocketsAtB = Allowed(road, road.NodeB, road.PocketsAtB);
            foreach (int end in new[] { road.NodeA, road.NodeB })
                if (!TakesJunctionSigns(end) || !road.DrivesInto(end))
                    road.SetSignInto(end, JunctionSign.None);
        }
        foreach (SpeedSign sign in signs.Values.Where(s => !s.Forward && roads[s.RoadId].Type == RoadType.OneWay).ToList())
            signs.Remove(sign.Id);
    }

    Pockets Allowed(Road road, int nodeId, Pockets pockets) =>
        KindOf(nodeId) != NodeKind.Intersection ? Pockets.None
        : RoadTypes.CanHave(road.Type, pockets) ? pockets
        : pockets & Pockets.Right;

    internal void RemoveNode(int nodeId)
    {
        nodes.Remove(nodeId);
        roadsAt.Remove(nodeId);
    }
}
