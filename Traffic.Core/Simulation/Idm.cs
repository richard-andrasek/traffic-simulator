namespace Traffic.Core;

/// <summary>The Intelligent Driver Model, with each driver's own values (DriverParams).</summary>
public static class Idm
{
    const float Exponent = 4;

    /// <summary>
    /// Acceleration for speed v toward desired speed v0, behind a leader `gap` meters ahead (bumper to bumper)
    /// going leaderSpeed, or with no leader when gap is null. Slowing for a lower desired speed alone is kept
    /// to comfortable braking (plain IDM brakes hard just after passing a lower limit sign).
    /// </summary>
    public static float Acceleration(DriverParams p, float v, float v0, float? gap = null, float leaderSpeed = 0)
    {
        float free = MathF.Max(p.MaxAcceleration * (1 - MathF.Pow(v / MathF.Max(v0, 0.1f), Exponent)), -p.ComfortableBraking);
        float interaction = 0;
        if (gap is float s)
        {
            float wanted = p.MinGap + MathF.Max(0, v * p.TimeGap + v * (v - leaderSpeed) / (2 * MathF.Sqrt(p.MaxAcceleration * p.ComfortableBraking)));
            interaction = p.MaxAcceleration * MathF.Pow(wanted / MathF.Max(s, 0.01f), 2);
        }
        return Math.Clamp(free - interaction, -p.MaxBraking, p.MaxAcceleration);
    }
}
