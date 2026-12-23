namespace Traffic.Core;

/// <summary>What a map stores about a traffic light: green seconds per phase. The rest is worked out from the roads.</summary>
public sealed record SignalSettings(IReadOnlyList<float> Greens)
{
    public const float MinGreen = 5, MaxGreen = 120;

    public static bool IsValidGreen(float seconds) => seconds is >= MinGreen and <= MaxGreen;

    /// <summary>30 s for the main phase, 20 s for the others.</summary>
    public static SignalSettings Default(int phases) => new([.. Enumerable.Range(0, phases).Select(i => i == 0 ? 30f : 20f)]);
}

/// <summary>Approach roads that are green together (none: the time a joint's traffic is held), and the seconds of yellow and all-red that end their green.</summary>
public sealed record SignalPhase(IReadOnlyList<int> Roads, float Yellow, float AllRed);

/// <summary>The automatic plan of a light (MILESTONE_7A sections 4.2 and 4.3).</summary>
public static class SignalPlan
{
    static readonly float DefaultApproachSpeed = Units.MphToMetersPerSecond(35); // approaches without a speed sign
    const float YellowReaction = 1;                              // s: the ITE yellow formula's reaction time …
    const float YellowDeceleration = 10 * Units.MetersPerFoot;   // … and braking, m/s²
    const float MinYellow = 3, MaxYellow = 6, MinAllRed = 1, MaxAllRed = 2.5f;
    const float ClearingLength = 20 * Units.MetersPerFoot;       // a car's length, to clear the far side

    /// <summary>The approach roads of each phase: opposite approaches together (not at a merge), the others on their own. The phase
    /// with the most lanes goes first (ties to the lower road id), then clockwise.
    /// A joint has nothing to alternate with: all its traffic goes together, then a phase without roads holds it.</summary>
    public static List<int[]> Phases(RoadNetwork network, int nodeId)
    {
        var left = network.ApproachesTo(nodeId).Select(r => r.Id).Order().ToList();
        if (network.RoadsAt(nodeId).Count == 2)
            return [[.. left], []];
        var phases = new List<int[]>();
        bool pairs = network.KindOf(nodeId) == NodeKind.Intersection; // at a merge everyone heads for the same road: one at a time
        while (pairs && left.SelectMany(a => left.Where(b => b > a), (a, b) => new[] { a, b }).Where(p => LaneGraph.Opposite(network, nodeId, p[0], p[1]))
            .MaxBy(p => Polyline.AngleBetween(network.DirectionFrom(p[0], nodeId), network.DirectionFrom(p[1], nodeId))) is { } pair)
        {
            phases.Add(pair);
            left.RemoveAll(pair.Contains);
        }
        phases.AddRange(left.Select(r => new[] { r }));
        if (phases.Count == 0)
            return phases;

        int Lanes(int roadId) => RoadTypes.LanesEachWay(network.Roads[roadId]) is var (forward, backward) && network.Roads[roadId].NodeB == nodeId ? forward : backward;
        float Angle(int roadId) => network.DirectionFrom(roadId, nodeId) is var d ? MathF.Atan2(d.Y, d.X) : 0; // y-down: grows clockwise
        int[] main = phases.OrderByDescending(p => p.Sum(Lanes)).ThenBy(p => p[0]).First();
        return [main, .. phases.Where(p => p != main).OrderBy(p => p.Min(r => (Angle(r) - Angle(main[0]) + 2 * MathF.PI) % (2 * MathF.PI)))];
    }

    internal static List<SignalPhase> Automatic(RoadNetwork network, LaneGraph graph, int nodeId) => [.. Phases(network, nodeId).Select(roads =>
    {
        if (roads.Length == 0)
            return new SignalPhase(roads, 0, 0);
        float speed = roads.Max(r => graph.LanesOf(LaneGraph.In(network, r, nodeId)).First(l => l.Pocket == Pockets.None).Signs is [.., var last] ? last.Limit : DefaultApproachSpeed);
        var paths = graph.ConnectorsAt(nodeId).Where(c => roads.Contains(c.From.RoadId)).ToList();
        // The stem of a T has nothing straight on: its longest turn counts.
        float width = paths.Where(c => c.Turn == Turn.Straight).DefaultIfEmpty(paths.MaxBy(c => c.Length)).Max(c => c?.Length ?? 0);
        return new SignalPhase(roads, Yellow(speed), AllRed(speed, width));
    })];

    /// <summary>ITE: long enough to stop comfortably or else reach the line.</summary>
    public static float Yellow(float speed) => Math.Clamp(RoundUp(YellowReaction + speed / (2 * YellowDeceleration)), MinYellow, MaxYellow);

    /// <summary>Long enough for a car that entered at the last moment to clear the box.</summary>
    public static float AllRed(float speed, float width) => Math.Clamp(RoundUp((width + ClearingLength) / speed), MinAllRed, MaxAllRed);

    static float RoundUp(float seconds) => MathF.Ceiling(seconds * 10 - 0.001f) / 10; // to 0.1 s, forgiving float error
}
