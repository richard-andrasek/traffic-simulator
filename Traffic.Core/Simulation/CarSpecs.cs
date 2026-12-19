namespace Traffic.Core;

/// <summary>A car's size and performance, in SI (MILESTONE_5 section 4.3). Ranges are fixed in code until Settings….</summary>
public sealed record CarSpecs(float Length, float Width, float MaxAcceleration, float MaxBraking, float TopSpeed)
{
    static readonly float Sixty = Units.MphToMetersPerSecond(60);

    /// <summary>A plain 15 × 6 ft car of ordinary sportiness, for tests.</summary>
    public static readonly CarSpecs Typical = FromSportiness(15, 6, 0.3f);

    public float ZeroToSixtySeconds => Sixty / MaxAcceleration;

    public float StoppingDistanceFromSixty => Sixty * Sixty / (2 * MaxBraking);

    /// <summary>Size uniform; one "sportiness" roll sets acceleration, braking and top speed together.</summary>
    public static CarSpecs Roll(Random random) =>
        FromSportiness(13 + 4 * random.NextSingle(), 5.5f + random.NextSingle(), Personality.Beta(random, 0.3f));

    static CarSpecs FromSportiness(float lengthFeet, float widthFeet, float s) => new(
        Units.FeetToMeters(lengthFeet), Units.FeetToMeters(widthFeet),
        Sixty / (14 - 9 * s),                                    // 0–60 in 14 s down to 5 s
        Sixty * Sixty / (2 * Units.FeetToMeters(200 - 80 * s)), // 60–0 in 200 ft down to 120 ft
        Units.MphToMetersPerSecond(95 + 60 * s));               // 95 to 155 mph
}
