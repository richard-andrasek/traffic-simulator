using System.Numerics;
using Traffic.Core;
using static Traffic.Core.Tests.TestMaps;

namespace Traffic.Core.Tests;

/// <summary>Milestone 4: runs the real Simulation on multi-lane roads, ramps and bends.</summary>
public class LaneScenarioTests
{
    static RoadAnchor At(int node) => new RoadAnchor.AtNode(node);

    static int Add(RoadNetwork net, RoadAnchor from, RoadAnchor to, RoadType type, int lanes = 2)
    {
        Assert.Null(NetworkEditor.AddRoad(net, from, to, out int end, type));
        if (type == RoadType.OneWay)
            Assert.Null(NetworkEditor.SetLaneCount(net, net.Roads.Keys.Max(), lanes));
        return end;
    }

    static void Ends(RoadNetwork net, params (Vector2 At, float Generator, float Sink, float LimitMph)[] ends)
    {
        foreach (int end in net.Nodes.Keys.Where(id => net.KindOf(id) == NodeKind.RoadEnd).ToList())
        {
            var (_, generator, sink, limit) = ends.FirstOrDefault(e => Vector2.Distance(e.At, net.Nodes[end].Position) < 0.5f);
            SetEnd(net, end, generator, sink, limit == 0 ? 35 : limit);
        }
    }

    /// <summary>Watches a run: no two cars on a lane overlap, and no car sits still for long.</summary>
    sealed class Watch
    {
        readonly Dictionary<int, double> stoppedSince = [];
        public float SmallestGap = float.MaxValue;
        public double LongestStop;
        public readonly HashSet<CarActivity> Seen = [];

        public void Tick(Simulation sim)
        {
            foreach (var lane in sim.Cars.Where(c => c.Segment is Lane).GroupBy(c => c.Segment))
            {
                var ordered = lane.OrderBy(c => c.Distance).ToList();
                for (int i = 1; i < ordered.Count; i++)
                    SmallestGap = MathF.Min(SmallestGap, ordered[i].Distance - ordered[i].Length - ordered[i - 1].Distance);
            }
            foreach (Car car in sim.Cars)
            {
                Seen.Add(car.Doing);
                if (car.Speed > 0.1f)
                    stoppedSince.Remove(car.Id);
                else if (!stoppedSince.TryAdd(car.Id, sim.SimTimeSeconds))
                    LongestStop = Math.Max(LongestStop, sim.SimTimeSeconds - stoppedSince[car.Id]);
            }
        }

        public void AssertHealthy(double maxStopSeconds = 60)
        {
            Assert.True(SmallestGap >= 0, $"cars overlapped by {-SmallestGap} m");
            Assert.True(LongestStop < maxStopSeconds, $"a car sat still for {LongestStop:0} s");
        }
    }

    [Fact]
    public void CarsMoveIntoTheLaneTheirTurnNeeds()
    {
        // A single lane road from the west widens to two lanes before a + of two lane roads. Cars turn left (north)
        // or right (south), so the ones going south must move over to the right lane.
        var net = new RoadNetwork();
        int joint = Add(net, Free(-500, 0), Free(-300, 0), RoadType.SingleLane);
        Add(net, At(joint), Free(200, 0), RoadType.TwoLane);
        Add(net, Free(0, -200), Free(0, 200), RoadType.TwoLane);
        Ends(net, (new(-500, 0), 15, 0, 35), (new(0, -200), 0, 20, 35), (new(0, 200), 0, 20, 35));
        var watch = new Watch();
        var sim = Run(net, 600, watch.Tick);
        watch.AssertHealthy();
        Assert.Contains(CarActivity.ChangingLane, watch.Seen);
        int north = sim.StatsAt(NodeAt(net, 0, -200)).Absorbed, south = sim.StatsAt(NodeAt(net, 0, 200)).Absorbed;
        Assert.True(north > 30 && south > 30, $"north {north}, south {south}");
        Assert.True(north + south + sim.Cars.Count >= sim.StatsAt(NodeAt(net, -500, 0)).Generated - 1, "cars went missing");
    }

