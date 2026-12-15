namespace Traffic.Core;

/// <summary>
/// MOBIL (Minimizing Overall Braking Induced by Lane changes): whether a lane change is safe and worth it, from IDM
/// accelerations before and after for the car, its new follower and its old follower. Same "average driver" values
/// for everyone until personalities.
/// </summary>
public static class Mobil
{
    public const float Politeness = 0.3f;
    public const float Threshold = 0.2f;          // m/s² a change must gain
    public const float KeepRightBias = 0.3f;      // m/s²: moving left must gain this much more, moving right this much less
    public const float SafeBraking = 4f;          // m/s² the new follower may have to brake, at urgency 0 …
    public const float UrgentSafeBraking = 6f;    // … and at urgency 1
    public const float StrategicBias = 3f;        // m/s² per unit of urgency: more than any normal gain
    public const float LaneChangeSeconds = 3;     // sideways movement, drawing only
    public const float MinSecondsBetweenChanges = 4;

    /// <summary>
    /// own/newFollower/oldFollower: (acceleration now, acceleration after). urgencyNow/After: how badly the car needs to
    /// reach a lane for its route, in its lane and in the new one (0–1). toRight: the change is to the right.
    /// </summary>
    public static bool ShouldChange((float Now, float After) own, (float Now, float After) newFollower, (float Now, float After) oldFollower,
        float urgencyNow, float urgencyAfter, bool toRight)
    {
        if (newFollower.After < -(SafeBraking + (UrgentSafeBraking - SafeBraking) * urgencyNow))
            return false;
        float gain = own.After - own.Now;
        if (toRight)
            gain = MathF.Min(gain, 0); // no moving right to get ahead (passing on the right)
        float incentive = gain + Politeness * (newFollower.After - newFollower.Now + oldFollower.After - oldFollower.Now)
            - StrategicBias * (urgencyAfter - urgencyNow);
        return incentive > Threshold + (toRight ? -KeepRightBias : KeepRightBias);
    }
}
