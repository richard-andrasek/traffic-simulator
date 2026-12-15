using System.Numerics;

namespace Traffic.Core;

public enum CarActivity { Driving, Following, SlowingForTurn, Yielding, WaitingForRoom, WaitingToExit }

/// <summary>One car. Every car is the same size and drives with the same IDM values until personalities.</summary>
public sealed class Car(int id, int origin, float limit, float hue)
{
    public const float Length = 15 * Units.MetersPerFoot;
    public const float Width = 6 * Units.MetersPerFoot;

    public int Id { get; } = id;
    public int Origin { get; } = origin;
    public int Destination { get; internal set; }

    /// <summary>Lanes and connectors from where the car is to its destination. Its front bumper is
    /// Distance meters along Route[RouteIndex].</summary>
    public IReadOnlyList<Segment> Route { get; internal set; } = [];
    public int RouteIndex { get; internal set; }
    public float Distance { get; internal set; }
    public Segment Segment => Route[RouteIndex];

    public float Speed { get; internal set; }
    public float Acceleration { get; internal set; }

    /// <summary>The limit the driver believes applies (m/s): the last sign they saw, or their road end's default.</summary>
    public float RememberedLimit { get; internal set; } = limit;

    /// <summary>The limit that really applies: the last sign passed, seen or not.</summary>
    public float ActualLimit { get; internal set; } = limit;

    /// <summary>Front bumper and heading (radians), now and one tick ago, so views can interpolate.</summary>
    public Vector2 Position { get; internal set; }
    public float Heading { get; internal set; }
    public Vector2 PreviousPosition { get; internal set; }
    public float PreviousHeading { get; internal set; }

    /// <summary>0–1, for drawing.</summary>
    public float Hue { get; } = hue;

    public CarActivity Doing { get; internal set; }

    /// <summary>Sim time it started waiting at a stop line; the longest waiter breaks a deadlock.</summary>
    internal double? WaitingSince { get; set; }

    /// <summary>The intersection connector the car has committed to; nobody else enters a conflicting one meanwhile.</summary>
    internal Connector? Reserved { get; set; }

    /// <summary>This tick's leader, as found before anyone moved.</summary>
    internal float? LeaderGap { get; set; }
    internal float LeaderSpeed { get; set; }

    /// <summary>Front bumper on the path, pointing at the rear bumper's spot one car length back along it, so both
    /// ends stay on the lane through a turn. Before the start of the route the path is extended straight back.</summary>
    internal void UpdatePose()
    {
        Position = Segment.At(Distance).Point;
        float back = Distance - Length;
        int k = RouteIndex;
        while (back < 0 && k > 0)
            back += Route[--k].Length;
        var (rear, direction) = Route[k].At(MathF.Max(back, 0));
        rear += direction * MathF.Min(back, 0);
        Heading = MathF.Atan2(Position.Y - rear.Y, Position.X - rear.X);
    }
}
