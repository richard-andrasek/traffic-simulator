using System.Numerics;
using Traffic.Core;
using static Traffic.Core.Tests.TestMaps;

namespace Traffic.Core.Tests;

/// <summary>Cars at traffic lights (MILESTONE_7A). All traits off unless said.</summary>
public class TrafficLightTests
{
    static TraitSettings Only(Trait trait, float weight) => TraitSettings.Off.With(trait, new(true, weight));

    /// <summary>Cross() with a light, and rates per end (west, east, north, south) as (generator, sink).</summary>
    static RoadNetwork Lit((float, float) west, (float, float) east, (float, float) north, (float, float) south)
    {
        var net = Cross();
        foreach (var (x, y, (gen, sink)) in new[] { (-200f, 0f, west), (200, 0, east), (0, -200, north), (0, 200, south) })
            SetEnd(net, NodeAt(net, x, y), gen, sink);
        Assert.Null(NetworkEditor.SetSignal(net, NodeAt(net, 0, 0), true));
        return net;
    }

    static float ToLine(Car car) => car.Segment is Lane lane ? lane.Length - car.Distance : 0;

    /// <summary>Every car that drives over a line at a light: what the light showed it, how long ago its yellow ended
    /// (negative before) and what it had decided.</summary>
    sealed class Entries
    {
        readonly Dictionary<int, YellowChoice?> approaching = [];
        public readonly List<(Car Car, SignalLight Light, double RedAge, YellowChoice? Choice)> All = [];

        public void Watch(Simulation sim)
        {
            foreach (Car car in sim.Cars)
                if (car.Segment is Lane)
                    approaching[car.Id] = car.YellowChoice;
                else if (car.Segment is Connector { Phase: int phase } c && approaching.Remove(car.Id, out var choice))
                    All.Add((car, sim.Signals[c.NodeId].LightOf(phase), -sim.Signals[c.NodeId].SecondsToRed(phase), choice));
        }
    }

    [Fact]
    public void CarsStopAtTheLineOnRedAndGoOnGreen()
    {
        var net = Lit((6, 0), (0, 60), (0, 0), (0, 0));
        var stopped = new HashSet<int>();
        var entries = new Entries();
        bool started = false;
        var sim = Run(net, 400, s =>
        {
            entries.Watch(s);
            foreach (Car car in s.Cars.Where(c => c.Doing == CarActivity.StoppedAtRed && c.Speed < 0.01f))
            {
                Assert.InRange(ToLine(car), 0, 1.5f);
                stopped.Add(car.Id);
            }
            started |= s.Cars.Any(c => c.Doing == CarActivity.Hesitating);
        }, TraitSettings.Off);
        Assert.True(stopped.Count >= 4, $"{stopped.Count} stopped");
        Assert.True(started);
        Assert.True(entries.All.Count > 20);
        Assert.DoesNotContain(entries.All, e => e.Light == SignalLight.Red);
        Assert.True(sim.StatsAt(NodeAt(net, 200, 0)).Absorbed > 20);
    }

    [Fact]
    public void AtYellowACarStopsIfItCanAndOtherwiseGoes()
    {
        var net = Lit((15, 0), (0, 60), (0, 0), (0, 0));
        Assert.Null(NetworkEditor.SetGreen(net, NodeAt(net, 0, 0), 0, 10));
        Assert.Null(NetworkEditor.SetGreen(net, NodeAt(net, 0, 0), 1, 5));
        var decided = new Dictionary<int, (YellowChoice Choice, float Braking)>();
        var entries = new Entries();
        Run(net, 900, s =>
        {
            entries.Watch(s);
            foreach (Car car in s.Cars.Where(c => c.YellowChoice is not null && c.Speed > 5 && c.Segment is Lane))
                decided.TryAdd(car.Id, (car.YellowChoice!.Value, car.Speed * car.Speed / (2 * ToLine(car))));
        }, TraitSettings.Off);
        // Read after the tick it was decided in, so a little past the decision.
        Assert.True(decided.Values.Count(d => d.Choice == YellowChoice.Go) >= 5);
        Assert.All(decided.Values, d => Assert.True(d.Choice == YellowChoice.Go ? d.Braking > 2.9f : d.Braking < 3.3f, $"{d.Choice} at {d.Braking} m/s²"));
        Assert.Contains(entries.All, e => e.Light == SignalLight.Yellow);
        Assert.DoesNotContain(entries.All, e => e.Light == SignalLight.Red);
    }

