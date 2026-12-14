using Traffic.Core;

namespace Traffic.Core.Tests;

public class SimulationClockTests
{
    [Fact]
    public void OneSecondAtNormalSpeedIsTwentySteps() =>
        Assert.Equal(20, new SimulationClock().Advance(1.0));

    [Theory]
    [InlineData(0.5, 4)]
    [InlineData(0.25, 8)]
    public void SpeedMultiplierScalesSteps(double seconds, int speed)
    {
        var clock = new SimulationClock { SpeedMultiplier = speed };
        Assert.Equal(40, clock.Advance(seconds));
    }

    [Fact]
    public void RemainderCarriesOver()
    {
        var clock = new SimulationClock();
        Assert.Equal(0, clock.Advance(0.03));
        Assert.Equal(1, clock.Advance(0.03));
        Assert.Equal(0.2, clock.Alpha, 9);
    }

    [Fact]
    public void PausedBuildsUpNoTime()
    {
        var clock = new SimulationClock { Paused = true };
        Assert.Equal(0, clock.Advance(1.0));
        clock.Paused = false;
        Assert.Equal(0, clock.Advance(0.0));
        Assert.Equal(0, clock.Alpha);
    }

    [Fact]
    public void LongStallIsCappedAndExcessDropped()
    {
        var clock = new SimulationClock();
        Assert.Equal(SimulationClock.MaxStepsPerAdvance, clock.Advance(10.0));
        Assert.Equal(1, clock.Advance(0.05));
    }

    [Fact]
    public void InvalidSpeedThrows() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new SimulationClock { SpeedMultiplier = 3 });

    [Fact]
    public void NegativeTimeThrows() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new SimulationClock().Advance(-1));
}
