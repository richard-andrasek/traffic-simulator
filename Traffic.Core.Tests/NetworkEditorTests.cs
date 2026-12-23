using System.Numerics;
using Traffic.Core;
using static Traffic.Core.NetworkEditor;

namespace Traffic.Core.Tests;

public class NetworkEditorTests
{
    static RoadAnchor Free(float x, float y) => new RoadAnchor.Free(new Vector2(x, y));

    /// <summary>Adds a road that must be allowed; returns its end Node.</summary>
    static int Add(RoadNetwork net, RoadAnchor from, RoadAnchor to)
    {
        Assert.Null(AddRoad(net, from, to, out int end));
        return end;
    }

    static int NodeAt(RoadNetwork net, float x, float y) =>
        net.Nodes.Values.Single(n => Vector2.Distance(n.Position, new(x, y)) < 0.01f).Id;

    [Fact]
    public void FreeToFreeMakesTwoRoadEnds()
    {
        var net = new RoadNetwork();
        Add(net, Free(0, 0), Free(100, 0));
        Assert.Equal(2, net.Nodes.Count);
        Assert.Single(net.Roads);
        Assert.All(net.Nodes.Keys, id => Assert.Equal(NodeKind.RoadEnd, net.KindOf(id)));
        Assert.Equal(1, net.Version);
    }

    [Fact]
    public void EndingOnANodeReusesIt()
    {
        var net = new RoadNetwork();
        int end = Add(net, Free(0, 0), Free(100, 0));
        Add(net, new RoadAnchor.AtNode(end), Free(100, 100));
        Assert.Equal(3, net.Nodes.Count);
        Assert.Equal(NodeKind.Flow, net.KindOf(end));
    }

    [Fact]
    public void EndingOnARoadSplitsItIntoAT()
    {
        var net = new RoadNetwork();
        Add(net, Free(0, 0), Free(100, 0));
        float width = net.Roads.Values.Single().Width;
        int t = Add(net, Free(50, 100), new RoadAnchor.OnRoad(net.Roads.Keys.Single(), 0.5f));
        Assert.Equal(3, net.Roads.Count);
        Assert.Equal(NodeKind.Intersection, net.KindOf(t));
        Assert.All(net.Roads.Values, r => Assert.Equal(width, r.Width));
    }

    [Fact]
    public void DrawingAcrossARoadMakesACross()
    {
        var net = new RoadNetwork();
        Add(net, Free(0, 0), Free(100, 0));
        Add(net, Free(50, -50), Free(50, 50));
        Assert.Equal(4, net.Roads.Count);
        Assert.Equal(4, net.RoadsAt(NodeAt(net, 50, 0)).Count);
    }

    [Fact]
    public void SplittingAStraightRoadIsAllowed()
    {
        var net = new RoadNetwork();
        Add(net, Free(0, 0), Free(200, 0));
        Assert.Null(SplitRoad(net, net.Roads.Keys.Single(), 0.5f, out int node));
        Assert.Equal(NodeKind.Flow, net.KindOf(node));
    }

    [Fact]
    public void RefusedEditsLeaveTheNetworkAlone()
    {
        var net = new RoadNetwork();
        int a = Add(net, Free(0, 0), Free(100, 0));
        long version = net.Version;

        Assert.Equal("Road too short", AddRoad(net, Free(0, 50), Free(3, 50), out _));
        Assert.Equal("Roads too close in angle", AddRoad(net, new RoadAnchor.AtNode(a), Free(0, 10), out _)); // ~6° from the road
        Assert.Equal("Road would loop onto itself", AddRoad(net, new RoadAnchor.AtNode(a), new RoadAnchor.AtNode(a), out _));
        Assert.Equal("Those Nodes are already joined", AddRoad(net, new RoadAnchor.AtNode(a), new RoadAnchor.AtNode(NodeAt(net, 0, 0)), out _));

        Assert.Equal(version, net.Version);
        Assert.Single(net.Roads);
    }

