using System.Numerics;
using Traffic.Core;

namespace Traffic.Core.Tests;

public class MarkingLayoutTests
{
    const float Foot = Units.MetersPerFoot;

    [Fact]
    public void StraightRoadHasThreeDashesAndTwoEdgeLines()
    {
        var net = new RoadNetwork();
        Assert.Null(NetworkEditor.AddRoad(net, new RoadAnchor.Free(new(0, 0)), new RoadAnchor.Free(new(100 * Foot, 0)), out _));
        var markings = MarkingLayout.For(net);

        var dashes = markings.Where(m => m.Color == MarkingColor.Yellow).ToList();
        Assert.Equal([0f, 40f, 80f], dashes.Select(d => MathF.Round(d.Points[0].X / Foot, 2)));
        Assert.All(dashes, d => Assert.Equal(10, Vector2.Distance(d.Points[0], d.Points[^1]) / Foot, 2));

        var edges = markings.Where(m => m.Color == MarkingColor.White).Select(m => m.Points[0].Y / Foot).Order().ToList();
        Assert.Equal(-11, edges[0], 3);
        Assert.Equal(11, edges[1], 3);
    }

    [Fact]
    public void MarkingsStopShortOfIntersectionsButNotJoints()
    {
        var net = new RoadNetwork();
        Assert.Null(NetworkEditor.AddRoad(net, new RoadAnchor.Free(new(0, 0)), new RoadAnchor.Free(new(100, 0)), out int joint));
        Assert.Null(NetworkEditor.AddRoad(net, new RoadAnchor.AtNode(joint), new RoadAnchor.Free(new(100, 100)), out _));
        Vector2 jointPosition = net.Nodes[joint].Position;
        Assert.Contains(MarkingLayout.For(net), m => m.Color == MarkingColor.White && m.Points.Any(p => Vector2.Distance(p, jointPosition) < 12 * Foot));

        Assert.Null(NetworkEditor.AddRoad(net, new RoadAnchor.AtNode(joint), new RoadAnchor.Free(new(200, 0)), out _));
        float radius = net.JoinRadius(joint);
        Assert.All(MarkingLayout.For(net), m => Assert.All(m.Points, p => Assert.True(Vector2.Distance(p, jointPosition) >= radius - 0.01f)));
    }
}
