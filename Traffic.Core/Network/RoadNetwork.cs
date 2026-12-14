using System.Numerics;

namespace Traffic.Core;

/// <summary>Nodes and roads. Only NetworkEditor and MapFile change it.</summary>
public sealed class RoadNetwork
{
    readonly Dictionary<int, Node> nodes = [];
    readonly Dictionary<int, Road> roads = [];
    readonly Dictionary<int, List<int>> roadsAt = [];
    int nextNodeId = 1;
    int nextRoadId = 1;

    public IReadOnlyDictionary<int, Node> Nodes => nodes;
    public IReadOnlyDictionary<int, Road> Roads => roads;

    /// <summary>Goes up by one on every edit. Views redraw and the File menu tracks unsaved changes with it.</summary>
    public long Version { get; private set; }

    public IReadOnlyList<int> RoadsAt(int nodeId) => roadsAt.TryGetValue(nodeId, out var list) ? list : [];

    public NodeKind KindOf(int nodeId) => RoadsAt(nodeId).Count switch
    {
        <= 1 => NodeKind.RoadEnd,
        2 => NodeKind.Joint,
        _ => NodeKind.Intersection,
    };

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
        var copy = new RoadNetwork { nextNodeId = nextNodeId, nextRoadId = nextRoadId, Version = Version };
        foreach (Node node in nodes.Values)
            copy.nodes.Add(node.Id, new Node(node.Id, node.Position, node.Elevation));
        foreach (Road road in roads.Values)
            copy.roads.Add(road.Id, new Road(road.Id, road.NodeA, road.NodeB, road.CurvePoint, road.Type, road.Width));
        foreach (var (nodeId, list) in roadsAt)
            copy.roadsAt.Add(nodeId, [.. list]);
        return copy;
    }

    /// <summary>Takes over an edited clone's contents as one new version.</summary>
    internal void ReplaceWith(RoadNetwork edited)
    {
        nodes.Clear();
        roads.Clear();
        roadsAt.Clear();
        foreach (var (id, node) in edited.nodes) nodes.Add(id, node);
        foreach (var (id, road) in edited.roads) roads.Add(id, road);
        foreach (var (id, list) in edited.roadsAt) roadsAt.Add(id, list);
        nextNodeId = edited.nextNodeId;
        nextRoadId = edited.nextRoadId;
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

    internal Road AddRoad(int nodeA, int nodeB, Vector2 curvePoint, RoadType type, float width, int? id = null)
    {
        var road = new Road(id ?? nextRoadId, nodeA, nodeB, curvePoint, type, width);
        roads.Add(road.Id, road);
        nextRoadId = Math.Max(nextRoadId, road.Id + 1);
        foreach (int nodeId in new[] { nodeA, nodeB })
        {
            if (!roadsAt.TryGetValue(nodeId, out var list))
                roadsAt[nodeId] = list = [];
            list.Add(road.Id);
        }
        return road;
    }

    internal void RemoveRoad(int roadId)
    {
        Road road = roads[roadId];
        roads.Remove(roadId);
        roadsAt[road.NodeA].Remove(roadId);
        roadsAt[road.NodeB].Remove(roadId);
    }

    internal void RemoveNode(int nodeId)
    {
        nodes.Remove(nodeId);
        roadsAt.Remove(nodeId);
    }
}
