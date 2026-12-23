using System.Numerics;

namespace Traffic.Core;

public enum CarActivity { Driving, Following, SlowingForTurn, SlowingForCurve, Yielding, WaitingForRoom, WaitingToExit, ChangingLane, WaitingToMerge, Hesitating,
                          StoppingAtSign, WaitingForGap, WavingOut,
                          StoppingAtRed, StoppedAtRed, StoppingForYellow, GoingOnYellow, RunningARed }

public enum YellowChoice { Stop, Go }

/// <summary>One car, with its own specs and driver.</summary>
public sealed class Car(int id, int origin, float limit, float hue, CarSpecs specs, Traits traits)
{
    const int PerceptionTicks = 120; // 6 s: the longest reaction time plus a distraction blank

    public int Id { get; } = id;
    public CarSpecs Specs { get; } = specs;
    public float Length => Specs.Length;
    public float Width => Specs.Width;

    /// <summary>Rolled at spawn; replaced by Simulation.RerollDrivers.</summary>
    public Traits Traits { get; internal set; } = traits;

    /// <summary>This tick's driving parameters, from Traits, Specs and Frustration.</summary>
    public DriverParams Params { get; internal set; } = Personality.Params(traits, specs, 0);

    /// <summary>0–1: builds while stuck well under the desired speed (MILESTONE_5 section 4.6).</summary>
    public float Frustration { get; internal set; }

    public float EffectiveAggression => 100 * Personality.EffectiveAggression(Traits, Frustration);

    /// <summary>Sideways weaving and lane-line drift (m, positive to the right); drawing only until accidents.</summary>
    public float Wander { get; internal set; }

    public int Origin { get; } = origin;
    public int Destination { get; internal set; }

    /// <summary>The road-level route: one link per road, ending at the destination. LinkIndex is the link of the lane
    /// the car is on, or (on a connector) the lane it is heading into.</summary>
    public IReadOnlyList<LinkId> Links { get; internal set; } = [];
    public int LinkIndex { get; internal set; }

    /// <summary>Lanes and connectors ahead if the car stays in its lane (LaneGraph.Path), rebuilt after every lane
    /// change. It ends early when its lane doesn't lead on along Links. Its front bumper is Distance meters along
    /// Route[RouteIndex].</summary>
    public IReadOnlyList<Segment> Route { get; internal set; } = [];
    public int RouteIndex { get; internal set; }
    public float Distance { get; internal set; }
    public Segment Segment => Route[RouteIndex];

    public float Speed { get; internal set; }
    public float Acceleration { get; internal set; }

    /// <summary>The limit the driver believes applies (m/s): the last sign they saw, or their road end's default.</summary>
    public float RememberedLimit { get; internal set; } = limit;

    /// <summary>The limit that really applies: the last sign passed, seen or not.</summary>
    public float ActualLimit { get; internal set; } = limit;

    /// <summary>Front bumper and heading (radians), now and one tick ago, so views can interpolate.</summary>
    public Vector2 Position { get; internal set; }
    public float Heading { get; internal set; }
    public Vector2 PreviousPosition { get; internal set; }
    public float PreviousHeading { get; internal set; }

    /// <summary>Sideways distance (positive to the right) still to slide after a lane change; drawing only.</summary>
    public float LateralOffset { get; internal set; }

    /// <summary>0–1, for drawing.</summary>
    public float Hue { get; } = hue;

    public CarActivity Doing { get; internal set; }

    /// <summary>Seconds it has been standing still, wherever that is (a sign, a light, a queue); 0 while moving.</summary>
    public float StoppedSeconds { get; internal set; }

    /// <summary>Sim time it started waiting at a stop line; the longest waiter breaks a deadlock.</summary>
    internal double? WaitingSince { get; set; }

    /// <summary>The intersection connector the car has committed to; nobody else enters a conflicting one meanwhile.</summary>
    internal Connector? Reserved { get; set; }

    internal double LastLaneChange { get; set; } = double.NegativeInfinity;

    /// <summary>This tick's desired speed (limit, lowered for turns and bends ahead).</summary>
    internal float DesiredSpeed { get; set; }

    /// <summary>Zipper: a car waiting to merge into this car's lane, which this car holds back for.</summary>
    internal Car? LetIn { get; set; }
    internal double LastLetIn { get; set; } = double.NegativeInfinity;

