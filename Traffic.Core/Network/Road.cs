using System.Numerics;

namespace Traffic.Core;

public enum RoadType { SingleLane }

public static class RoadTypes
{
    public static float DefaultWidth(RoadType type) => type switch
    {
        RoadType.SingleLane => Units.FeetToMeters(24),
        _ => throw new ArgumentOutOfRangeException(nameof(type)),
    };

    /// <summary>Lanes in both directions together.</summary>
    public static int LaneCount(RoadType type) => type switch
    {
        RoadType.SingleLane => 2,
        _ => throw new ArgumentOutOfRangeException(nameof(type)),
    };
}

/// <summary>Two end Nodes and one Curve point the road passes through. Drawing direction is A to B.</summary>
public sealed class Road(int id, int nodeA, int nodeB, Vector2 curvePoint, RoadType type, float width)
{
    public int Id { get; } = id;
    public int NodeA { get; } = nodeA;
    public int NodeB { get; } = nodeB;
    public Vector2 CurvePoint { get; internal set; } = curvePoint;
    public RoadType Type { get; } = type;

    /// <summary>Total pavement width, meters.</summary>
    public float Width { get; internal set; } = width;

    public int OtherEnd(int nodeId) => nodeId == NodeA ? NodeB : NodeA;
}