    [Fact]
    public void ALaneDropZippers()
    {
        var net = LaneDrop(25);
        var watch = new Watch();
        var sim = new Simulation();
        sim.Reset(net);
        int last = 0;
        for (int minute = 1; minute <= 10; minute++)
        {
            for (int i = 0; i < 60 / SimulationClock.StepSeconds; i++)
            {
                sim.Step();
                watch.Tick(sim);
            }
            int absorbed = sim.StatsAt(NodeAt(net, 600, 0)).Absorbed;
            Assert.True(minute == 1 || absorbed > last + 10, $"only {absorbed - last} cars got through in minute {minute}");
            last = absorbed;
        }
        watch.AssertHealthy();
        Assert.Contains(CarActivity.ChangingLane, watch.Seen);
    }

    /// <summary>A two-lane road narrowing to one lane, with traffic both ways.</summary>
    static RoadNetwork LaneDrop(float generator)
    {
        var net = new RoadNetwork();
        int joint = Add(net, Free(0, 0), Free(300, 0), RoadType.TwoLane);
        Add(net, At(joint), Free(600, 0), RoadType.SingleLane);
        Ends(net, (new(0, 0), generator, 30, 35), (new(600, 0), 10, 30, 35));
        return net;
    }

    static RoadNetwork Highway(int lanesAfterMerge)
    {
        // A 2-lane one-way highway, a 1-lane on-ramp joining from the right, then (with 3 lanes) a drop back to 2.
        var net = new RoadNetwork();
        int merge = Add(net, Free(0, 0), Free(400, 0), RoadType.OneWay, 2);
        int next = Add(net, At(merge), Free(700, 0), RoadType.OneWay, lanesAfterMerge);
        Add(net, At(next), Free(1100, 0), RoadType.OneWay, 2);
        Add(net, Free(400 - 250 * MathF.Cos(0.4f), 250 * MathF.Sin(0.4f)), At(merge), RoadType.OneWay, 1);
        Ends(net, (new(0, 0), 25, 0, 65), (new(400 - 250 * MathF.Cos(0.4f), 250 * MathF.Sin(0.4f)), 10, 0, 45), (new(1100, 0), 0, 60, 65));
        return net;
    }

    [Theory]
    [InlineData(3)]
    [InlineData(2)]
    public void RampsMergeIntoAHighway(int lanesAfterMerge)
    {
        var net = Highway(lanesAfterMerge);
        var watch = new Watch();
        float fastest = 0;
        float overDesired = 0; // nobody drives faster than their own idea of the limit (with speed swings)
        var sim = Run(net, 600, s =>
        {
            watch.Tick(s);
            fastest = MathF.Max(fastest, s.Cars.Select(c => c.Speed).DefaultIfEmpty(0).Max());
            overDesired = MathF.Max(overDesired, s.Cars.Select(c => c.Speed - c.RememberedLimit * c.Params.SpeedFactor * (1 + c.Params.SpeedSwing)).DefaultIfEmpty(0).Max());
        });
        watch.AssertHealthy();
        int generated = net.Nodes.Keys.Sum(id => sim.StatsAt(id).Generated), absorbed = sim.StatsAt(NodeAt(net, 1100, 0)).Absorbed;
        Assert.True(absorbed + sim.Cars.Count >= generated - 1 && absorbed > 250, $"{generated} in, {absorbed} out");
        Assert.True(Units.MetersPerSecondToMph(fastest) > 60);
        Assert.True(overDesired < 0.2f, $"a car was {overDesired} m/s over its desired speed");
    }

