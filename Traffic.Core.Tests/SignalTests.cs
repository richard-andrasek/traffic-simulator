using System.Numerics;
using Traffic.Core;
using static Traffic.Core.Tests.TestMaps;

namespace Traffic.Core.Tests;

/// <summary>Traffic lights without cars: the automatic plan, its times and the running controller (MILESTONE_7A).</summary>
public class SignalTests
{
    static float Mph(float mph) => Units.MphToMetersPerSecond(mph);

    /// <summary>Roads from the origin out to each point, with a light at the origin (Node 1).</summary>
    static RoadNetwork Star(params (float X, float Y, RoadType Type)[] arms)
    {
        var net = new RoadNetwork();
        foreach (var (x, y, type) in arms)
            Assert.Null(NetworkEditor.AddRoad(net, net.Nodes.Count == 0 ? Free(0, 0) : new RoadAnchor.AtNode(NodeAt(net, 0, 0)), Free(x, y), out _, type));
        Assert.Null(NetworkEditor.SetSignal(net, NodeAt(net, 0, 0), true));
        return net;
    }

    [Fact]
    public void OppositeApproachesShareAPhaseAndTheMainOneGoesFirst()
    {
        const RoadType one = RoadType.SingleLane, two = RoadType.TwoLane;
        // Road ids follow the arms: 1, 2, 3, …
        List<int[]> Phases(RoadNetwork net) => SignalPlan.Phases(net, NodeAt(net, 0, 0));
        Assert.Equal([[1, 2], [3, 4]], Phases(Star((-200, 0, one), (200, 0, one), (0, -200, one), (0, 200, one))));
        Assert.Equal([[3, 4], [1, 2]], Phases(Star((-200, 0, one), (200, 0, one), (0, -200, two), (0, 200, two)))); // most lanes
        Assert.Equal([[2, 3], [1]], Phases(Star((0, 200, one), (-200, 0, one), (200, 0, one))));                      // a T: the stem last
        // Five ways: west–east is the main phase, then clockwise (y down) from the west: north–south, then the northeast arm.
        Assert.Equal([[1, 2], [4, 5], [3]], Phases(Star((-200, 0, one), (200, 0, one), (150, -150, one), (0, -200, one), (0, 200, one))));
        // A one-way road out of the Node is no approach.
        Assert.Equal([[1, 2], [4]], Phases(Star((-200, 0, one), (200, 0, one), (0, -200, RoadType.OneWay), (0, 200, one))));
    }

    [Fact]
    public void YellowAndAllRedComeFromSpeedAndWidth()
    {
        Assert.Equal(3.2f, SignalPlan.Yellow(Mph(30)), 3);
        Assert.Equal(4.3f, SignalPlan.Yellow(Mph(45)), 3);
        Assert.Equal(5.1f, SignalPlan.Yellow(Mph(55)), 3); // 5.03 s, rounded up
        Assert.Equal(3, SignalPlan.Yellow(Mph(15)), 3);
        Assert.Equal(6, SignalPlan.Yellow(Mph(90)), 3);
        Assert.Equal(1, SignalPlan.AllRed(Mph(45), 5), 3);
        Assert.True(SignalPlan.AllRed(Mph(35), 25) > SignalPlan.AllRed(Mph(35), 15));
        Assert.Equal(2.5f, SignalPlan.AllRed(Mph(15), 60), 3);
    }

    [Fact]
    public void ThePostedLimitSetsThePhasesYellow()
    {
        var net = Star((-200, 0, RoadType.SingleLane), (200, 0, RoadType.SingleLane), (0, -200, RoadType.SingleLane), (0, 200, RoadType.SingleLane));
        Assert.Null(NetworkEditor.AddSign(net, 1, 0.5f, false, Mph(45), out _)); // drawn out from the light: into it is backward
        var plan = LaneGraph.Build(net).Signals[NodeAt(net, 0, 0)];
        Assert.Equal(4.3f, plan[0].Yellow, 3);
        Assert.Equal(3.6f, plan[1].Yellow, 3); // no sign: 35 mph
    }