    [Fact]
    public void DeleteRoadRemovesOnlyOrphanNodes()
    {
        var net = new RoadNetwork();
        int joint = Add(net, Free(0, 0), Free(100, 0));
        Add(net, new RoadAnchor.AtNode(joint), Free(100, 100));
        Assert.Null(DeleteRoad(net, net.RoadsAt(joint)[0]));
        Assert.Equal(2, net.Nodes.Count);
        Assert.True(net.Nodes.ContainsKey(joint));
    }

    [Fact]
    public void DeletingAJointMergesKeepingTheLongerRoadsWidth()
    {
        var net = new RoadNetwork();
        int joint = Add(net, Free(0, 0), Free(100, 0));
        Add(net, new RoadAnchor.AtNode(joint), Free(100, 50));
        int longer = net.RoadsAt(joint).Single(id => net.CurveOf(id).Length > 99);
        Assert.Null(SetRoadWidth(net, longer, Units.FeetToMeters(30)));

        Assert.Null(DeleteNode(net, joint));
        Road merged = Assert.Single(net.Roads.Values);
        Assert.Equal(Units.FeetToMeters(30), merged.Width);
        // Old path is 150 m long; its halfway point is (75, 0).
        Assert.True(Vector2.Distance(net.CurveOf(merged.Id).PointAt(0.5f), new(75, 0)) < 0.01f);
    }

    [Fact]
    public void DeleteNodeOnRoadEndDeletesTheRoadAndRefusesIntersections()
    {
        var net = new RoadNetwork();
        int end = Add(net, Free(0, 0), Free(100, 0));
        Add(net, Free(50, -50), Free(50, 50));
        Assert.NotNull(DeleteNode(net, NodeAt(net, 50, 0)));
        Assert.Null(DeleteNode(net, end));
        Assert.Equal(3, net.Roads.Count);
    }

    [Fact]
    public void MergingATriangleCornerIsRefused()
    {
        var net = new RoadNetwork();
        int b = Add(net, Free(0, 0), Free(100, 0));
        int c = Add(net, new RoadAnchor.AtNode(b), Free(50, 80));
        Add(net, new RoadAnchor.AtNode(c), new RoadAnchor.AtNode(NodeAt(net, 0, 0)));
        // Merging c away would join (0,0) and b a second time.
        Assert.Equal("Those Nodes are already joined", DeleteNode(net, c));
    }

    [Fact]
    public void MovesThatBreakRulesAreRefusedAndValidMovesKeepRoadsStraight()
    {
        var net = new RoadNetwork();
        int end = Add(net, Free(0, 0), Free(100, 0));
        Add(net, Free(50, -50), Free(50, -10));
        Assert.Equal("Road too short", MoveNode(net, end, new(2, 0)));
        Assert.Equal("Would cross another road", MoveNode(net, end, new(100, -40)));

        Assert.Null(MoveNode(net, end, new(100, 30)));
        Road road = net.RoadsAt(end).Select(id => net.Roads[id]).Single();
        Assert.True(Vector2.Distance(road.CurvePoint, new(50, 15)) < 1e-4f);
    }

    [Fact]
    public void IdsAreNeverReused()
    {
        var net = new RoadNetwork();
        Add(net, Free(0, 0), Free(100, 0));
        int firstRoad = net.Roads.Keys.Single();
        Assert.Null(DeleteRoad(net, firstRoad));
        Add(net, Free(0, 0), Free(100, 0));
        Assert.True(net.Roads.Keys.Single() > firstRoad);
        Assert.True(net.Nodes.Keys.Min() > 2);
    }

    [Fact]
    public void ShortRoadsStretchToTwentyFeetAlongTheCursor()
    {
        var net = new RoadNetwork();
        Vector2 end = StretchToMinLength(new(10, 10), new(10, 12));
        Assert.Equal(10, end.X, 4);
        Assert.InRange(end.Y - 10, MinRoadLengthFeet * Units.MetersPerFoot, MinRoadLengthFeet * Units.MetersPerFoot + 0.02f);
        Assert.Equal(new Vector2(10, 30), StretchToMinLength(new(10, 10), new(10, 30)));
        Assert.Null(AddRoad(net, Free(10, 10), new RoadAnchor.Free(end), out _));
    }

