using Traffic.Core;

namespace Traffic.Core.Tests;

public class SimulationTests
{
    [Fact]
    public void AdvanceRunsSteps()
    {
        var simulation = new Simulation();
        simulation.Advance(1.0);
        Assert.Equal(20, simulation.Tick);
        Assert.Equal(1.0, simulation.SimTimeSeconds, 9);
    }

    [Fact]
    public void PausedDoesNotTick()
    {
        var simulation = new Simulation();
        simulation.Clock.Paused = true;
        simulation.Advance(1.0);
        Assert.Equal(0, simulation.Tick);
    }
}
