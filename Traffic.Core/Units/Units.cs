namespace Traffic.Core;

/// <summary>Core works in SI (meters, m/s); the UI shows feet and mph. Convert only at the UI boundary.</summary>
public static class Units
{
    public const float MetersPerFoot = 0.3048f;
    public const float MetersPerSecondPerMph = 0.44704f;

    public static float FeetToMeters(float feet) => feet * MetersPerFoot;

    public static float MetersToFeet(float meters) => meters / MetersPerFoot;

    public static float MphToMetersPerSecond(float mph) => mph * MetersPerSecondPerMph;

    public static float MetersPerSecondToMph(float metersPerSecond) => metersPerSecond / MetersPerSecondPerMph;
}
