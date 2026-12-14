namespace Traffic.Core;

/// <summary>Turns real elapsed time into a whole number of fixed simulation steps.</summary>
public sealed class SimulationClock
{
    public const double StepSeconds = 0.05; // 20 Hz

    /// <summary>Cap after a long stall (window dragged, debugger break); excess time is dropped.</summary>
    public const int MaxStepsPerAdvance = 40;

    // Absorbs floating-point error so that e.g. 1.0 s at 20 Hz is 20 steps, not 19.
    const double StepRoundingTolerance = 1e-9;

    double accumulatorSeconds;
    int speedMultiplier = 1;

    public bool Paused { get; set; }

    /// <summary>1, 2, 4 or 8.</summary>
    public int SpeedMultiplier
    {
        get => speedMultiplier;
        set => speedMultiplier = value is 1 or 2 or 4 or 8
            ? value
            : throw new ArgumentOutOfRangeException(nameof(value), value, "Speed must be 1, 2, 4 or 8.");
    }

    /// <summary>How far between the last step and the next, 0 to 1.</summary>
    public double Alpha => accumulatorSeconds / StepSeconds;

    /// <summary>Adds real time and returns how many fixed steps to run now.</summary>
    public int Advance(double realSeconds)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(realSeconds);
        if (Paused)
            return 0;

        accumulatorSeconds += realSeconds * speedMultiplier;
        int steps = (int)Math.Floor(accumulatorSeconds / StepSeconds + StepRoundingTolerance);
        if (steps >= MaxStepsPerAdvance)
        {
            accumulatorSeconds = 0;
            return MaxStepsPerAdvance;
        }
        accumulatorSeconds = Math.Max(0, accumulatorSeconds - steps * StepSeconds);
        return steps;
    }
}