    [Fact]
    public void PointsNearARoadsEndSnapToItsNodeOrSlideOutToTwentyFeet()
    {
        var net = new RoadNetwork();
        int b = Add(net, Free(0, 0), Free(100, 0));
        int road = net.Roads.Keys.Single();
        float minimum = MinRoadLengthFeet * Units.MetersPerFoot; // 6.1 m

        Assert.Equal(new RoadAnchor.AtNode(b), SnapOntoRoad(net, road, 0.98f));       // 2 m from B
        var slid = Assert.IsType<RoadAnchor.OnRoad>(SnapOntoRoad(net, road, 0.05f));  // 5 m from A
        Assert.InRange(slid.T * 100, minimum, minimum + 0.1f);
        Assert.Equal(new RoadAnchor.OnRoad(road, 0.5f), SnapOntoRoad(net, road, 0.5f));
        Assert.Null(AddRoad(net, Free(5, 50), slid, out _));
    }

    [Theory]
    [InlineData(10, 20)]
    [InlineData(-10, -20)]
    [InlineData(30, 30)]
    public void ClampSwingsNarrowRoadsOutToTwentyDegrees(float wantedDegrees, float expectedDegrees)
    {
        var net = new RoadNetwork();
        int node = Add(net, Free(100, 0), Free(0, 0)); // road leaves the Node toward +x
        float wanted = wantedDegrees * MathF.PI / 180;
        Vector2 clamped = ClampToMinAngle(net, new RoadAnchor.AtNode(node), 50 * new Vector2(MathF.Cos(wanted), MathF.Sin(wanted)))!.Value;
        Assert.Equal(expectedDegrees, MathF.Atan2(clamped.Y, clamped.X) * 180 / MathF.PI, 2);
        Assert.Equal(50, clamped.Length(), 3);
        Assert.Null(AddRoad(net, new RoadAnchor.AtNode(node), new RoadAnchor.Free(clamped), out _));
    }

    [Fact]
    public void ClampGivesUpWhenNoDirectionFits()
    {
        var net = new RoadNetwork();
        // Nine roads 40° apart... too many for 360°; use roads 30° apart all round (12 of them, each pair < 40°).
        int center = Add(net, Free(0, 0), Free(100, 0));
        for (int i = 1; i < 12; i++)
        {
            float a = i * 30 * MathF.PI / 180;
            Add(net, new RoadAnchor.AtNode(NodeAt(net, 0, 0)), Free(100 * MathF.Cos(a), 100 * MathF.Sin(a)));
        }
        Assert.Null(ClampToMinAngle(net, new RoadAnchor.AtNode(NodeAt(net, 0, 0)), new(50, 10)));
    }

    // Stop and yield signs (MILESTONE_6 section 5).

    static int RoadFrom(RoadNetwork net, int node, float x, float y) =>
        net.RoadsAt(node).Single(id => Vector2.Distance(net.Nodes[net.Roads[id].OtherEnd(node)].Position, new(x, y)) < 0.01f);

    [Fact]
    public void JunctionSignsGoOnApproachesIntoIntersectionsJointsAndMerges()
    {
        var net = TestMaps.Cross();
        int center = NodeAt(net, 0, 0), west = RoadFrom(net, center, -200, 0);
        Assert.Null(SetJunctionSign(net, west, center, JunctionSign.Stop));
        Assert.Equal(JunctionSign.Stop, net.Roads[west].SignInto(center));
        Assert.NotNull(SetJunctionSign(net, west, NodeAt(net, -200, 0), JunctionSign.Stop)); // a road end

        Assert.Null(SplitRoad(net, west, 0.5f, out int joint));
        Assert.Null(SetAllApproaches(net, joint, JunctionSign.Yield));
        Assert.All(net.RoadsAt(joint), id => Assert.Equal(JunctionSign.Yield, net.Roads[id].SignInto(joint)));

        // One-way roads: a merge takes signs, a diverge doesn't, and a road leaving a Node has no approach there.
        var merge = new RoadNetwork();
        int m = Add(merge, Free(-200, -50), Free(0, 0));
        Add(merge, Free(-200, 50), new RoadAnchor.AtNode(m));
        Add(merge, new RoadAnchor.AtNode(m), Free(200, 0));
        foreach (int id in merge.Roads.Keys.ToList())
            Assert.Null(SetRoadType(merge, id, RoadType.OneWay));
        Assert.Null(SetAllApproaches(merge, m, JunctionSign.Yield));
        Assert.Equal(2, merge.Roads.Values.Count(r => r.SignInto(m) == JunctionSign.Yield));
        Assert.NotNull(SetJunctionSign(merge, RoadFrom(merge, m, 200, 0), m, JunctionSign.Stop));
        Assert.Null(ReverseRoad(merge, RoadFrom(merge, m, -200, -50)));
        Assert.Null(ReverseRoad(merge, RoadFrom(merge, m, -200, 50)));
        Assert.Null(ReverseRoad(merge, RoadFrom(merge, m, 200, 0))); // now a diverge
        Assert.All(merge.Roads.Values, r => Assert.Equal(JunctionSign.None, r.SignInto(m)));
        Assert.NotNull(SetAllApproaches(merge, m, JunctionSign.Stop));
    }

