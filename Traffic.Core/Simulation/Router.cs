using System.Numerics;

namespace Traffic.Core;

/// <summary>A* over lanes. Cost is distance (connector plus next lane); the heuristic is straight-line distance.</summary>
public static class Router
{
    /// <summary>Segments from the start lane to a lane ending at the destination Node, or null if unreachable.</summary>
    public static List<Segment>? Route(LaneGraph graph, LaneId start, int destinationNode, Vector2 destination)
    {
        var cost = new Dictionary<LaneId, float> { [start] = 0 };
        var cameBy = new Dictionary<LaneId, Connector>();
        var open = new PriorityQueue<LaneId, float>();
        open.Enqueue(start, 0);
        while (open.TryDequeue(out LaneId lane, out _))
        {
            if (graph.Lanes[lane].ToNode == destinationNode)
            {
                var route = new List<Segment> { graph.Lanes[lane] };
                while (cameBy.TryGetValue(lane, out Connector? c))
                {
                    route.Add(c);
                    lane = c.From;
                    route.Add(graph.Lanes[lane]);
                }
                route.Reverse();
                return route;
            }
            foreach (Connector c in graph.From(lane))
            {
                Lane next = graph.Lanes[c.To];
                float g = cost[lane] + c.Length + next.Length;
                if (cost.TryGetValue(next.Id, out float known) && known <= g)
                    continue;
                cost[next.Id] = g;
                cameBy[next.Id] = c;
                open.Enqueue(next.Id, g + Vector2.Distance(next.Points[^1], destination));
            }
        }
        return null;
    }
}
