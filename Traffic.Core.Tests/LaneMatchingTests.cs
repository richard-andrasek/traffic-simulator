using System.Numerics;
using Traffic.Core;
using static Traffic.Core.Tests.TestMaps;

namespace Traffic.Core.Tests;

public class LaneMatchingTests
{
    const float Foot = Units.MetersPerFoot;

    static int Add(RoadNetwork net, RoadAnchor from, RoadAnchor to, RoadType type, int lanes = 2)
    {
        Assert.Null(NetworkEditor.AddRoad(net, from, to, out int end, type));
        if (type == RoadType.OneWay)
            Assert.Null(NetworkEditor.SetLaneCount(net, net.Roads.Keys.Max(), lanes));
        return end;
    }

    static RoadAnchor At(int node) => new RoadAnchor.AtNode(node);

    [Fact]
    public void LanesAreSpreadAcrossTheRoad()
    {
        var net = new RoadNetwork();
        Add(net, Free(0, 0), Free(100, 0), RoadType.TwoLane);
        int two = net.Roads.Keys.Single();
        Add(net, Free(0, 100), Free(100, 100), RoadType.OneWay, 3);
        int one = net.Roads.Keys.Max();
        var graph = LaneGraph.Build(net);
        // Two lane, 48 ft: forward lanes 6 and 18 ft right of the center line, backward ones mirrored.
        Assert.Equal(6, graph.Lanes[new(two, true, 0)].Points[0].Y / Foot, 2);
        Assert.Equal(18, graph.Lanes[new(two, true, 1)].Points[0].Y / Foot, 2);
        Assert.Equal(-18, graph.Lanes[new(two, false, 1)].Points[0].Y / Foot, 2);
        // One-way, 3 lanes, 38 ft: lane 0 on the left (−y when driving toward +x).
        Assert.Equal(-19 + 38f / 6, (graph.Lanes[new(one, true, 0)].Points[0].Y - 100) / Foot, 2);
        Assert.False(graph.HasLink(new(one, false)));
        Lane lane = graph.Lanes[new(two, false, 0)];
        Assert.Equal(70, lane.FromAlong(lane.Along(70)), 3);
        Assert.Equal(30, lane.Along(70), 3); // backward: 70 m along the lane is 30 m from Node A
    }

    [Fact]
    public void LanesAtAnIntersectionFollowTheirTurns()
    {
        var net = new RoadNetwork();
        Add(net, Free(-200, 0), Free(200, 0), RoadType.TwoLane);
        Add(net, Free(0, -200), Free(0, 200), RoadType.TwoLane);
        int center = NodeAt(net, 0, 0), west = net.RoadsAt(center).Single(r => net.DirectionFrom(r, center).X < -0.9f);
        var graph = LaneGraph.Build(net);
        var fromWest = graph.ConnectorsAt(center).Where(c => c.From.Link == LaneGraph.In(net, west, center)).ToList();
        Assert.All(fromWest.Where(c => c.Turn == Turn.Left), c => Assert.Equal((0, 0), (c.From.Index, c.To.Index)));
        Assert.All(fromWest.Where(c => c.Turn == Turn.Right), c => Assert.Equal((1, 1), (c.From.Index, c.To.Index)));
        Assert.Equal([0, 1], fromWest.Where(c => c.Turn == Turn.Straight).Select(c => c.From.Index).Order());
        Assert.Equal(4, fromWest.Count);

        // A left pocket takes over the left turn.
        Assert.Null(NetworkEditor.SetRoadType(net, west, RoadType.OneWay));
        if (net.Roads[west].NodeB != center)
            Assert.Null(NetworkEditor.ReverseRoad(net, west));
        Assert.Null(NetworkEditor.SetPockets(net, west, center, Pockets.Left));
        graph = LaneGraph.Build(net);
        Lane pocket = graph.Lanes[new(west, true, -1)];
        Assert.Equal(Pockets.Left, pocket.Pocket);
        Assert.InRange(pocket.Length / Foot, 149, 151);
        var left = graph.ConnectorsAt(center).Single(c => c.From.RoadId == west && c.Turn == Turn.Left);
        Assert.Equal(-1, left.From.Index);
    }

    [Fact]
    public void LanesEndOnTheRightWhereARoadNarrows()
    {
        var net = new RoadNetwork();
        int joint = Add(net, Free(0, 0), Free(200, 0), RoadType.TwoLane);
        Add(net, At(joint), Free(400, 0), RoadType.SingleLane);
        var graph = LaneGraph.Build(net);
        var connectors = graph.ConnectorsAt(joint);
        int wide = net.RoadsAt(joint).Single(r => net.Roads[r].Type == RoadType.TwoLane);
        Assert.Empty(graph.From(new(wide, true, 1)));                            // the right lane ends
        Assert.Single(graph.From(new(wide, true, 0)));
        Assert.Equal(2, connectors.Count(c => c.From.RoadId != wide));          // coming back, lane 0 feeds both
        Assert.Equal(NodeKind.Flow, net.KindOf(joint));
    }