    [Fact]
    public void OnlyCarsHeadingForTheExitTakeIt()
    {
        var net = new RoadNetwork();
        int d = Add(net, Free(0, 0), Free(400, 0), RoadType.OneWay, 3);
        Add(net, At(d), Free(800, 0), RoadType.OneWay, 2);
        Vector2 exit = new(400 + 250 * MathF.Cos(0.4f), 250 * MathF.Sin(0.4f));
        Add(net, At(d), new RoadAnchor.Free(exit), RoadType.OneWay, 1);
        Ends(net, (new(0, 0), 30, 0, 55), (new(800, 0), 0, 20, 55), (exit, 0, 10, 55));
        var watch = new Watch();
        var sim = Run(net, 600, watch.Tick);
        watch.AssertHealthy();
        int main = sim.StatsAt(NodeAt(net, 800, 0)).Absorbed, ramp = sim.StatsAt(NodeAt(net, exit.X, exit.Y)).Absorbed;
        Assert.InRange(ramp / (float)(main + ramp), 0.2f, 0.45f); // destinations are weighted 20 : 10
    }

    [Fact]
    public void CarsSlowForABend()
    {
        var net = Straight(400);
        int road = net.Roads.Keys.Single();
        Assert.Null(NetworkEditor.MoveCurvePoint(net, road, new(200, 150)));
        Ends(net, (new(0, 0), 6, 20, 55), (new(400, 0), 6, 20, 55));
        float worst = 0;
        bool slowed = false;
        Run(net, 300, sim =>
        {
            foreach (Car car in sim.Cars)
                if (car.Segment is Lane lane)
                {
                    slowed |= car.Doing == CarActivity.SlowingForCurve;
                    foreach (var (at, cap) in lane.CurveCaps.Where(c => MathF.Abs(c.Distance - car.Distance) < 2))
                        worst = MathF.Max(worst, car.Speed - cap * car.Params.CornerSpeed); // each driver's own cap (MILESTONE_6_B)
                }
        });
        Assert.True(slowed);
        Assert.True(worst < 0.5f, $"a car took a bend {worst} m/s too fast");
    }

    [Theory]
    [InlineData(10, 20)] // free flowing: every car starts at the limit
    [InlineData(30, 5)]  // a queue backs up to the generator: cars wait, then start slowly behind it
    public void NewCarsStartAtTheLimitUnlessTheRoadAheadIsSlow(float generator, float sink)
    {
        var net = new RoadNetwork();
        Add(net, Free(0, 0), Free(500, 0), RoadType.OneWay, 1);
        Ends(net, (new(0, 0), generator, 0, 70), (new(500, 0), 0, sink, 70));
        var seen = new HashSet<int>();
        var starts = new List<float>();
        var sim = Run(net, 900, s =>
        {
            foreach (Car car in s.Cars.Where(c => seen.Add(c.Id)))
                starts.Add(Units.MetersPerSecondToMph(car.Speed));
        });
        if (sink > generator)
        {
            Assert.InRange(starts[0], 69.9f, 70.1f);
            // A car that arrives close behind the last one waits for a safe gap; the one ahead may still be easing off.
            Assert.All(starts, mph => Assert.InRange(mph, 55, 70.1f));
        }
        else
        {
            Assert.True(starts.Min() < 5, $"slowest start {starts.Min()} mph, waiting {sim.StatsAt(NodeAt(net, 0, 0)).Waiting}, cars {sim.Cars.Count}, absorbed {sim.StatsAt(NodeAt(net, 500, 0)).Absorbed}");
            Assert.Equal(100, sim.StatsAt(NodeAt(net, 0, 0)).Waiting); // the generator's queue stops at 100
        }
    }

    [Fact]
    public void OneWayRoadEndsOnlyGenerateAtTheStart()
    {
        var net = new RoadNetwork();
        Add(net, Free(0, 0), Free(300, 0), RoadType.OneWay, 2);
        var sim = Run(net, 300);
        Assert.Equal(0, sim.StatsAt(NodeAt(net, 300, 0)).Generated);
        Assert.True(sim.StatsAt(NodeAt(net, 300, 0)).Absorbed > 30);
    }

