using System.Numerics;

namespace Traffic.Core;

/// <summary>The kinds of road. A divided road is not one: it is two one-way roads (NetworkEditor.AddDividedRoad).</summary>
public enum RoadType { SingleLane, TwoLane, OneWay, CulDeSac }

/// <summary>Turn pockets on the approach into one end of a road.</summary>
[Flags]
public enum Pockets { None = 0, Left = 1, Right = 2 }

/// <summary>Control on one approach into a Node, in rank order: None (priority) above Yield above Stop.</summary>
public enum JunctionSign { None, Yield, Stop }

public static class RoadTypes
{
    public const int MaxOneWayLanes = 4;
    public const int DefaultOneWayLanes = 2;
    public const float LaneWidthFeet = 12;
    public const float ShoulderFeet = 2;   // one-way roads: 12 ft per lane plus this
    public const float MinBulbFeet = 40, MaxBulbFeet = 150, DefaultBulbFeet = 80;
    public const float MinPocketFeet = 50, MaxPocketFeet = 500, DefaultPocketFeet = 150;

    public static float DefaultWidth(RoadType type, int oneWayLanes = DefaultOneWayLanes) => Units.FeetToMeters(type switch
    {
        RoadType.SingleLane or RoadType.CulDeSac => 26,
        RoadType.TwoLane => 48,
        RoadType.OneWay => LaneWidthFeet * oneWayLanes + ShoulderFeet,
        _ => throw new ArgumentOutOfRangeException(nameof(type)),
    });

    /// <summary>Through lanes driving A → B and B → A.</summary>
    public static (int Forward, int Backward) LanesEachWay(Road road) => road.Type switch
    {
        RoadType.SingleLane or RoadType.CulDeSac => (1, 1),
        RoadType.TwoLane => (2, 2),
        RoadType.OneWay => (road.OneWayLanes, 0),
        _ => throw new ArgumentOutOfRangeException(nameof(road)),
    };

    /// <summary>Lanes across the whole road; its width is shared evenly between them.</summary>
    public static int LaneCount(Road road) => LanesEachWay(road) is var (f, b) ? f + b : 0;

    /// <summary>Right pockets on any road; left pockets only on one-way roads (undivided roads would need their lanes shifted).</summary>
    public static bool CanHave(RoadType type, Pockets pockets) => !pockets.HasFlag(Pockets.Left) || type == RoadType.OneWay;

    public static string Name(RoadType type) => type switch
    {
        RoadType.SingleLane => "Single lane",
        RoadType.TwoLane => "Two lane",
        RoadType.OneWay => "One-way",
        RoadType.CulDeSac => "Cul-de-sac",
        _ => type.ToString(),
    };
}

/// <summary>Two end Nodes and one Curve point the road passes through. Drawing direction is A to B; a one-way road
/// drives A to B, and a cul-de-sac's bulb is at B.</summary>
public sealed class Road(int id, int nodeA, int nodeB, Vector2 curvePoint, RoadType type, float width)
{
    public int Id { get; } = id;
    public int NodeA { get; internal set; } = nodeA;
    public int NodeB { get; internal set; } = nodeB;
    public Vector2 CurvePoint { get; internal set; } = curvePoint;
    public RoadType Type { get; internal set; } = type;

    /// <summary>Total pavement width, meters.</summary>
    public float Width { get; internal set; } = width;

    /// <summary>One-way roads only, 1–4.</summary>
    public int OneWayLanes { get; internal set; } = RoadTypes.DefaultOneWayLanes;

    /// <summary>Cul-de-sacs only, meters across.</summary>
    public float BulbDiameter { get; internal set; } = Units.FeetToMeters(RoadTypes.DefaultBulbFeet);

    /// <summary>Pockets on the approach into Node A (traffic driving B → A) and into Node B.</summary>
    public Pockets PocketsAtA { get; internal set; }
    public Pockets PocketsAtB { get; internal set; }

    /// <summary>Stop or yield sign on the approach into Node A (traffic driving B → A) and into Node B.</summary>
    public JunctionSign SignAtA { get; internal set; }
    public JunctionSign SignAtB { get; internal set; }

    /// <summary>Meters, the same for every pocket on this road.</summary>
    public float PocketLength { get; internal set; } = Units.FeetToMeters(RoadTypes.DefaultPocketFeet);

    public int OtherEnd(int nodeId) => nodeId == NodeA ? NodeB : NodeA;

    public Pockets PocketsInto(int nodeId) => nodeId == NodeA ? PocketsAtA : nodeId == NodeB ? PocketsAtB : Pockets.None;

    public JunctionSign SignInto(int nodeId) => nodeId == NodeA ? SignAtA : nodeId == NodeB ? SignAtB : JunctionSign.None;

    /// <summary>Whether traffic on this road drives into the Node (one-way roads only drive into Node B).</summary>
    public bool DrivesInto(int nodeId) => nodeId == NodeB || nodeId == NodeA && Type != RoadType.OneWay;

    internal void SetSignInto(int nodeId, JunctionSign sign)
    {
        if (nodeId == NodeA)
            SignAtA = sign;
        else
            SignAtB = sign;
    }

    /// <summary>A copy with another id, ends and Curve point; every property comes along.</summary>
    internal Road With(int id, int nodeA, int nodeB, Vector2 curvePoint) => new(id, nodeA, nodeB, curvePoint, Type, Width)
    {
        OneWayLanes = OneWayLanes,
        BulbDiameter = BulbDiameter,
        PocketsAtA = PocketsAtA,
        PocketsAtB = PocketsAtB,
        SignAtA = SignAtA,
        SignAtB = SignAtB,
        PocketLength = PocketLength,
    };
}
