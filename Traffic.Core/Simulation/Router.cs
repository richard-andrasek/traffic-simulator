using System.Numerics;

namespace Traffic.Core;

/// <summary>A* over links (road directions). Cost is distance; the heuristic is straight-line distance.</summary>
public static class Router
{
    /// <summary>Links from the start link to one ending at the destination Node, or null if unreachable.</summary>
    public static List<LinkId>? Route(LaneGraph graph, LinkId start, int destinationNode, Vector2 destination)
    {
        var cost = new Dictionary<LinkId, float> { [start] = 0 };
        var cameFrom = new Dictionary<LinkId, LinkId>();
        var open = new PriorityQueue<LinkId, float>();
        open.Enqueue(start, 0);
        while (open.TryDequeue(out LinkId link, out _))
        {
            if (graph.LanesOf(link)[0].ToNode == destinationNode)
            {
                var route = new List<LinkId> { link };
                while (cameFrom.TryGetValue(link, out LinkId previous))
                    route.Add(link = previous);
                route.Reverse();
                return route;
            }
            foreach (LinkId next in graph.NextLinks(link))
            {
                float g = cost[link] + graph.LinkLength(next);
                if (cost.TryGetValue(next, out float known) && known <= g)
                    continue;
                cost[next] = g;
                cameFrom[next] = link;
                open.Enqueue(next, g + Vector2.Distance(graph.LanesOf(next)[0].Points[^1], destination));
            }
        }
        return null;
    }

    /// <summary>Total length of a route's links.</summary>
    public static float Length(LaneGraph graph, IEnumerable<LinkId> route) => route.Sum(graph.LinkLength);
}