    [Fact]
    public void OnlyRuleBreakersRunFreshReds()
    {
        List<double> RedAges(TraitSettings drivers)
        {
            var net = Lit((6, 0), (0, 60), (0, 0), (0, 0));
            Assert.Null(NetworkEditor.SetGreen(net, NodeAt(net, 0, 0), 0, 15));
            Assert.Null(NetworkEditor.SetGreen(net, NodeAt(net, 0, 0), 1, 5));
            var entries = new Entries();
            Run(net, 3000, entries.Watch, drivers);
            Assert.True(entries.All.Count > 100, $"{entries.All.Count} got through");
            return [.. entries.All.Where(e => e.Light == SignalLight.Red).Select(e => e.RedAge)];
        }
        Assert.Empty(RedAges(TraitSettings.Off));
        var breakers = RedAges(Only(Trait.RuleBreaking, 100));
        Assert.True(breakers.Count >= 3, $"{breakers.Count} ran a red");
        Assert.All(breakers, age => Assert.InRange(age, 0, 2.1));
    }

    [Theory]
    [InlineData(false, 1400, 2100)]
    [InlineData(true, 1700, 1900)] // default drivers: the plan's target
    public void AQueueDrainsAtARealisticRate(bool defaultDrivers, int least, int most)
    {
        var net = Lit((60, 0), (0, 60), (0, 0), (0, 0));
        int center = NodeAt(net, 0, 0), east = NodeAt(net, 200, 0);
        Assert.Null(NetworkEditor.SetGreen(net, center, 0, 40));
        // Per green: the crossing times of the first 15 cars; headways from the 4th on, when the start-up is over.
        var headways = new List<double>();
        var crossed = new List<double>();
        var seen = new HashSet<int>();
        Run(net, 1500, s =>
        {
            if (s.Signals[center].LightOf(0) != SignalLight.Green)
            {
                if (crossed.Count >= 10)
                    headways.AddRange(crossed.Zip(crossed.Skip(1), (a, b) => b - a).Skip(3));
                crossed.Clear();
            }
            foreach (Car car in s.Cars.Where(c => c.Segment is Connector))
                if (seen.Add(car.Id) && s.Signals[center].LightOf(0) == SignalLight.Green && crossed.Count < 15)
                    crossed.Add(s.SimTimeSeconds);
        }, defaultDrivers ? TraitSettings.Default : TraitSettings.Off);
        Assert.True(headways.Count > 50, $"{headways.Count} headways");
        Assert.InRange(3600 / headways.Average(), least, most);
    }

    [Fact]
    public void TheFirstLeftTurnerWaitsInTheBoxAndFinishesAtTheEndOfTheGreen()
    {
        var net = Lit((5, 0), (25, 60), (0, 60), (0, 0)); // west cars go north (left) or east; east cars go north (right) or on west
        int west = NodeAt(net, -200, 0), center = NodeAt(net, 0, 0);
        Assert.Null(NetworkEditor.SetRoadEnd(net, west, new RoadEnd(5, 60, Units.MphToMetersPerSecond(35))));
        int waited = 0, oncomingPassed = 0, finishedLate = 0;
        double waitingAtRed = 0, longest = 0;
        var inBox = new HashSet<int>();
        Run(net, 900, s =>
        {
            foreach (Car car in s.Cars.Where(c => c.Segment is Connector { Turn: Turn.Left }))
            {
                var box = (Connector)car.Segment;
                bool red = s.Signals[center].LightOf(box.Phase!.Value) == SignalLight.Red;
                if (car.WaitInBoxAt is not null)
                {
                    waited += inBox.Add(car.Id) ? 1 : 0;
                    oncomingPassed += s.Cars.Any(o => o.Segment is Connector oc && s.Lanes.OppositeLeft(box, oc)) ? 1 : 0;
                    longest = Math.Max(longest, waitingAtRed = red ? waitingAtRed + SimulationClock.StepSeconds : 0);
                }
                else if (red && inBox.Remove(car.Id))
                    finishedLate++;
            }
        }, TraitSettings.Off);
        Assert.True(waited > 10, $"{waited} waited in the box");
        Assert.True(oncomingPassed > 0);
        Assert.True(finishedLate > 0);
        Assert.True(longest < 3, $"waited {longest} s in the box for traffic that has a red");
    }

