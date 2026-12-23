using System.Numerics;

namespace Traffic.Core;

/// <summary>A point where roads end. What it is depends on how many roads touch it (see RoadNetwork.KindOf).</summary>
public sealed class Node(int id, Vector2 position, float elevation)
{
    public int Id { get; } = id;

    public Vector2 Position { get; internal set; } = position;

    /// <summary>Always 0 for now; saved so a 3D view or bridges don't change the file format.</summary>
    public float Elevation { get; } = elevation;

    /// <summary>Generator, sink and default speed limit. Set only while the Node is a road end; null otherwise.</summary>
    public RoadEnd? End { get; internal set; }

    /// <summary>The traffic light controlling this intersection; null without one.</summary>
    public SignalSettings? Signal { get; internal set; }
}

/// <summary>Flow: a joint between two roads, or where one-way roads merge (several in, one out) or diverge
/// (one in, several out). Cars follow their lanes through it at road speed. Anything else with 3+ roads is an
/// uncontrolled intersection.</summary>
public enum NodeKind { RoadEnd, Flow, Intersection }

/// <summary>What a road end does: cars per minute in and out, and the limit new cars from here believe (m/s).</summary>
public sealed record RoadEnd(float GeneratorPerMinute, float SinkPerMinute, float DefaultSpeedLimit)
{
    public const float MaxPerMinute = 60;

    /// <summary>Until the Settings… dialog: 10/min in, 20/min out, 35 mph.</summary>
    public static readonly RoadEnd Default = new(10, 20, Units.MphToMetersPerSecond(35));

    /// <summary>The bulb end of a cul-de-sac: 0.1/min in, 2/min out, 25 mph.</summary>
    public static readonly RoadEnd CulDeSac = new(0.1f, 2, Units.MphToMetersPerSecond(25));

    /// <summary>Null when every value is allowed, otherwise what's wrong.</summary>
    public string? Problem() =>
        !(GeneratorPerMinute is >= 0 and <= MaxPerMinute && SinkPerMinute is >= 0 and <= MaxPerMinute) ? $"Rates must be 0–{MaxPerMinute} per minute"
        : !SpeedLimits.IsValid(DefaultSpeedLimit) ? SpeedLimits.Rule
        : null;
}

/// <summary>Speed limits are 15–90 mph in steps of 5; stored in m/s.</summary>
public static class SpeedLimits
{
    public const int MinMph = 15, MaxMph = 90, StepMph = 5;
    public const string Rule = "Speed limits are 15–90 mph in steps of 5";

    public static bool IsValid(float metersPerSecond)
    {
        float mph = Units.MetersPerSecondToMph(metersPerSecond);
        float rounded = MathF.Round(mph);
        return MathF.Abs(mph - rounded) < 0.01f && rounded % StepMph == 0 && rounded is >= MinMph and <= MaxMph;
    }
}
