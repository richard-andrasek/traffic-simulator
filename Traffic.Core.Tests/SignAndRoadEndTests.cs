using System.Numerics;
using System.Text;
using Traffic.Core;
using static Traffic.Core.Tests.TestMaps;

namespace Traffic.Core.Tests;

public class SignAndRoadEndTests
{
    static float Mph(float mph) => Units.MphToMetersPerSecond(mph);

    static Vector2 Where(RoadNetwork net, SpeedSign s) => net.CurveOf(s.RoadId).PointAt(s.T);

    [Fact]
    public void SplitKeepsSignsInPlace()
    {
        var net = Straight(100);
        int road = net.Roads.Keys.Single();
        Assert.Null(NetworkEditor.AddSign(net, road, 0.25f, true, Mph(25), out int early));
        Assert.Null(NetworkEditor.AddSign(net, road, 0.75f, false, Mph(45), out int late));
        Assert.Null(NetworkEditor.SplitRoad(net, road, 0.5f, out _));
        Assert.Equal(new Vector2(25, 0), Where(net, net.Signs[early]));
        Assert.Equal(new Vector2(75, 0), Where(net, net.Signs[late]));
        Assert.NotEqual(net.Signs[early].RoadId, net.Signs[late].RoadId);
    }

    [Fact]
    public void MergeKeepsSignsNearbyAndHeadingTheSameWay()
    {
        var net = Straight(100);
        int road = net.Roads.Keys.Single();
        Assert.Null(NetworkEditor.SplitRoad(net, road, 0.5f, out int middle));
        int second = net.Roads.Values.Single(r => r.NodeA == middle).Id;
        Assert.Null(NetworkEditor.AddSign(net, second, 0.5f, true, Mph(25), out int sign)); // at x=75, eastbound
        Assert.Null(NetworkEditor.DeleteNode(net, middle));
        SpeedSign merged = net.Signs[sign];
        Assert.True(Vector2.Distance(new(75, 0), Where(net, merged)) < 1);
        Road mergedRoad = net.Roads[merged.RoadId];
        bool eastbound = net.Nodes[mergedRoad.NodeA].Position.X < net.Nodes[mergedRoad.NodeB].Position.X == merged.Forward;
        Assert.True(eastbound);
    }

    [Fact]
    public void DeletingARoadDeletesItsSigns()
    {
        var net = Straight(100);
        int road = net.Roads.Keys.Single();
        Assert.Null(NetworkEditor.AddSign(net, road, 0.5f, true, Mph(25), out _));
        Assert.Null(NetworkEditor.DeleteRoad(net, road));
        Assert.Empty(net.Signs);
    }

    [Fact]
    public void OnlyRoadEndsHaveValuesAndANewRoadEndGetsTheDefaults()
    {
        var net = Straight(100);
        int end = NodeAt(net, 100, 0);
        SetEnd(net, end, 3, 4, 55);
        Assert.Null(NetworkEditor.AddRoad(net, new RoadAnchor.AtNode(end), Free(100, 100), out _));
        Assert.Null(net.Nodes[end].End);
        Assert.Null(NetworkEditor.DeleteRoad(net, net.RoadsAt(end).Single(r => net.Roads[r].OtherEnd(end) != NodeAt(net, 0, 0))));
        Assert.Equal(RoadEnd.Default, net.Nodes[end].End);
    }

    [Fact]
    public void BadRoadEndAndSignValuesAreRefused()
    {
        var net = Straight(100);
        Assert.Null(NetworkEditor.SplitRoad(net, net.Roads.Keys.Single(), 0.5f, out int joint));
        Assert.NotNull(NetworkEditor.SetRoadEnd(net, joint, RoadEnd.Default));
        int end = NodeAt(net, 0, 0);
        Assert.NotNull(NetworkEditor.SetRoadEnd(net, end, RoadEnd.Default with { GeneratorPerMinute = -1 }));
        Assert.NotNull(NetworkEditor.SetRoadEnd(net, end, RoadEnd.Default with { DefaultSpeedLimit = Mph(95) }));
        Assert.Null(NetworkEditor.SetRoadEnd(net, end, RoadEnd.Default with { DefaultSpeedLimit = Mph(90) }));
        Assert.NotNull(NetworkEditor.AddSign(net, net.Roads.Keys.First(), 0.5f, true, Mph(33), out _));
    }

    [Fact]
    public void SaveAndLoadKeepRoadEndsAndSigns()
    {
        var net = Straight(100);
        SetEnd(net, NodeAt(net, 0, 0), 3, 0, 55);
        Assert.Null(NetworkEditor.AddSign(net, net.Roads.Keys.Single(), 0.3f, false, Mph(25), out int sign));
        var stream = new MemoryStream();
        MapFile.Save(net, TraitSettings.Default, stream);
        var loaded = MapFile.Load(new MemoryStream(stream.ToArray())).Network;
        Assert.Equal(net.Nodes[NodeAt(net, 0, 0)].End, loaded.Nodes[NodeAt(net, 0, 0)].End);
        Assert.Equal(net.Signs[sign], loaded.Signs[sign]);
    }

    [Fact]
    public void RoadEndsWithoutValuesGetDefaults()
    {
        string drivers = string.Join(",", Personality.All.Select(t => $$"""{"trait":"{{t}}","enabled":true,"weight":10}"""));
        string json = $$"""{"format":1,"nodes":[{"id":1,"x":0,"y":0,"elevation":0},{"id":2,"x":30,"y":0,"elevation":0}],"roads":[{"id":1,"a":1,"b":2,"curveX":15,"curveY":0,"type":"SingleLane","width":7}],"signs":[],"drivers":[{{drivers}}]}""";
        var net = MapFile.Load(new MemoryStream(Encoding.UTF8.GetBytes(json))).Network;
        Assert.All(net.Nodes.Values, n => Assert.Equal(RoadEnd.Default, n.End));
        Assert.Empty(net.Signs);
    }

    [Fact]
    public void ASignOnAMissingRoadIsRejected()
    {
        const string json = """{"format":2,"nodes":[],"roads":[],"signs":[{"id":1,"road":9,"t":0.5,"forward":true,"limit":11.176}]}""";
        Assert.Throws<InvalidDataException>(() => MapFile.Load(new MemoryStream(Encoding.UTF8.GetBytes(json))));
    }
}
