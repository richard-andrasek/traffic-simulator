namespace Traffic.Core;

/// <summary>
/// MOBIL (Minimizing Overall Braking Induced by Lane changes): whether a lane change is safe and worth it, from IDM
/// accelerations before and after for the car, its new follower and its old follower, with the driver's own values.
/// </summary>
public static class Mobil
{
    public const float UrgentExtraBraking = 2f;   // m/s² more the new follower may have to brake at urgency 1
    public const float StrategicBias = 3f;        // m/s² per unit of urgency: more than any normal gain
    public const float LaneChangeSeconds = 3;     // sideways movement, drawing only

    /// <summary>
    /// own/newFollower/oldFollower: (acceleration now, acceleration after). urgencyNow/After: how badly the car needs to
    /// reach a lane for its route, in its lane and in the new one (0–1). toRight: the change is to the right.
    /// </summary>
    public static bool ShouldChange(DriverParams p, (float Now, float After) own, (float Now, float After) newFollower, (float Now, float After) oldFollower,
        float urgencyNow, float urgencyAfter, bool toRight)
    {
        if (newFollower.After < -MathF.Min(p.SafeBraking + UrgentExtraBraking * urgencyNow, p.MaxBraking))
            return false;
        float gain = own.After - own.Now;
        if (toRight && gain > 0)
            gain *= p.PassRightShare; // moving right to get ahead (passing on the right): only rule breakers count it
        float incentive = gain + p.Politeness * (newFollower.After - newFollower.Now + oldFollower.After - oldFollower.Now)
            - StrategicBias * (urgencyAfter - urgencyNow);
        return incentive > p.Threshold + (toRight ? -p.KeepRightBias : p.KeepRightBias);
    }
}
