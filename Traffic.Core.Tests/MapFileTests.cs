using System.Numerics;
using System.Text;
using Traffic.Core;

namespace Traffic.Core.Tests;

public class MapFileTests
{
    [Fact]
    public void SaveThenLoadGivesTheSameNetwork()
    {
        var net = new RoadNetwork();
        Assert.Null(NetworkEditor.AddRoad(net, new RoadAnchor.Free(new(0, 0)), new RoadAnchor.Free(new(100, 0)), out int end));
        Assert.Null(NetworkEditor.AddRoad(net, new RoadAnchor.AtNode(end), new RoadAnchor.Free(new(100, 80)), out _));
        int road = net.Roads.Keys.First();
        Assert.Null(NetworkEditor.MoveCurvePoint(net, road, new(50, 20)));
        Assert.Null(NetworkEditor.SetRoadWidth(net, road, 9));

        var stream = new MemoryStream();
        MapFile.Save(net, TraitSettings.Default, stream);
        var loaded = MapFile.Load(new MemoryStream(stream.ToArray())).Network;

        Assert.Equal(net.Nodes.Keys.Order(), loaded.Nodes.Keys.Order());
        foreach (Node n in net.Nodes.Values)
            Assert.Equal(n.Position, loaded.Nodes[n.Id].Position);
        foreach (Road r in net.Roads.Values)
        {
            Road l = loaded.Roads[r.Id];
            Assert.Equal((r.NodeA, r.NodeB, r.CurvePoint, r.Type, r.Width), (l.NodeA, l.NodeB, l.CurvePoint, l.Type, l.Width));
        }

        Assert.Null(NetworkEditor.AddRoad(loaded, new RoadAnchor.Free(new(0, 200)), new RoadAnchor.Free(new(100, 200)), out int newEnd));
        Assert.True(newEnd > net.Nodes.Keys.Max());
    }

    [Fact]
    public void RoadTypesAndPocketsRoundTrip()
    {
        var net = TestMaps.Cross();
        int center = TestMaps.NodeAt(net, 0, 0);
        int[] roads = [.. net.RoadsAt(center)];
        Assert.Null(NetworkEditor.SetRoadType(net, roads[0], RoadType.OneWay));
        Assert.Null(NetworkEditor.SetLaneCount(net, roads[0], 3));
        Assert.Null(NetworkEditor.SetPockets(net, roads[0], center, Pockets.Left | Pockets.Right));
        Assert.Null(NetworkEditor.SetPocketLength(net, roads[0], Units.FeetToMeters(200)));
        Assert.Null(NetworkEditor.SetRoadType(net, roads[1], RoadType.CulDeSac));
        Assert.Null(NetworkEditor.SetBulbDiameter(net, roads[1], Units.FeetToMeters(100)));

        var stream = new MemoryStream();
        MapFile.Save(net, TraitSettings.Default, stream);
        var loaded = MapFile.Load(new MemoryStream(stream.ToArray())).Network;
        foreach (Road r in net.Roads.Values)
        {
            Road l = loaded.Roads[r.Id];
            Assert.Equal((r.Type, r.OneWayLanes, r.BulbDiameter, r.PocketsAtA, r.PocketsAtB, r.PocketLength),
                (l.Type, l.OneWayLanes, l.BulbDiameter, l.PocketsAtA, l.PocketsAtB, l.PocketLength));
        }
    }

    [Fact]
    public void DriverSettingsRoundTrip()
    {
        var drivers = TraitSettings.Default.With(Trait.Aggression, new(false, 55)).With(Trait.Intoxication, new(true, 12.5f));
        var stream = new MemoryStream();
        MapFile.Save(new RoadNetwork(), drivers, stream);
        var loaded = MapFile.Load(new MemoryStream(stream.ToArray())).Drivers;
        Assert.All(Personality.All, t => Assert.Equal(drivers[t], loaded[t]));
    }

    [Fact]
    public void JunctionSignsRoundTrip()
    {
        var net = TestMaps.Cross();
        int center = TestMaps.NodeAt(net, 0, 0);
        int[] roads = [.. net.RoadsAt(center)];
        Assert.Null(NetworkEditor.SetJunctionSign(net, roads[0], center, JunctionSign.Stop));
        Assert.Null(NetworkEditor.SetJunctionSign(net, roads[1], center, JunctionSign.Yield));

        var stream = new MemoryStream();
        MapFile.Save(net, TraitSettings.Default, stream);
        var loaded = MapFile.Load(new MemoryStream(stream.ToArray())).Network;
        Assert.All(net.Roads.Values, r => Assert.Equal((r.SignAtA, r.SignAtB), (loaded.Roads[r.Id].SignAtA, loaded.Roads[r.Id].SignAtB)));
        Assert.Matches("\"signAt[AB]\": \"Stop\"", Encoding.UTF8.GetString(stream.ToArray()));
    }