    /// <summary>Two cars' bodies overlap: any of three discs along one touches any along the other.</summary>
    static bool Overlap(Car a, Car b)
    {
        static IEnumerable<Vector2> Discs(Car c) => new[] { 0.2f, 0.5f, 0.8f }.Select(f => c.Position - f * c.Length * new Vector2(MathF.Cos(c.Heading), MathF.Sin(c.Heading)));
        return Vector2.Distance(a.Position, b.Position) < 10 && Discs(a).Any(p => Discs(b).Any(q => Vector2.Distance(p, q) < 0.8f * MathF.Min(a.Width, b.Width)));
    }

    [Fact]
    public void ALitGridKeepsMovingWithoutCollisionsOrOldReds()
    {
        // A two-lane road crossing a 45 mph arterial (4-way) and ending on a side street (T), default drivers.
        var net = new RoadNetwork();
        Assert.Null(NetworkEditor.AddRoad(net, Free(0, -250), Free(0, 250), out _, RoadType.TwoLane));
        Assert.Null(NetworkEditor.AddRoad(net, Free(-250, 0), Free(200, 0), out int tee, RoadType.TwoLane));
        Assert.Null(NetworkEditor.AddRoad(net, new RoadAnchor.AtNode(tee), Free(200, -200), out _));
        Assert.Null(NetworkEditor.AddRoad(net, new RoadAnchor.AtNode(tee), Free(200, 200), out _));
        foreach (Node node in net.Nodes.Values.ToList())
            if (node.End is not null)
                SetEnd(net, node.Id, 5, 20, node.Position.X == 0 ? 45 : 35);
            else
                Assert.Null(NetworkEditor.SetSignal(net, node.Id, true));
        Assert.Equal(2, net.Nodes.Values.Count(n => n.Signal is not null));
        var entries = new Entries();
        var overlaps = new HashSet<(int, int)>();
        var sim = Run(net, 900, s =>
        {
            entries.Watch(s);
            var inside = s.Cars.Where(c => c.Segment is Connector { Phase: not null }).ToList();
            foreach (Car a in inside)
                foreach (Car b in inside.Where(b => b.Id > a.Id && Overlap(a, b)))
                    overlaps.Add((a.Id, b.Id));
        });
        Assert.Empty(overlaps);
        Assert.All(entries.All.Where(e => e.Light == SignalLight.Red), e => Assert.True(e.RedAge <= e.Car.Params.RedRunSeconds + 0.5, $"entered {e.RedAge} s into the red"));
        int generated = net.Nodes.Keys.Sum(id => sim.StatsAt(id).Generated), absorbed = net.Nodes.Keys.Sum(id => sim.StatsAt(id).Absorbed);
        Assert.True(generated > 300 && absorbed > generated * 0.85, $"{absorbed} of {generated} got through");
    }

    /// <summary>Runs it with default drivers: no overlaps in lit Nodes, no old reds. Returns who entered.</summary>
    static (Simulation Sim, Entries Entries) RunSafely(RoadNetwork net, double seconds)
    {
        var entries = new Entries();
        var overlaps = new HashSet<(int, int)>();
        var sim = Run(net, seconds, s =>
        {
            entries.Watch(s);
            var inside = s.Cars.Where(c => c.Segment is Connector { Phase: not null }).ToList();
            foreach (Car a in inside)
                foreach (Car b in inside.Where(b => b.Id > a.Id && Overlap(a, b)))
                    overlaps.Add((a.Id, b.Id));
        });
        Assert.Empty(overlaps);
        Assert.All(entries.All.Where(e => e.Light == SignalLight.Red), e => Assert.True(e.RedAge <= e.Car.Params.RedRunSeconds + 0.5, $"entered {e.RedAge} s into the red"));
        return (sim, entries);
    }

