using System.Numerics;
using Traffic.Core;

namespace Traffic.Core.Tests;

public class RoadCurveTests
{
    static readonly RoadCurve Bent = RoadCurve.Through(new(0, 0), new(50, 30), new(100, 0));

    [Fact]
    public void PassesThroughCurvePoint() => Assert.True(Vector2.Distance(new(50, 30), Bent.PointAt(0.5f)) < 1e-4f);

    [Fact]
    public void MidpointCurvePointIsStraight()
    {
        var straight = RoadCurve.Through(new(0, 0), new(50, 0), new(100, 0));
        Assert.Equal(2, straight.Flatten().Count);
        Assert.Equal(100, straight.Length, 3);
    }

    [Fact]
    public void SplitHalvesTraceTheOriginal()
    {
        var (first, second) = Bent.SplitAt(0.3f);
        foreach (float t in new[] { 0f, 0.25f, 0.5f, 0.75f, 1f })
        {
            Assert.True(Vector2.Distance(first.PointAt(t), Bent.PointAt(0.3f * t)) < 1e-3f);
            Assert.True(Vector2.Distance(second.PointAt(t), Bent.PointAt(0.3f + 0.7f * t)) < 1e-3f);
        }
    }

    [Fact]
    public void QuarterTurnFlattensToThirtySegments()
    {
        // Control at the corner: tangents (1,0) at the start and (0,1) at the end, a 90° turn.
        var corner = new RoadCurve(new(0, 0), new(100, 0), new(100, 100));
        Assert.Equal(31, corner.Flatten().Count);
    }

    [Fact]
    public void ClosestFindsPointBesideRoad()
    {
        var straight = RoadCurve.Through(new(0, 0), new(50, 0), new(100, 0));
        var (t, distance) = straight.Closest(new(25, 7));
        Assert.Equal(0.25f, t, 3);
        Assert.Equal(7, distance, 3);
    }

    [Fact]
    public void RightNormalIsRightHandSideInYDownCoordinates() =>
        Assert.Equal(new Vector2(0, 1), RoadCurve.Through(new(0, 0), new(50, 0), new(100, 0)).RightNormal(0.5f));
}
