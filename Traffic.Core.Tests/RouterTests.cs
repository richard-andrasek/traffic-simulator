using Traffic.Core;
using static Traffic.Core.Tests.TestMaps;

namespace Traffic.Core.Tests;

public class RouterTests
{
    [Fact]
    public void TakesTheShorterWayAroundABlock()
    {
        // A 100 x 300 rectangle with a road end sticking out at the bottom-left and top-right corners.
        var net = new RoadNetwork();
        Assert.Null(NetworkEditor.AddRoad(net, Free(0, 0), Free(100, 0), out int a));
        Assert.Null(NetworkEditor.AddRoad(net, new RoadAnchor.AtNode(a), Free(100, 300), out int b));
        Assert.Null(NetworkEditor.AddRoad(net, new RoadAnchor.AtNode(b), Free(0, 300), out int c));
        Assert.Null(NetworkEditor.AddRoad(net, new RoadAnchor.AtNode(c), new RoadAnchor.AtNode(NodeAt(net, 0, 0)), out _));
        Assert.Null(NetworkEditor.AddRoad(net, new RoadAnchor.AtNode(NodeAt(net, 0, 0)), Free(-100, 0), out int start));
        Assert.Null(NetworkEditor.AddRoad(net, new RoadAnchor.AtNode(a), Free(200, 0), out int goal));
        var graph = LaneGraph.Build(net);

        var route = Router.Route(graph, LaneGraph.Out(net, net.RoadsAt(start)[0], start), goal, net.Nodes[goal].Position);
        Assert.NotNull(route);
        // Straight along the bottom: start lane, connector, bottom road, connector, goal lane.
        Assert.Equal(5, route.Count);
        Assert.Equal(goal, ((Lane)route[^1]).ToNode);
    }

    [Fact]
    public void NeverUTurnsAndFailsWhenUnreachable()
    {
        var net = Straight(100);
        Assert.Null(NetworkEditor.AddRoad(net, Free(0, 100), Free(100, 100), out int island));
        var graph = LaneGraph.Build(net);
        int road = net.Roads.Values.First().Id;
        // Heading toward x=100 on a single road, it can't turn round to reach x=0.
        Assert.Null(Router.Route(graph, new(road, true), NodeAt(net, 0, 0), new(0, 0)));
        Assert.Null(Router.Route(graph, new(road, true), island, net.Nodes[island].Position));
        Assert.Single(Router.Route(graph, new(road, true), NodeAt(net, 100, 0), new(100, 0))!);
    }
}
