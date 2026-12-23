using System.Numerics;
using Traffic.Core;
using static Traffic.Core.Tests.TestMaps;

namespace Traffic.Core.Tests;

public class LaneGraphTests
{
    [Fact]
    public void LanesSitAQuarterWidthRightOfTheCenterline()
    {
        var net = Straight(100);
        var graph = LaneGraph.Build(net);
        Road road = net.Roads.Values.Single();
        float quarter = road.Width / 4;
        Lane forward = graph.Lanes[new(road.Id, true, 0)], backward = graph.Lanes[new(road.Id, false, 0)];
        Assert.True(Vector2.Distance(new Vector2(0, quarter), forward.Points[0]) < 1e-4f);       // driving toward +x, right is +y (y-down)
        Assert.True(Vector2.Distance(new Vector2(100, -quarter), backward.Points[0]) < 1e-4f);  // driving back toward -x, right is -y
        Assert.Equal(100, forward.Length, 3);                           // road ends: lanes run right to the Node
    }

    [Fact]
    public void LanesStopShortOfIntersections()
    {
        var net = Cross();
        var graph = LaneGraph.Build(net);
        int center = NodeAt(net, 0, 0);
        float radius = net.JoinRadius(center);
        foreach (int roadId in net.RoadsAt(center))
            Assert.Equal(200 - radius, graph.LanesOf(LaneGraph.In(net, roadId, center))[0].Length, 2);
    }

    [Fact]
    public void FourWayHasTwelveConnectorsAndJointHasTwo()
    {
        var net = Cross();
        Assert.Equal(12, LaneGraph.Build(net).ConnectorsAt(NodeAt(net, 0, 0)).Count);

        var bend = new RoadNetwork();
        Assert.Null(NetworkEditor.AddRoad(bend, Free(0, 0), Free(100, 0), out int end));
        Assert.Null(NetworkEditor.AddRoad(bend, new RoadAnchor.AtNode(end), Free(100, 100), out _));
        Assert.Equal(2, LaneGraph.Build(bend).ConnectorsAt(end).Count);
    }

    /// <summary>The connector at the + intersection from the road toward `from` to the road toward `to`.</summary>
    static Connector Move(RoadNetwork net, LaneGraph graph, Vector2 from, Vector2 to)
    {
        int center = NodeAt(net, 0, 0);
        int RoadToward(Vector2 d) => net.RoadsAt(center).Single(r => Vector2.Dot(net.DirectionFrom(r, center), d) > 0.9f);
        return graph.ConnectorsAt(center).Single(c => c.From.RoadId == RoadToward(from) && c.To.RoadId == RoadToward(to));
    }

    static readonly Vector2 North = new(0, -1), South = new(0, 1), East = new(1, 0), West = new(-1, 0);

    [Fact]
    public void ConflictsAndPriorities()
    {
        var net = Cross();
        var graph = LaneGraph.Build(net);
        Connector northbound = Move(net, graph, South, North), eastbound = Move(net, graph, West, East);
        Connector southRight = Move(net, graph, South, East), westbound = Move(net, graph, East, West);
        Connector southLeft = Move(net, graph, South, West), southbound = Move(net, graph, North, South);

        Assert.Equal(Turn.Straight, northbound.Turn);
        Assert.Equal(Turn.Right, southRight.Turn);
        Assert.Equal(Turn.Left, southLeft.Turn);

        Assert.Contains(eastbound, graph.ConflictsOf(northbound));     // crossing
        Assert.Contains(eastbound, graph.ConflictsOf(southRight));     // both end in the eastbound lane
        Assert.DoesNotContain(southLeft, graph.ConflictsOf(northbound)); // same lane: just following
        Assert.DoesNotContain(southbound, graph.ConflictsOf(northbound)); // opposite straights don't meet

        // Going north, traffic from the east (westbound) is on the right and has priority; eastbound yields to northbound.
        Assert.Equal(Priority.Second, graph.Who(northbound, westbound));
        Assert.Equal(Priority.First, graph.Who(northbound, eastbound));
        // A left turn yields to the opposite straight.
        Assert.Equal(Priority.Second, graph.Who(southLeft, southbound));
        Assert.Equal(Priority.First, graph.Who(southbound, southLeft));
    }

    [Fact]
    public void TurnSpeeds()
    {
        var net = Cross();
        var graph = LaneGraph.Build(net);
        Assert.InRange(Units.MetersPerSecondToMph(Move(net, graph, South, East).MaxSpeed), 5, 12);
        Assert.Equal(LaneGraph.UncontrolledSpeedMph, Units.MetersPerSecondToMph(Move(net, graph, South, North).MaxSpeed), 3);

        var joint = Straight(200);
        Assert.Null(NetworkEditor.SplitRoad(joint, joint.Roads.Keys.Single(), 0.5f, out int middle));
        Assert.All(LaneGraph.Build(joint).ConnectorsAt(middle), c => Assert.Equal(float.PositiveInfinity, c.MaxSpeed));
    }

