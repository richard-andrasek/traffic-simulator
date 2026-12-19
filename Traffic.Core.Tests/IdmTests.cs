using Traffic.Core;

namespace Traffic.Core.Tests;

public class IdmTests
{
    const float Dt = (float)SimulationClock.StepSeconds;
    static readonly DriverParams P = TestMaps.AverageDriver;

    [Fact]
    public void ReachesDesiredSpeedOnAnEmptyRoad()
    {
        float v = 0, v0 = Units.MphToMetersPerSecond(35);
        for (int i = 0; i < 2000; i++)
            v += Idm.Acceleration(P, v, v0) * Dt;
        Assert.InRange(v, v0 * 0.99f, v0);
    }

    [Fact]
    public void StopsBehindAStoppedCarWithinMaxBraking()
    {
        float v = Units.MphToMetersPerSecond(35), x = 0, obstacle = 150;
        for (int i = 0; i < 2000; i++)
        {
            float a = Idm.Acceleration(P, v, Units.MphToMetersPerSecond(35), obstacle - x, 0);
            Assert.True(a >= -P.MaxBraking);
            v = MathF.Max(0, v + a * Dt);
            x += v * Dt;
        }
        Assert.True(v < 0.01f);
        Assert.InRange(obstacle - x, P.MinGap * 0.9f, P.MinGap * 1.5f);
    }

    [Fact]
    public void SlowsDownAboveTheDesiredSpeedAtComfortableBraking() =>
        Assert.Equal(-P.ComfortableBraking, Idm.Acceleration(P, Units.MphToMetersPerSecond(45), Units.MphToMetersPerSecond(25)));
}
