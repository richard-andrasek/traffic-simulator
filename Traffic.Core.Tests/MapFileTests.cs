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
        MapFile.Save(net, stream);
        var loaded = MapFile.Load(new MemoryStream(stream.ToArray()));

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

    [Theory]
    [InlineData("""{"format":1,"nodes":[{"id":1,"x":0,"y":0,"elevation":0}],"roads":[{"id":1,"a":1,"b":2,"curveX":0,"curveY":0,"type":"SingleLane","width":7}]}""")]
    [InlineData("""{"format":99,"nodes":[],"roads":[]}""")]
    [InlineData("""{"format":1,"nodes":[],"roads":[],""")]
    [InlineData("""{"format":1,"nodes":[{"id":1,"x":0,"y":0,"elevation":0},{"id":2,"x":9,"y":0,"elevation":0}],"roads":[{"id":1,"a":1,"b":2,"curveX":0,"curveY":0,"type":"Spaceway","width":7}]}""")]
    public void BadFilesThrowInvalidData(string json) =>
        Assert.Throws<InvalidDataException>(() => MapFile.Load(new MemoryStream(Encoding.UTF8.GetBytes(json))));
}