    [Fact]
    public void TheSameHighwayReplaysTheSame()
    {
        var a = Run(Highway(3), 120);
        var b = Run(Highway(3), 120);
        Assert.Equal(a.Cars.Select(c => (c.Id, c.Position)), b.Cars.Select(c => (c.Id, c.Position)));
    }

    // Milestone 5: personalities.

    static TraitSettings Only(Trait trait, float weight) => TraitSettings.Off.With(trait, new(true, weight));

    static readonly TraitSettings AllWorst = new(Personality.All.Select(_ => new TraitSetting(true, 100)));

    public static TheoryData<string, bool> Maps => new() { { "cross", false }, { "cross", true }, { "highway", false }, { "highway", true }, { "drop", false }, { "drop", true } };

    [Theory]
    [MemberData(nameof(Maps))]
    public void NobodyOverlapsHoweverTheyDrive(string map, bool worst)
    {
        var net = map switch { "cross" => Cross(), "highway" => Highway(3), _ => LaneDrop(25) };
        var watch = new Watch();
        Run(net, 600, watch.Tick, worst ? AllWorst : TraitSettings.Default);
        Assert.True(watch.SmallestGap >= -1e-4f, $"cars overlapped by {-watch.SmallestGap} m");
    }

    /// <summary>Seconds between the car ahead moving off from a queue and this car moving off, averaged.</summary>
    static double StartDelay(TraitSettings drivers)
    {
        var net = new RoadNetwork();
        Add(net, Free(0, 0), Free(400, 0), RoadType.OneWay, 1);
        Ends(net, (new(0, 0), 20, 0, 35), (new(400, 0), 0, 4, 35));
        var started = new Dictionary<int, double>();
        var stopped = new HashSet<int>();
        var delays = new List<double>();
        Run(net, 900, sim =>
        {
            var queue = sim.Cars.Where(c => c.Segment is Lane).OrderByDescending(c => c.Distance).ToList();
            for (int i = 0; i < queue.Count; i++)
            {
                Car car = queue[i];
                if (car.Speed < 0.1f)
                    stopped.Add(car.Id);
                else if (car.Speed > 0.5f && stopped.Remove(car.Id))
                {
                    started[car.Id] = sim.SimTimeSeconds;
                    if (i > 0 && started.TryGetValue(queue[i - 1].Id, out double ahead) && sim.SimTimeSeconds - ahead < 10)
                        delays.Add(sim.SimTimeSeconds - ahead);
                }
            }
        }, drivers);
        Assert.True(delays.Count > 20, $"only {delays.Count} queue starts");
        return delays.Average();
    }

    [Fact]
    public void AQueueMovesOffOneCarAtATimeSlowDriversLater()
    {
        double quick = StartDelay(TraitSettings.Off), slow = StartDelay(Only(Trait.SlowReaction, 100));
        Assert.True(quick > 0.5, $"quick drivers start {quick:0.00} s after the car ahead");
        Assert.True(slow > quick + 0.8, $"slow {slow:0.00} s, quick {quick:0.00} s");
    }

    static int MissedSigns(TraitSettings drivers)
    {
        var net = new RoadNetwork();
        Add(net, Free(0, 0), Free(600, 0), RoadType.OneWay, 1);
        Ends(net, (new(0, 0), 10, 0, 45), (new(600, 0), 0, 30, 45));
        int road = net.Roads.Keys.Single();
        Assert.Null(NetworkEditor.AddSign(net, road, 0.4f, true, Units.MphToMetersPerSecond(25), out _));
        var missed = new HashSet<int>();
        Run(net, 600, sim => missed.UnionWith(sim.Cars.Where(c => c.RememberedLimit != c.ActualLimit).Select(c => c.Id)), drivers);
        return missed.Count;
    }

    [Fact]
    public void DistractedDriversMissSigns()
    {
        Assert.True(MissedSigns(Only(Trait.Distraction, 100)) > 5);
        Assert.Equal(0, MissedSigns(Only(Trait.Distraction, 0)));
    }