    static readonly SignalPhase[] Plan = [new([1, 2], 4, 2), new([3], 3, 1)];
    static readonly float[] Greens = [30, 20];

    [Fact]
    public void AControllerRunsGreenYellowAllRedPhaseByPhase()
    {
        var signal = new SignalController(Plan, Greens, 0);
        Assert.Equal(60, signal.Cycle);
        var seen = new List<(int, SignalInterval, double Seconds)>();
        for (int i = 0; i < 1800; i++) // 90 s: one and a half cycles
        {
            if (seen.Count == 0 || (seen[^1].Item1, seen[^1].Item2) != (signal.Phase, signal.Interval))
                seen.Add((signal.Phase, signal.Interval, 0));
            seen[^1] = seen[^1] with { Seconds = seen[^1].Seconds + SimulationClock.StepSeconds };
            Assert.True(signal.LightOf(0) == SignalLight.Red || signal.LightOf(1) == SignalLight.Red);
            signal.Advance(SimulationClock.StepSeconds);
        }
        (int, SignalInterval, double)[] expected =
        [
            (0, SignalInterval.Green, 30), (0, SignalInterval.Yellow, 4), (0, SignalInterval.AllRed, 2),
            (1, SignalInterval.Green, 20), (1, SignalInterval.Yellow, 3), (1, SignalInterval.AllRed, 1), (0, SignalInterval.Green, 30),
        ];
        Assert.Equal(expected, seen.Select(s => (s.Item1, s.Item2, Math.Round(s.Seconds, 3))));
    }

    [Fact]
    public void SecondsToRedCountsThroughTheRed()
    {
        var signal = new SignalController(Plan, Greens, 0);
        signal.Advance(31);
        Assert.Equal(3, signal.SecondsToRed(0), 3);
        signal.Advance(6); // 1 s into the other green, 3 s after this one's yellow ended
        Assert.Equal(-3, signal.SecondsToRed(0), 3);
    }

    [Fact]
    public void LightsStartAtTheirOwnRandomPoint()
    {
        (double, int, SignalInterval) State(RoadNetwork net, int node)
        {
            var signal = Run(net, 0.05).Signals[node];
            return (signal.SecondsLeft, signal.Phase, signal.Interval);
        }
        var net = Cross();
        Assert.Null(NetworkEditor.AddRoad(net, Free(100, -100), Free(100, 100), out _));
        int first = NodeAt(net, 0, 0), second = NodeAt(net, 100, 0);
        Assert.Null(NetworkEditor.SetSignal(net, first, true));
        var alone = State(net, first);
        Assert.Equal(alone, State(net, first));
        Assert.Null(NetworkEditor.SetSignal(net, second, true));
        Assert.Equal(alone, State(net, first));
        Assert.NotEqual(alone, State(net, second));
    }

    [Fact]
    public void EditsRetimeARunningLightAndOnlyNewPhasesRestartIt()
    {
        var net = Cross();
        int center = NodeAt(net, 0, 0);
        Assert.Null(NetworkEditor.SetSignal(net, center, true));
        var sim = Run(net, 10);
        SignalController signal = sim.Signals[center];
        Assert.Null(NetworkEditor.SetGreen(net, center, 1, 45));
        sim.Step();
        Assert.Same(signal, sim.Signals[center]);
        Assert.Equal(75, net.Nodes[center].Signal!.Greens.Sum());
        Assert.Null(NetworkEditor.AddRoad(net, new RoadAnchor.AtNode(center), Free(100, 100), out _));
        sim.Clock.Paused = true;
        sim.Advance(0.1); // shows even while paused
        signal = sim.Signals[center];
        Assert.Equal((2, SignalInterval.AllRed, 2.0), (signal.Phase, signal.Interval, signal.SecondsLeft));
        Assert.Null(NetworkEditor.SetSignal(net, center, false));
        sim.Step();
        Assert.Empty(sim.Signals);
    }
}
