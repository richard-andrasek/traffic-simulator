namespace Traffic.Core;

public enum SignalInterval { Green, Yellow, AllRed }

public enum SignalLight { Red, Yellow, Green }

/// <summary>The running state of one traffic light: each phase goes green, yellow, all-red, then the next one starts.</summary>
public sealed class SignalController
{
    const double RestartAllRed = 2; // seconds, before phase 1, after the light's phases changed

    IReadOnlyList<SignalPhase> plan;
    IReadOnlyList<float> greens;
    double sinceRed = double.PositiveInfinity; // since the last yellow ended

    /// <summary>Starts at the given fraction (0–1) of its cycle, or null: all-red, then phase 1.</summary>
    internal SignalController(IReadOnlyList<SignalPhase> plan, IReadOnlyList<float> greens, double? start)
    {
        (this.plan, this.greens) = (plan, greens);
        SecondsLeft = Duration;
        if (start is double fraction)
            Advance(fraction * Cycle);
        else
            (Phase, Interval, SecondsLeft) = (plan.Count - 1, SignalInterval.AllRed, RestartAllRed);
    }

    /// <summary>Index into the plan: the phase that is green, or whose green just ended.</summary>
    public int Phase { get; private set; }
    public SignalInterval Interval { get; private set; }
    public double SecondsLeft { get; private set; }

    public float Cycle => greens.Sum() + plan.Sum(p => p.Yellow + p.AllRed);

    float Duration => Interval switch { SignalInterval.Green => greens[Phase], SignalInterval.Yellow => plan[Phase].Yellow, _ => plan[Phase].AllRed };

    /// <summary>Seconds this interval has run.</summary>
    internal double Elapsed => Duration - SecondsLeft;

    public SignalLight LightOf(int phase) => phase != Phase ? SignalLight.Red : Interval switch
    {
        SignalInterval.Green => SignalLight.Green,
        SignalInterval.Yellow => SignalLight.Yellow,
        _ => SignalLight.Red,
    };

    /// <summary>For a phase that isn't green: seconds until it turns red, or (negative) how long ago it did.</summary>
    internal double SecondsToRed(int phase)
    {
        if (LightOf(phase) == SignalLight.Yellow)
            return SecondsLeft;
        int ended = Interval == SignalInterval.AllRed ? Phase : (Phase + plan.Count - 1) % plan.Count;
        return phase == ended ? -sinceRed : double.NegativeInfinity;
    }

    internal void Advance(double seconds)
    {
        const double rounding = 1e-6; // steps don't add up exactly to an interval
        SecondsLeft -= seconds;
        sinceRed += seconds;
        while (SecondsLeft <= rounding)
        {
            switch (Interval)
            {
                case SignalInterval.Green:
                    Interval = SignalInterval.Yellow;
                    break;
                case SignalInterval.Yellow:
                    (Interval, sinceRed) = (SignalInterval.AllRed, -SecondsLeft);
                    break;
                default:
                    (Interval, Phase) = (SignalInterval.Green, (Phase + 1) % plan.Count);
                    break;
            }
            SecondsLeft += Duration;
        }
    }

    internal bool HasPhases(IReadOnlyList<SignalPhase> other) => plan.Count == other.Count && plan.Zip(other).All(p => p.First.Roads.SequenceEqual(p.Second.Roads));

    /// <summary>New times for the same phases; the light keeps running.</summary>
    internal void Retime(IReadOnlyList<SignalPhase> plan, IReadOnlyList<float> greens)
    {
        (this.plan, this.greens) = (plan, greens);
        SecondsLeft = Math.Min(SecondsLeft, Duration);
    }
}
