using System.Numerics;
using Traffic.Core;
using static Traffic.Core.Tests.TestMaps;

namespace Traffic.Core.Tests;

public class RoadTypeTests
{
    const float Foot = Units.MetersPerFoot;

    static int Add(RoadNetwork net, RoadAnchor from, RoadAnchor to, RoadType type)
    {
        Assert.Null(NetworkEditor.AddRoad(net, from, to, out int end, type));
        return end;
    }

    [Fact]
    public void EachTypeGetsItsDefaults()
    {
        var net = new RoadNetwork();
        Add(net, Free(0, 0), Free(100, 0), RoadType.TwoLane);
        Add(net, Free(0, 50), Free(100, 50), RoadType.OneWay);
        Add(net, Free(0, 100), Free(100, 100), RoadType.CulDeSac);
        Road two = net.Roads.Values.Single(r => r.Type == RoadType.TwoLane), one = net.Roads.Values.Single(r => r.Type == RoadType.OneWay);
        Assert.Equal(48, two.Width / Foot, 2);
        Assert.Equal(26, one.Width / Foot, 2);
        Assert.Equal((2, 0), RoadTypes.LanesEachWay(one));
        Road cul = net.Roads.Values.Single(r => r.Type == RoadType.CulDeSac);
        Assert.Equal(RoadEnd.CulDeSac, net.Nodes[cul.NodeB].End);
        Assert.Equal(RoadEnd.Default, net.Nodes[cul.NodeA].End);
    }

    [Fact]
    public void SwitchingTypeResetsWidthAndDropsSignsItCantKeep()
    {
        var net = Straight(100);
        int road = net.Roads.Keys.Single();
        Assert.Null(NetworkEditor.SetRoadWidth(net, road, 40 * Foot));
        Assert.Null(NetworkEditor.AddSign(net, road, 0.3f, true, Units.MphToMetersPerSecond(25), out int kept));
        Assert.Null(NetworkEditor.AddSign(net, road, 0.6f, false, Units.MphToMetersPerSecond(25), out int dropped));
        Assert.Null(NetworkEditor.SetRoadType(net, road, RoadType.OneWay));
        Assert.Equal(26, net.Roads[road].Width / Foot, 2);
        Assert.True(net.Signs.ContainsKey(kept));
        Assert.False(net.Signs.ContainsKey(dropped));

        Assert.Null(NetworkEditor.SetLaneCount(net, road, 3));
        Assert.Equal(38, net.Roads[road].Width / Foot, 2);
        Assert.NotNull(NetworkEditor.SetLaneCount(net, road, 5));
        Assert.NotNull(NetworkEditor.FlipSign(net, kept));
        Assert.Null(NetworkEditor.AddSign(net, road, 0.5f, false, Units.MphToMetersPerSecond(25), out int forced));
        Assert.True(net.Signs[forced].Forward);
    }

    [Fact]
    public void ReverseKeepsSignsInPlaceAndIsOnlyForOneWayRoads()
    {
        var net = new RoadNetwork();
        Add(net, Free(0, 0), Free(100, 0), RoadType.OneWay);
        int road = net.Roads.Keys.Single();
        Assert.Null(NetworkEditor.AddSign(net, road, 0.25f, true, Units.MphToMetersPerSecond(25), out int sign));
        Vector2 before = net.CurveOf(road).PointAt(net.Signs[sign].T);
        int a = net.Roads[road].NodeA;
        Assert.Null(NetworkEditor.ReverseRoad(net, road));
        Assert.Equal(a, net.Roads[road].NodeB);
        Assert.True(Vector2.Distance(before, net.CurveOf(road).PointAt(net.Signs[sign].T)) < 0.01f);

        Add(net, Free(0, 50), Free(100, 50), RoadType.CulDeSac);
        Assert.NotNull(NetworkEditor.ReverseRoad(net, net.Roads.Values.Single(r => r.Type == RoadType.CulDeSac).Id));
    }

    [Fact]
    public void PocketsOnlyAtIntersectionsAndLeftOnlyOnOneWayRoads()
    {
        var net = Cross();
        int center = NodeAt(net, 0, 0), road = net.RoadsAt(center)[0];
        Assert.NotNull(NetworkEditor.SetPockets(net, road, net.Roads[road].OtherEnd(center), Pockets.Right)); // a road end
        Assert.NotNull(NetworkEditor.SetPockets(net, road, center, Pockets.Left));                          // single lane road
        Assert.Null(NetworkEditor.SetPockets(net, road, center, Pockets.Right));
        Assert.Null(NetworkEditor.SetRoadType(net, road, RoadType.OneWay));
        Assert.Null(NetworkEditor.SetPockets(net, road, center, Pockets.Left | Pockets.Right));

        // Splitting keeps the pocket on the half at the intersection; the new joint has none.
        Assert.Null(NetworkEditor.SplitRoad(net, road, 0.5f, out int middle));
        Road near = net.Roads.Values.Single(r => r.NodeA == center || r.NodeB == center ? r.OtherEnd(center) == middle : false);
        Assert.Equal(Pockets.Left | Pockets.Right, near.PocketsInto(center));
        Assert.All(net.RoadsAt(middle), id => Assert.Equal(Pockets.None, net.Roads[id].PocketsInto(middle)));

        // Once the intersection is only a joint, the pockets go.
        foreach (int other in net.RoadsAt(center).Where(id => id != near.Id).Take(2).ToList())
            Assert.Null(NetworkEditor.DeleteRoad(net, other));
        Assert.Equal(Pockets.None, net.Roads[near.Id].PocketsInto(center));
    }

