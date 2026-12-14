using System.Numerics;

namespace Traffic.Core;

/// <summary>Helpers for flattened curves: lists of (point, curve parameter t).</summary>
internal static class Polyline
{
    public static float Cross(Vector2 a, Vector2 b) => a.X * b.Y - a.Y * b.X;

    /// <summary>Unsigned angle between two directions, radians, 0 to π.</summary>
    public static float AngleBetween(Vector2 a, Vector2 b) => MathF.Atan2(MathF.Abs(Cross(a, b)), Vector2.Dot(a, b));

    public static float Length(IReadOnlyList<(Vector2 Point, float T)> line)
    {
        float length = 0;
        for (int i = 1; i < line.Count; i++)
            length += Vector2.Distance(line[i - 1].Point, line[i].Point);
        return length;
    }

    /// <summary>The part of the line between two distances along it. Empty if to ≤ from.</summary>
    public static List<(Vector2 Point, float T)> Slice(IReadOnlyList<(Vector2 Point, float T)> line, float from, float to)
    {
        var result = new List<(Vector2 Point, float T)>();
        if (to <= from)
            return result;
        float start = 0;
        for (int i = 1; i < line.Count; i++)
        {
            var (p0, t0) = line[i - 1];
            var (p1, t1) = line[i];
            float length = Vector2.Distance(p0, p1), end = start + length;
            if (length > 0 && end > from && start < to)
            {
                if (result.Count == 0)
                    result.Add(Lerp(p0, t0, p1, t1, (Math.Max(from, start) - start) / length));
                result.Add(Lerp(p0, t0, p1, t1, (Math.Min(to, end) - start) / length));
            }
            start = end;
        }
        return result;
    }

    static (Vector2, float) Lerp(Vector2 p0, float t0, Vector2 p1, float t1, float f) => (Vector2.Lerp(p0, p1, f), t0 + f * (t1 - t0));

    /// <summary>Where segments a and b meet, as fractions along each. Overlapping collinear segments count
    /// as meeting (at the start of the overlap), so a road drawn along another is caught.</summary>
    public static bool SegmentsMeet(Vector2 a0, Vector2 a1, Vector2 b0, Vector2 b1, out float sa, out float sb)
    {
        const float CollinearDistance = 1e-3f; // meters
        Vector2 r = a1 - a0, s = b1 - b0, q = b0 - a0;
        float denominator = Cross(r, s);
        sa = sb = 0;
        if (MathF.Abs(denominator) > 1e-9f * r.Length() * s.Length())
        {
            sa = Cross(q, s) / denominator;
            sb = Cross(q, r) / denominator;
            return sa is >= 0 and <= 1 && sb is >= 0 and <= 1;
        }
        if (r.LengthSquared() == 0 || MathF.Abs(Cross(q, r)) / r.Length() > CollinearDistance)
            return false;
        float u0 = Vector2.Dot(q, r) / r.LengthSquared(), u1 = Vector2.Dot(b1 - a0, r) / r.LengthSquared();
        sa = Math.Max(Math.Min(u0, u1), 0);
        if (sa > Math.Min(Math.Max(u0, u1), 1))
            return false;
        sb = s.LengthSquared() > 0 ? Math.Clamp(Vector2.Dot(a0 + sa * r - b0, s) / s.LengthSquared(), 0, 1) : 0;
        return true;
    }
}
