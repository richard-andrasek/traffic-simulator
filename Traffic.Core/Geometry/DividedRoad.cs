using System.Numerics;

namespace Traffic.Core;

/// <summary>
/// Where the two one-way roads of a divided road go: one each side of the line drawn, 16 ft of ground between their
/// pavements. The right one drives the way the line was drawn.
/// </summary>
public static class DividedRoad
{
    public const float GapFeet = 16;

    /// <summary>From the drawn line to each road's centerline, meters.</summary>
    public static float Offset => (Units.FeetToMeters(GapFeet) + RoadTypes.DefaultWidth(RoadType.OneWay)) / 2;

    public static (Vector2 RightFrom, Vector2 RightTo, Vector2 LeftFrom, Vector2 LeftTo) Offsets(Vector2 from, Vector2 to)
    {
        Vector2 right = RightOf(to - from) * Offset;
        return (from + right, to + right, from - right, to - right);
    }

    /// <summary>At a bend of the drawn line, where one side's offset lines meet (side +1 right, −1 left), so both
    /// roads stay the same distance apart around the bend.</summary>
    public static Vector2 Corner(Vector2 point, Vector2 directionIn, Vector2 directionOut, int side)
    {
        Vector2 sum = RightOf(directionIn) + RightOf(directionOut);
        return sum.LengthSquared() < 1e-3f // a U-turn: no corner, just the offset
            ? point + side * Offset * RightOf(directionOut)
            : point + side * Offset * 2 * sum / sum.LengthSquared();
    }

    /// <summary>Unit right-hand normal (y-down coordinates).</summary>
    static Vector2 RightOf(Vector2 direction)
    {
        Vector2 d = direction.LengthSquared() > 0 ? Vector2.Normalize(direction) : Vector2.UnitX;
        return new(-d.Y, d.X);
    }
}