    [Fact]
    public void DeletingARoadOfAThreeWayStopLeavesAJointWithItsSigns()
    {
        var net = TestMaps.Cross();
        int center = NodeAt(net, 0, 0);
        Assert.Null(DeleteRoad(net, RoadFrom(net, center, 0, 200)));
        Assert.Null(SetAllApproaches(net, center, JunctionSign.Stop));
        Assert.Null(DeleteRoad(net, RoadFrom(net, center, 0, -200)));
        Assert.Equal(2, net.RoadsAt(center).Count(id => net.Roads[id].SignInto(center) == JunctionSign.Stop));
        Assert.Null(DeleteRoad(net, RoadFrom(net, center, 200, 0)));
        Assert.All(net.Roads.Values, r => Assert.Equal((JunctionSign.None, JunctionSign.None), (r.SignAtA, r.SignAtB)));
    }

    [Fact]
    public void SplitAndMergeKeepSignsAtTheirEnds()
    {
        var net = TestMaps.Cross();
        int center = NodeAt(net, 0, 0);
        Assert.Null(SetJunctionSign(net, RoadFrom(net, center, -200, 0), center, JunctionSign.Stop));
        Assert.Null(SplitRoad(net, RoadFrom(net, center, -200, 0), 0.5f, out int joint));
        Assert.Equal(JunctionSign.Stop, net.Roads[RoadFrom(net, center, -100, 0)].SignInto(center));
        Assert.All(net.RoadsAt(joint), id => Assert.Equal(JunctionSign.None, net.Roads[id].SignInto(joint)));
        Assert.Null(DeleteNode(net, joint));
        Assert.Equal(JunctionSign.Stop, net.Roads[RoadFrom(net, center, -200, 0)].SignInto(center));
    }

    [Fact]
    public void ReversingAOneWayRoadMovesItsSignToTheEndItNowDrivesInto()
    {
        var net = TestMaps.Cross();
        int center = NodeAt(net, 0, 0);
        Assert.Null(SplitRoad(net, RoadFrom(net, center, -200, 0), 0.5f, out int joint));
        int road = RoadFrom(net, center, -100, 0);
        Assert.Null(SetRoadType(net, road, RoadType.OneWay));
        if (net.Roads[road].NodeB != center)
            Assert.Null(ReverseRoad(net, road));
        Assert.Null(SetJunctionSign(net, road, center, JunctionSign.Stop));
        Assert.Null(ReverseRoad(net, road));
        Assert.Equal((JunctionSign.None, JunctionSign.Stop), (net.Roads[road].SignInto(center), net.Roads[road].SignInto(joint)));
    }

