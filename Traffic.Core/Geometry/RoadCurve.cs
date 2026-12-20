using System.Numerics;

namespace Traffic.Core;

/// <summary>
/// A road's centerline: a quadratic Bézier from A to B. Built with Through, it passes exactly through
/// the road's Curve point at t = 0.5, and a Curve point at the midpoint gives a straight road.
/// Coordinates are y-down (same as Godot 2D), so the right-hand side of travel direction (dx, dy) is (-dy, dx).
/// </summary>
public readonly record struct RoadCurve(Vector2 A, Vector2 Control, Vector2 B)
{
    const float MaxTurnPerSegmentDegrees = 3;

    public static RoadCurve Through(Vector2 a, Vector2 curvePoint, Vector2 b) => new(a, 2 * curvePoint - (a + b) / 2, b);

    /// <summary>The Curve point (the curve's point at t = 0.5).</summary>
    public Vector2 CurvePoint => PointAt(0.5f);

    public Vector2 PointAt(float t)
    {
        float u = 1 - t;
        return u * u * A + 2 * u * t * Control + t * t * B;
    }

    /// <summary>Unit direction of travel (A toward B) at t.</summary>
    public Vector2 DirectionAt(float t)
    {
        Vector2 d = 2 * (1 - t) * (Control - A) + 2 * t * (B - Control);
        return d.LengthSquared() > 1e-12f ? Vector2.Normalize(d) : Vector2.Normalize(B - A);
    }

    public Vector2 RightNormal(float t)
    {
        Vector2 d = DirectionAt(t);
        return new(-d.Y, d.X);
    }

    /// <summary>Exact de Casteljau split: the two halves trace the original, and t on the original
    /// maps to t / s on the first half and (t − s) / (1 − s) on the second.</summary>
    public (RoadCurve First, RoadCurve Second) SplitAt(float s)
    {
        Vector2 left = Vector2.Lerp(A, Control, s), right = Vector2.Lerp(Control, B, s);
        Vector2 middle = Vector2.Lerp(left, right, s);
        return (new(A, left, middle), new(middle, right, B));
    }

    /// <summary>Polyline samples. A quadratic Bézier turns one way only, so splitting its total turn evenly
    /// bounds every segment's turn; a straight road is one segment.</summary>
    public IReadOnlyList<(Vector2 Point, float T)> Flatten()
    {
        float turnDegrees = Polyline.AngleBetween(DirectionAt(0), DirectionAt(1)) * 180 / MathF.PI;
        // The small tolerance keeps e.g. an exact 90° turn at 30 segments rather than 31.
        int segments = Math.Max(1, (int)MathF.Ceiling(turnDegrees / MaxTurnPerSegmentDegrees - 1e-3f));
        var samples = new (Vector2, float)[segments + 1];
        for (int i = 0; i <= segments; i++)
        {
            float t = (float)i / segments;
            samples[i] = (PointAt(t), t);
        }
        return samples;
    }

    public float Length => Polyline.Length(Flatten());

    /// <summary>The curve parameter a distance along the curve from A (clamped to the curve).</summary>
    public float TAt(float distance) => Polyline.Slice(Flatten(), 0, Math.Clamp(distance, 0, Length))[^1].T;

    /// <summary>Nearest point on the flattened curve, with t interpolated between samples.</summary>
    public (float T, float Distance) Closest(Vector2 point)
    {
        var samples = Flatten();
        (float T, float Distance) best = (0, float.MaxValue);
        for (int i = 1; i < samples.Count; i++)
        {
            var (p0, t0) = samples[i - 1];
            var (p1, t1) = samples[i];
            Vector2 segment = p1 - p0;
            float f = segment.LengthSquared() > 0 ? Math.Clamp(Vector2.Dot(point - p0, segment) / segment.LengthSquared(), 0, 1) : 0;
            float distance = Vector2.Distance(point, p0 + f * segment);
            if (distance < best.Distance)
                best = (t0 + f * (t1 - t0), distance);
        }
        return best;
    }
}