    /// <summary>A valid format-1 file around the given nodes and roads (`$` stands for one setting per trait).</summary>
    static string File(string nodesAndRoads, string drivers = "[$]") =>
        "{\"format\":1," + nodesAndRoads + ",\"signs\":[],\"drivers\":" + drivers.Replace("$",
            string.Join(",", Personality.All.Select(t => $"{{\"trait\":\"{t}\",\"enabled\":true,\"weight\":10}}"))) + "}";

    const string TwoNodes = """ "nodes":[{"id":1,"x":0,"y":0,"elevation":0},{"id":2,"x":9,"y":0,"elevation":0}]""";

    [Fact]
    public void AMinimalFileLoads() => MapFile.Load(new MemoryStream(Encoding.UTF8.GetBytes(File(TwoNodes + """,  "roads":[{"id":1,"a":1,"b":2,"curveX":4,"curveY":0,"type":"SingleLane","width":7}]"""))));

    [Theory]
    [InlineData(TwoNodes + """,  "roads":[{"id":1,"a":1,"b":2,"curveX":4,"curveY":0,"type":"OneWay","width":18,"oneWayLanes":5}]""")]
    [InlineData(TwoNodes + """,  "roads":[{"id":1,"a":1,"b":2,"curveX":4,"curveY":0,"type":"OneWay","width":7,"pocketsAtA":"Middle"}]""")]
    [InlineData(TwoNodes + """,  "roads":[{"id":1,"a":1,"b":2,"curveX":4,"curveY":0,"type":"SingleLane","width":7,"signAtB":"Halt"}]""")]
    [InlineData(""" "nodes":[{"id":1,"x":0,"y":0,"elevation":0}],"roads":[{"id":1,"a":1,"b":2,"curveX":0,"curveY":0,"type":"SingleLane","width":7}]""")]
    [InlineData(TwoNodes + """,  "roads":[{"id":1,"a":1,"b":2,"curveX":0,"curveY":0,"type":"Spaceway","width":7}]""")]
    public void BadFilesThrowInvalidData(string nodesAndRoads) =>
        Assert.Throws<InvalidDataException>(() => MapFile.Load(new MemoryStream(Encoding.UTF8.GetBytes(File(nodesAndRoads)))));

    [Theory]
    [InlineData("""{"format":2,"nodes":[],"roads":[],"signs":[],"drivers":[]}""")]
    [InlineData("""{"format":4,"nodes":[],"roads":[]}""")]
    [InlineData("""{"format":1,"nodes":[],"roads":[],""")]
    [InlineData("""{"format":1,"nodes":[],"roads":[],"signs":[]}""")]
    [InlineData("""{"format":1,"nodes":[],"roads":[],"signs":[],"drivers":[{"trait":"Aggression","enabled":true,"weight":10}]}""")]
    public void OtherFormatsAndBadDriversThrowInvalidData(string json) =>
        Assert.Throws<InvalidDataException>(() => MapFile.Load(new MemoryStream(Encoding.UTF8.GetBytes(json))));

    [Theory]
    [InlineData("""[{"trait":"Grumpiness","enabled":true,"weight":10}, $]""")]
    [InlineData("""[{"trait":"Aggression","enabled":true,"weight":150}]""")]
    public void BadDriverSettingsThrowInvalidData(string drivers) =>
        Assert.Throws<InvalidDataException>(() => MapFile.Load(new MemoryStream(Encoding.UTF8.GetBytes(File(""" "nodes":[],"roads":[]""", drivers)))));

    [Fact]
    public void LightsRoundTripAndBadGreensAreRefused()
    {
        var net = TestMaps.Cross();
        int center = TestMaps.NodeAt(net, 0, 0);
        Assert.Null(NetworkEditor.SetSignal(net, center, true));
        Assert.Null(NetworkEditor.SetGreen(net, center, 1, 45));
        var stream = new MemoryStream();
        MapFile.Save(net, TraitSettings.Default, stream);
        string json = Encoding.UTF8.GetString(stream.ToArray());
        RoadNetwork Load(string text) => MapFile.Load(new MemoryStream(Encoding.UTF8.GetBytes(text))).Network;

        Assert.Equal([30, 45], Load(json).Nodes[center].Signal!.Greens);
        Assert.Single(json.Split('\n'), l => l.Contains("\"signal\"")); // only that Node writes one
        Assert.Throws<InvalidDataException>(() => Load(json.Replace("45", "450")));
    }
}