    static (RoadNetwork Net, int Node, int Main, int Ramp, int Out) Merge(int outLanes)
    {
        var net = new RoadNetwork();
        int m = Add(net, Free(0, 0), Free(300, 0), RoadType.OneWay, 2);
        int main = net.Roads.Keys.Single();
        Add(net, At(m), Free(600, 0), RoadType.OneWay, outLanes);
        int outRoad = net.Roads.Keys.Max();
        // The ramp comes in from the right (+y is right when driving toward +x), 25° off the highway.
        Add(net, Free(300 - 200 * MathF.Cos(0.44f), 200 * MathF.Sin(0.44f)), At(m), RoadType.OneWay, 1);
        return (net, m, main, net.Roads.Keys.Max(), outRoad);
    }

    [Fact]
    public void ARampGetsItsOwnLaneWhenThereIsRoom()
    {
        var (net, m, main, ramp, outRoad) = Merge(3);
        Assert.Equal(NodeKind.Flow, net.KindOf(m));
        var graph = LaneGraph.Build(net);
        Assert.Equal([(main, 0, 0), (main, 1, 1), (ramp, 0, 2)], graph.ConnectorsAt(m).Select(c => (c.From.RoadId, c.From.Index, c.To.Index)).Order());
        Assert.All(graph.ConnectorsAt(m), c => Assert.False(c.Merging || c.AtIntersection));
    }

    [Fact]
    public void ARampYieldsWhenThereIsNoRoom()
    {
        var (net, m, main, ramp, _) = Merge(2);
        var graph = LaneGraph.Build(net);
        Connector fromRamp = graph.ConnectorsAt(m).Single(c => c.From.RoadId == ramp), fromMain = graph.ConnectorsAt(m).Single(c => c.From.RoadId == main && c.To.Index == 1);
        Assert.Equal(1, fromRamp.To.Index);
        Assert.True(fromRamp.Merging && !fromMain.Merging); // only the ramp yields
        Assert.Equal(Priority.Second, graph.Who(fromRamp, fromMain));
        Assert.Equal(Priority.First, graph.Who(fromMain, fromRamp));
        Assert.True(float.IsPositiveInfinity(fromMain.MaxSpeed)); // no 15 mph cap
    }

    [Fact]
    public void AnExitTakesTheRightLane()
    {
        var net = new RoadNetwork();
        int d = Add(net, Free(0, 0), Free(300, 0), RoadType.OneWay, 3);
        Add(net, At(d), Free(600, 0), RoadType.OneWay, 2);
        Add(net, At(d), Free(300 + 200 * MathF.Cos(0.44f), 200 * MathF.Sin(0.44f)), RoadType.OneWay, 1);
        int main = net.RoadsAt(d).Single(r => net.Roads[r].NodeB != d && net.Roads[r].OneWayLanes == 2);
        int exit = net.RoadsAt(d).Single(r => net.Roads[r].OneWayLanes == 1);
        var graph = LaneGraph.Build(net);
        var map = graph.ConnectorsAt(d).Select(c => (c.From.Index, c.To.RoadId)).Order().ToList();
        Assert.Equal([(0, main), (1, main), (2, exit)], map);

        // With only 2 lanes coming in, the right one serves both (an option lane).
        int incoming = net.RoadsAt(d).Single(r => net.Roads[r].NodeB == d);
        Assert.Null(NetworkEditor.SetLaneCount(net, incoming, 2));
        graph = LaneGraph.Build(net);
        Assert.Equal(2, graph.From(new(incoming, true, 1)).Count);
    }

    [Fact]
    public void BendsLimitSpeedButStraightRoadsDont()
    {
        var net = Straight(200);
        int road = net.Roads.Keys.Single();
        Assert.Empty(LaneGraph.Build(net).Lanes[new(road, true, 0)].CurveCaps);
        Assert.Null(NetworkEditor.MoveCurvePoint(net, road, new(100, 60)));
        var caps = LaneGraph.Build(net).Lanes[new(road, true, 0)].CurveCaps;
        Assert.NotEmpty(caps);
        Assert.All(caps, c => Assert.InRange(Units.MetersPerSecondToMph(c.MaxSpeed), 20, SpeedLimits.MaxMph));
    }
}