    [Fact]
    public void MergingOneWayRoadsKeepsTheirDirection()
    {
        var net = new RoadNetwork();
        int joint = Add(net, Free(100, 0), Free(0, 0), RoadType.OneWay); // drives toward x = 0
        Add(net, new RoadAnchor.AtNode(joint), Free(-30, 0), RoadType.OneWay);
        // Shorter piece first in the other direction, so the merged road is built from the far ends.
        Assert.Null(NetworkEditor.DeleteNode(net, joint));
        Road merged = net.Roads.Values.Single();
        Assert.Equal(-30, net.Nodes[merged.NodeB].Position.X, 2);
    }

    [Fact]
    public void ADividedRoadIsTwoOneWayRoadsSixteenFeetApart()
    {
        var net = new RoadNetwork();
        var (rf, rt, lf, lt) = DividedRoad.Offsets(new(0, 0), new(200, 0));
        Assert.Null(NetworkEditor.AddDividedRoad(net, new RoadAnchor.Free(rf), new RoadAnchor.Free(rt), new RoadAnchor.Free(lf), new RoadAnchor.Free(lt), out int rightEnd, out int leftEnd));
        Assert.Equal(2, net.Roads.Count);
        Assert.All(net.Roads.Values, r => Assert.Equal(RoadType.OneWay, r.Type));
        Road right = net.Roads.Values.Single(r => r.NodeB == rightEnd), left = net.Roads.Values.Single(r => r.NodeA == leftEnd);
        Assert.True(net.Nodes[right.NodeB].Position.X > net.Nodes[right.NodeA].Position.X); // drives the drawn way
        Assert.True(net.Nodes[left.NodeB].Position.X < net.Nodes[left.NodeA].Position.X);   // and back
        float gap = net.Nodes[right.NodeA].Position.Y - net.Nodes[left.NodeB].Position.Y - right.Width / 2 - left.Width / 2;
        Assert.Equal(16, gap / Foot, 2);
        Assert.True(net.Nodes[right.NodeA].Position.Y > 0); // right of travel toward +x is +y (y-down)
    }

    [Fact]
    public void ADividedRoadAcrossAStreetMakesTwoIntersections()
    {
        var net = new RoadNetwork();
        Add(net, Free(100, -100), Free(100, 100), RoadType.SingleLane);
        var (rf, rt, lf, lt) = DividedRoad.Offsets(new(0, 0), new(200, 0));
        Assert.Null(NetworkEditor.AddDividedRoad(net, new RoadAnchor.Free(rf), new RoadAnchor.Free(rt), new RoadAnchor.Free(lf), new RoadAnchor.Free(lt), out _, out _));
        Assert.Equal(2, net.Nodes.Keys.Count(id => net.KindOf(id) == NodeKind.Intersection));
    }

    [Fact]
    public void ADividedRoadEndingOnAStreetSplitsItTwice()
    {
        var net = new RoadNetwork();
        Add(net, Free(200, -100), Free(200, 100), RoadType.SingleLane);
        int street = net.Roads.Keys.Single();
        var (rf, rt, lf, lt) = DividedRoad.Offsets(new(0, 0), new(200, 0));
        float T(Vector2 p) => net.CurveOf(street).Closest(p).T;
        Assert.Null(NetworkEditor.AddDividedRoad(net, new RoadAnchor.Free(rf), new RoadAnchor.OnRoad(street, T(rt)),
            new RoadAnchor.Free(lf), new RoadAnchor.OnRoad(street, T(lt)), out _, out _));
        Assert.Equal(2, net.Nodes.Keys.Count(id => net.RoadsAt(id).Count == 3));
    }

    [Fact]
    public void CornersKeepTheGapAroundABend()
    {
        Vector2 corner = DividedRoad.Corner(new(100, 0), new(1, 0), new(0, 1), 1); // a right turn: the right road is inside
        Assert.True(Vector2.Distance(corner, new(100 - DividedRoad.Offset, DividedRoad.Offset)) < 1e-3f);
    }
}