    [Fact]
    public void ARoadAddedToAnAllWayStopGetsAStopSign()
    {
        var net = TestMaps.Cross();
        int center = NodeAt(net, 0, 0);
        Assert.Null(SetAllApproaches(net, center, JunctionSign.Stop));
        Add(net, new RoadAnchor.AtNode(center), Free(150, 150));
        Assert.Equal(JunctionSign.Stop, net.Roads[RoadFrom(net, center, 150, 150)].SignInto(center));
        Assert.True(net.IsAllWayStop(center));

        Assert.Null(SetJunctionSign(net, RoadFrom(net, center, 150, 150), center, JunctionSign.None)); // now a four-of-five stop
        Add(net, new RoadAnchor.AtNode(center), Free(-150, -150));
        Assert.Equal(JunctionSign.None, net.Roads[RoadFrom(net, center, -150, -150)].SignInto(center));
    }

    [Fact]
    public void ALightTakesTheNodeFromItsSigns()
    {
        var net = TestMaps.Cross();
        int center = NodeAt(net, 0, 0), west = NodeAt(net, -200, 0);
        Assert.Null(SetAllApproaches(net, center, JunctionSign.Stop));
        Assert.NotNull(SetSignal(net, west, true)); // a road end
        Assert.Null(SplitRoad(net, RoadFrom(net, center, -200, 0), 0.5f, out int joint));
        Assert.Null(SetSignal(net, joint, true));
        Assert.Equal([30, 20], net.Nodes[joint].Signal!.Greens); // green, then everyone waits

        Assert.Null(SetSignal(net, center, true));
        Assert.Equal([30, 20], net.Nodes[center].Signal!.Greens);
        Assert.All(net.RoadsAt(center), id => Assert.Equal(JunctionSign.None, net.Roads[id].SignInto(center)));
        Assert.NotNull(SetAllApproaches(net, center, JunctionSign.Stop));
        Assert.NotNull(SetJunctionSign(net, RoadFrom(net, center, 200, 0), center, JunctionSign.Yield));

        Assert.Null(SetSignal(net, center, false));
        Assert.Null(SetAllApproaches(net, center, JunctionSign.Stop));
    }

    [Fact]
    public void GreensAreCheckedAndResetWhenThePhasesChange()
    {
        var net = TestMaps.Cross();
        int center = NodeAt(net, 0, 0);
        Assert.Null(SetSignal(net, center, true));
        Assert.Null(SetGreen(net, center, 0, 50));
        Assert.Null(SetSignal(net, center, true)); // already there: kept
        Assert.NotNull(SetGreen(net, center, 0, 4));
        Assert.NotNull(SetGreen(net, center, 0, 121));
        Assert.NotNull(SetGreen(net, center, 2, 30));
        Assert.Equal([50, 20], net.Nodes[center].Signal!.Greens);

        Add(net, new RoadAnchor.AtNode(center), Free(150, 150));
        Assert.Equal([30, 20, 20], net.Nodes[center].Signal!.Greens);
        foreach (int road in net.RoadsAt(center).Take(3).ToList())
            Assert.Null(DeleteRoad(net, road));
        Assert.Equal([30, 20], net.Nodes[center].Signal!.Greens); // a joint now
        Assert.Null(DeleteRoad(net, net.RoadsAt(center)[0]));
        Assert.Null(net.Nodes[center].Signal); // a road end now
    }

    [Fact]
    public void LightsGoOnMergesButNotOnDiverges()
    {
        var net = new RoadNetwork();
        Assert.Null(AddRoad(net, Free(0, 0), Free(200, 0), out _, RoadType.OneWay));
        Assert.Null(AddRoad(net, new RoadAnchor.AtNode(NodeAt(net, 200, 0)), Free(400, 0), out _, RoadType.OneWay));
        Assert.Null(AddRoad(net, Free(200, 200), new RoadAnchor.AtNode(NodeAt(net, 200, 0)), out _, RoadType.OneWay));
        Assert.Null(AddRoad(net, new RoadAnchor.AtNode(NodeAt(net, 400, 0)), Free(600, 0), out _, RoadType.OneWay));
        Assert.Null(AddRoad(net, new RoadAnchor.AtNode(NodeAt(net, 400, 0)), Free(400, 200), out _, RoadType.OneWay));
        Assert.Null(SetSignal(net, NodeAt(net, 200, 0), true));
        Assert.NotNull(SetSignal(net, NodeAt(net, 400, 0), true));
    }
}