    [Fact]
    public void AggressiveDriversGetMoreThroughALaneDropThanNovices()
    {
        int Through(TraitSettings drivers) => Run(LaneDrop(40), 600, drivers: drivers).StatsAt(NodeAt(LaneDrop(40), 600, 0)).Absorbed;
        int aggressive = Through(Only(Trait.Aggression, 100)), novices = Through(Only(Trait.Inexperience, 100));
        Assert.True(aggressive > novices, $"aggressive {aggressive}, novices {novices}");
    }

    [Fact]
    public void UnfamiliarDriversSometimesTakeTheWrongTurnAndStillArrive()
    {
        (int Changed, int Absorbed) Trips(TraitSettings drivers)
        {
            var net = Cross();
            var planned = new Dictionary<int, int>();
            int changed = 0;
            var sim = Run(net, 3600, s =>
            {
                foreach (Car car in s.Cars)
                    if (!planned.TryAdd(car.Id, car.Destination) && planned[car.Id] != car.Destination)
                    {
                        planned[car.Id] = car.Destination;
                        changed++;
                    }
            }, drivers);
            return (changed, net.Nodes.Keys.Sum(id => sim.StatsAt(id).Absorbed));
        }
        var (lost, arrived) = Trips(Only(Trait.Unfamiliarity, 100));
        Assert.True(lost > 0 && arrived > 700, $"{lost} wrong turns, {arrived} arrived");
        Assert.Equal(0, Trips(TraitSettings.Off).Changed);
    }

    [Fact]
    public void SameSeedSameCarsAndDrivers()
    {
        static Simulation Go() => Run(Highway(3), 100); // 2,000 ticks
        Simulation a = Go(), b = Go();
        Assert.NotEmpty(a.Cars);
        Assert.Equal(a.Cars.Select(c => (c.Id, c.Position, c.Specs)), b.Cars.Select(c => (c.Id, c.Position, c.Specs)));
        Assert.Equal(a.Cars.SelectMany(c => Personality.All.Select(t => c.Traits[t])), b.Cars.SelectMany(c => Personality.All.Select(t => c.Traits[t])));
    }

    [Fact]
    public void DriverSettingsDoNotChangeWhenCarsArrive()
    {
        List<int> Arrivals(TraitSettings drivers)
        {
            var net = new RoadNetwork();
            Add(net, Free(0, 0), Free(400, 0), RoadType.TwoLane);
            Ends(net, (new(0, 0), 5, 20, 35), (new(400, 0), 5, 20, 35));
            var arrivals = new List<int>();
            Run(net, 600, sim => arrivals.Add(net.Nodes.Keys.Sum(id => sim.StatsAt(id).Generated + sim.StatsAt(id).Waiting)), drivers);
            return arrivals;
        }
        Assert.Equal(Arrivals(TraitSettings.Default), Arrivals(Only(Trait.Aggression, 100)));
    }

    [Fact]
    public void StoppedCarsNeitherSwerveNorChangeLanesForNothing()
    {
        int swerving = 0, slowChanges = 0;
        var lanes = new Dictionary<int, Segment>();
        Run(LaneDrop(40), 600, sim =>
        {
            foreach (Car car in sim.Cars)
            {
                if (car.Speed == 0 && car.Wander != 0)
                    swerving++;
                // Lane to lane without a connector is a lane change; only a car whose lane ends (the drop) may do it slowly.
                if (lanes.TryGetValue(car.Id, out Segment? before) && before is Lane a && car.Segment is Lane b && a != b
                    && car.Speed < 1 && sim.Lanes.From(a.Id).Count > 0)
                    slowChanges++;
                lanes[car.Id] = car.Segment;
            }
        }, AllWorst);
        Assert.Equal(0, swerving);
        Assert.Equal(0, slowChanges);
    }
}
