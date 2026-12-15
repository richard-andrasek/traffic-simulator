namespace Traffic.Core;

/// <summary>The Intelligent Driver Model, with the same "average driver" values for everyone until personalities.</summary>
public static class Idm
{
    public const float MaxAcceleration = 1.5f;     // a, m/s²
    public const float ComfortableBraking = 2f;    // b, m/s²
    public const float TimeGap = 1.5f;             // T, s
    public const float MinGap = 2f;                // s0, m (about 7 ft)
    public const float MaxBraking = 8f;            // emergency stop, m/s²
    const float Exponent = 4;

    /// <summary>
    /// Acceleration for speed v toward desired speed v0, behind a leader `gap` meters ahead (bumper to bumper)
    /// going leaderSpeed, or with no leader when gap is null. Slowing for a lower desired speed alone is kept
    /// to comfortable braking (plain IDM brakes hard just after passing a lower limit sign).
    /// </summary>
    public static float Acceleration(float v, float v0, float? gap = null, float leaderSpeed = 0)
    {
        float free = MathF.Max(MaxAcceleration * (1 - MathF.Pow(v / MathF.Max(v0, 0.1f), Exponent)), -ComfortableBraking);
        float interaction = 0;
        if (gap is float s)
        {
            float wanted = MinGap + MathF.Max(0, v * TimeGap + v * (v - leaderSpeed) / (2 * MathF.Sqrt(MaxAcceleration * ComfortableBraking)));
            interaction = MaxAcceleration * MathF.Pow(wanted / MathF.Max(s, 0.01f), 2);
        }
        return Math.Clamp(free - interaction, -MaxBraking, MaxAcceleration);
    }
}