    [Fact]
    public void SignsLandOnTheirLane()
    {
        var net = Straight(100);
        int road = net.Roads.Keys.Single();
        Assert.Null(NetworkEditor.AddSign(net, road, 0.25f, false, Units.MphToMetersPerSecond(25), out _));
        var graph = LaneGraph.Build(net);
        Assert.Empty(graph.Lanes[new(road, true, 0)].Signs);
        var (distance, limit) = Assert.Single(graph.Lanes[new(road, false, 0)].Signs);
        Assert.Equal(75, distance, 1);
        Assert.Equal(25, Units.MetersPerSecondToMph(limit), 3);
    }

    static int RoadFrom(RoadNetwork net, int node, float x, float y) =>
        net.RoadsAt(node).Single(id => Vector2.Distance(net.Nodes[net.Roads[id].OtherEnd(node)].Position, new(x, y)) < 0.01f);

    [Fact]
    public void ConnectorsTakeTheirApproachSignAndPriorityRoadsLoseTheJunctionCap()
    {
        var net = Cross();
        int center = NodeAt(net, 0, 0);
        Connector EastStraight(LaneGraph g) => g.ConnectorsAt(center).Single(c => c.From.RoadId == RoadFrom(net, center, -200, 0) && c.Turn == Turn.Straight);
        float cap = Units.MphToMetersPerSecond(LaneGraph.UncontrolledSpeedMph);
        Assert.Equal(cap, EastStraight(LaneGraph.Build(net)).MaxSpeed, 3); // uncontrolled: everyone capped

        int north = RoadFrom(net, center, 0, -200), south = RoadFrom(net, center, 0, 200);
        Assert.Null(NetworkEditor.SetJunctionSign(net, north, center, JunctionSign.Stop));
        Assert.Null(NetworkEditor.SetJunctionSign(net, south, center, JunctionSign.Yield));
        var graph = LaneGraph.Build(net);
        Assert.True(EastStraight(graph).MaxSpeed > 2 * cap);              // the main road drives through
        Assert.All(graph.ConnectorsAt(center).Where(c => c.From.RoadId == north), c => Assert.Equal(JunctionSign.Stop, c.Sign));
        Assert.All(graph.ConnectorsAt(center).Where(c => c.From.RoadId == south), c => Assert.Equal(JunctionSign.Yield, c.Sign));
        Assert.All(graph.ConnectorsAt(center).Where(c => c.From.RoadId == north), c => Assert.True(c.MaxSpeed <= cap + 1e-3f));
    }

    [Fact]
    public void LeftTurnsAreMarkedAgainstOncomingTrafficOnly()
    {
        var net = Cross();
        int center = NodeAt(net, 0, 0);
        var graph = LaneGraph.Build(net);
        int west = RoadFrom(net, center, -200, 0), east = RoadFrom(net, center, 200, 0);
        var at = graph.ConnectorsAt(center);
        Connector left = at.Single(c => c.From.RoadId == west && c.Turn == Turn.Left);
        Connector oncomingStraight = at.Single(c => c.From.RoadId == east && c.Turn == Turn.Straight);
        Connector oncomingLeft = at.Single(c => c.From.RoadId == east && c.Turn == Turn.Left);
        Assert.True(graph.OppositeLeft(left, oncomingStraight));
        Assert.False(graph.OppositeLeft(oncomingStraight, left));
        Assert.False(graph.OppositeLeft(left, oncomingLeft));
        Assert.All(graph.ConflictsOf(left).Where(c => graph.Lanes[c.From].Link.RoadId != east), c => Assert.False(graph.OppositeLeft(left, c)));
        Assert.InRange(graph.MeetAlong(left, oncomingStraight), 0.1f, left.Length - 0.1f);
        Assert.Contains(left, graph.Into(left.To));
    }

    [Fact]
    public void ALightGivesConnectorsTheirPhaseAndNoSpeedCap()
    {
        var net = Cross();
        int center = NodeAt(net, 0, 0);
        Assert.All(LaneGraph.Build(net).ConnectorsAt(center), c => Assert.Null(c.Phase));
        Assert.Null(NetworkEditor.SetSignal(net, center, true));
        var graph = LaneGraph.Build(net);
        Assert.Equal(12, MarkingLayout.SignalHeads(graph).Count() * 3); // one head per approach lane, three ways on from each
        Connector west = Move(net, graph, West, East), east = Move(net, graph, East, West), north = Move(net, graph, North, South);
        Assert.Equal((0, 0, 1), (west.Phase, east.Phase, north.Phase));
        Assert.Equal(float.PositiveInfinity, west.MaxSpeed);
    }
}
