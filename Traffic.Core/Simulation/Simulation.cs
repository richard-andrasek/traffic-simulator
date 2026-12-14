namespace Traffic.Core;

/// <summary>The object the view talks to.</summary>
public sealed class Simulation
{
    public SimulationClock Clock { get; } = new();

    /// <summary>Replaced as a whole by File ▸ New and Open.</summary>
    public RoadNetwork Network { get; set; } = new();

    /// <summary>Fixed steps run so far.</summary>
    public long Tick { get; private set; }

    public double SimTimeSeconds => Tick * SimulationClock.StepSeconds;

    public void Advance(double realSeconds)
    {
        for (int steps = Clock.Advance(realSeconds); steps > 0; steps--)
            Step();
    }

    /// <summary>One fixed step. Later milestones add spawning, cars and lights here.</summary>
    public void Step() => Tick++;
}
