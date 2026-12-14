using Godot;

/// <summary>Core and Godot use the same coordinates (meters, y down), so conversion is just a copy.</summary>
public static class VectorExtensions
{
    public static Vector2 ToGodot(this System.Numerics.Vector2 v) => new(v.X, v.Y);

    public static System.Numerics.Vector2 ToCore(this Vector2 v) => new(v.X, v.Y);

    public static Vector2[] ToGodot(this IEnumerable<(System.Numerics.Vector2 Point, float T)> line) =>
        [.. line.Select(sample => sample.Point.ToGodot())];
}