    /// <summary>One-way roads (lanes, from x, y) into the origin and one out to the east, with a light there.</summary>
    static RoadNetwork LitMerge(int lanesOut, params (int Lanes, float X, float Y)[] roads)
    {
        var net = new RoadNetwork();
        Assert.Null(NetworkEditor.AddRoad(net, Free(0, 0), Free(200, 0), out _, RoadType.OneWay));
        int merge = NodeAt(net, 0, 0);
        foreach (var (_, x, y) in roads)
            Assert.Null(NetworkEditor.AddRoad(net, Free(x, y), new RoadAnchor.AtNode(merge), out _, RoadType.OneWay));
        int[] lanes = [lanesOut, .. roads.Select(r => r.Lanes)];
        foreach (int road in net.Roads.Keys.ToList())
            Assert.Null(NetworkEditor.SetLaneCount(net, road, lanes[road - 1]));
        Assert.Null(NetworkEditor.SetSignal(net, merge, true));
        SetEnd(net, NodeAt(net, 200, 0), 0, 60);
        foreach (var (_, x, y) in roads)
            SetEnd(net, NodeAt(net, x, y), 15, 0);
        return net;
    }

    [Fact]
    public void AtALitMergeASideRoadUsesEveryLaneOut()
    {
        var net = LitMerge(2, (2, -200, 0), (2, 0, 200));
        var graph = LaneGraph.Build(net);
        Assert.Equal([(2, 0, 0), (2, 1, 1), (3, 0, 0), (3, 1, 1)],
            graph.ConnectorsAt(NodeAt(net, 0, 0)).Select(c => (c.From.RoadId, c.From.Index, c.To.Index)).Order());
    }

    public static TheoryData<int, (int, float, float)[]> Merges => new()
    {
        { 2, [(2, -200, 0), (2, 0, 200)] },               // the roundabout entry: from the right
        { 2, [(2, -200, 0), (2, 0, -200)] },              // from the left
        { 1, [(2, -200, 0), (2, 0, 200)] },               // more lanes in than out
        { 1, [(1, 0, -200), (1, 0, 200)] },               // facing each other: still one at a time
        { 2, [(1, -200, 0), (1, 0, 200), (2, 0, -200)] }, // three in
        { 3, [(2, -200, 0), (1, -200, 200)] },             // a ramp with its own lane
    };

    [Theory]
    [MemberData(nameof(Merges))]
    public void RoadsTakeTurnsAtALitMerge(int lanesOut, (int, float, float)[] roads)
    {
        var net = LitMerge(lanesOut, roads);
        var (sim, entries) = RunSafely(net, 900);
        foreach (int road in net.Roads.Keys.Where(id => id > 1))
            Assert.True(entries.All.Count(e => e.Car.Origin == net.Roads[road].NodeA) > 60, $"road {road}: {entries.All.Count(e => e.Car.Origin == net.Roads[road].NodeA)} went");
    }

    [Theory]
    [InlineData(RoadType.TwoLane, 0)]
    [InlineData(RoadType.SingleLane, 150)] // a sharp bend
    [InlineData(RoadType.OneWay, 0)]
    public void ALitJointStopsEveryoneThenLetsEveryoneGo(RoadType type, float bend)
    {
        var net = new RoadNetwork();
        Assert.Null(NetworkEditor.AddRoad(net, Free(-200, 0), Free(0, 0), out int west, type));
        int joint = NodeAt(net, 0, 0);
        Assert.Null(NetworkEditor.AddRoad(net, new RoadAnchor.AtNode(joint), Free(200 - bend, bend), out _, type));
        SetEnd(net, NodeAt(net, -200, 0), 12, 60);
        SetEnd(net, NodeAt(net, 200 - bend, bend), 12, 60);
        Assert.Null(NetworkEditor.SetSignal(net, joint, true));
        var plan = LaneGraph.Build(net).Signals[joint];
        Assert.Equal(type == RoadType.OneWay ? 1 : 2, plan[0].Roads.Count);
        Assert.Empty(plan[1].Roads);
        var (_, entries) = RunSafely(net, 900);
        Assert.True(entries.All.Count > 120 * plan[0].Roads.Count, $"{entries.All.Count} went");
    }

    [Fact]
    public void SameSeedSameTraffic()
    {
        (int, Vector2)[] Positions() => [.. Run(Lit((10, 20), (10, 20), (10, 20), (10, 20)), 100).Cars.Select(c => (c.Id, c.Position))];
        Assert.Equal(Positions(), Positions());
    }
}
