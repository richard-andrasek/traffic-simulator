namespace Traffic.Core;

/// <summary>Core works in SI (meters); the UI shows feet. Convert only at the UI boundary.</summary>
public static class Units
{
    public const float MetersPerFoot = 0.3048f;

    public static float FeetToMeters(float feet) => feet * MetersPerFoot;

    public static float MetersToFeet(float meters) => meters / MetersPerFoot;
}