    /// <summary>Waving out: a waiting side-road car this car holds back at its line for (MILESTONE_6_B).</summary>
    internal Car? WavingOut { get; set; }
    internal double WaveSince { get; set; }
    internal bool WaveRolled { get; set; } // asked once per junction

    /// <summary>This tick's leader, as found before anyone moved.</summary>
    internal float? LeaderGap { get; set; }
    internal float LeaderSpeed { get; set; }

    /// <summary>0–2π: this car's own phase for speed swings and weaving.</summary>
    internal float Phase { get; init; }
    internal double BlankUntil { get; set; }
    internal (int Side, double Since)? WantChange { get; set; }
    internal double? ClearSince { get; set; }

    /// <summary>What the driver decided when it saw the yellow (or red) ahead; null while undecided, on green and past the line.</summary>
    internal YellowChoice? YellowChoice { get; set; }

    /// <summary>It came to a stop for the light, so it starts up with its stop pause on green.</summary>
    internal bool StoppedForLight { get; set; }

    /// <summary>It stood in the queue at a light and isn't up to speed again yet.</summary>
    internal bool LeavingQueue { get; set; }

    /// <summary>At the junction ahead (all cleared on committing): the stop is done, the gap misjudgment rolled for it,
    /// and whether the driver has rolled to pull into the box to wait for an oncoming gap, or (at a light) without
    /// room on the far side.</summary>
    internal bool StopDone { get; set; }
    internal float? GapJudgement { get; set; }
    internal bool PullInRolled { get; set; }
    internal bool BlockBoxRolled { get; set; }

    /// <summary>Distance along its left-turn connector where it waits for an oncoming gap, if it pulled in.</summary>
    internal float? WaitInBoxAt { get; set; }

    /// <summary>The intersection connector this car has rolled its turn mistakes for; sudden braking starts this far
    /// from the line (negative: none) and lasts until BrakeUntil.</summary>
    internal Connector? Considered { get; set; }
    internal float BrakeAt { get; set; } = -1;
    internal double BrakeUntil { get; set; } = double.NegativeInfinity;

    /// <summary>Lane-line drift: sideways amplitude (m) and when it started.</summary>
    internal (float Amplitude, double Since)? Drift { get; set; }

    // Perception: each tick's reading of the leader, kept for a reaction time (MILESTONE_5 section 4.5).
    readonly (long Taken, float? Gap, float LeaderSpeed, float Speed)[] seen = new (long, float?, float, float)[PerceptionTicks];
    long firstSeen = long.MaxValue;

    /// <summary>Records this tick's reading; during a distraction blank (blank) the last reading is kept instead.</summary>
    internal void See(long tick, bool blank)
    {
        if (blank && firstSeen <= tick - 1)
            seen[tick % PerceptionTicks] = seen[(tick - 1) % PerceptionTicks];
        else
            seen[tick % PerceptionTicks] = (tick, LeaderGap, LeaderSpeed, Speed);
        firstSeen = Math.Min(firstSeen, tick);
    }

    /// <summary>Forget older readings (after a lane change the driver has just looked at the new lane).</summary>
    internal void ForgetPerception() => firstSeen = long.MaxValue;

    /// <summary>The leader as seen `reaction` seconds ago, carried forward to now as if both cars kept their speeds.</summary>
    internal (float? Gap, float Speed) Perceived(long tick, float reaction)
    {
        long at = Math.Max(tick - (long)MathF.Round(reaction / (float)SimulationClock.StepSeconds), firstSeen);
        var (taken, gap, leaderSpeed, speed) = seen[at % PerceptionTicks];
        float age = (tick - taken) * (float)SimulationClock.StepSeconds;
        return gap is float g ? (MathF.Max(0, g + age * (leaderSpeed - speed)), leaderSpeed) : (null, 0);
    }

    /// <summary>Front bumper on the path, pointing at the rear bumper's spot one car length back along it, so both
    /// ends stay on the lane through a turn. Before the start of the route the path is extended straight back.</summary>
    internal void UpdatePose()
    {
        Position = Segment.At(Distance).Point;
        float back = Distance - Length;
        int k = RouteIndex;
        while (back < 0 && k > 0)
            back += Route[--k].Length;
        var (rear, direction) = Route[k].At(MathF.Max(back, 0));
        rear += direction * MathF.Min(back, 0);
        Heading = MathF.Atan2(Position.Y - rear.Y, Position.X - rear.X);
        Position += (LateralOffset + Wander) * new Vector2(-MathF.Sin(Heading), MathF.Cos(Heading));
    }
}
