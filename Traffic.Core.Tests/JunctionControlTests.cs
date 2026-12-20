using System.Numerics;
using Traffic.Core;
using static Traffic.Core.Tests.TestMaps;

namespace Traffic.Core.Tests;

/// <summary>Stop and yield signs, gap acceptance and left turns (MILESTONE_6). All traits off unless said.</summary>
public class JunctionControlTests
{
    static TraitSettings Only(Trait trait, float weight) => TraitSettings.Off.With(trait, new(true, weight));

    static int RoadFrom(RoadNetwork net, int node, float x, float y) =>
        net.RoadsAt(node).Single(id => Vector2.Distance(net.Nodes[net.Roads[id].OtherEnd(node)].Position, new(x, y)) < 0.01f);

    /// <summary>Cross() with rates per end (west, east, north, south) as (generator, sink) and a sign on each approach.</summary>
    static RoadNetwork Junction((float, float) west, (float, float) east, (float, float) north, (float, float) south,
        JunctionSign westSign = JunctionSign.None, JunctionSign eastSign = JunctionSign.None,
        JunctionSign northSign = JunctionSign.None, JunctionSign southSign = JunctionSign.None)
    {
        var net = Cross();
        int center = NodeAt(net, 0, 0);
        foreach (var (x, y, (gen, sink), sign) in new[] { (-200f, 0f, west, westSign), (200, 0, east, eastSign), (0, -200, north, northSign), (0, 200, south, southSign) })
        {
            SetEnd(net, NodeAt(net, x, y), gen, sink);
            Assert.Null(NetworkEditor.SetJunctionSign(net, RoadFrom(net, center, x, y), center, sign));
        }
        return net;
    }

    /// <summary>The connector at the center a car is on or about to take, if any.</summary>
    static Connector? NextConnector(Car car) =>
        car.Segment as Connector ?? (car.RouteIndex + 1 < car.Route.Count ? car.Route[car.RouteIndex + 1] as Connector : null);

    static float ToLine(Car car) => car.Segment is Lane lane ? lane.Length - car.Distance : 0;

    /// <summary>Lowest speed each car had within `near` meters of the line on its way to the center; once it drives
    /// into the junction it moves to `went`.</summary>
    static void LowestSpeedNearLine(Simulation sim, Dictionary<int, float> lowest, Dictionary<int, float> went, Func<Car, bool> which, float near = 10)
    {
        foreach (Car car in sim.Cars.Where(c => which(c) && NextConnector(c) is { AtIntersection: true }))
            if (car.Segment is Connector && lowest.Remove(car.Id, out float v))
                went[car.Id] = v;
            else if (car.Segment is Lane && ToLine(car) < near)
                lowest[car.Id] = MathF.Min(lowest.GetValueOrDefault(car.Id, float.MaxValue), car.Speed);
    }

    [Fact]
    public void ALoneCarComesToAFullStopAtAStopSign()
    {
        var net = Junction((0, 60), (0, 60), (2, 0), (0, 60), northSign: JunctionSign.Stop);
        int north = NodeAt(net, 0, -200);
        var (approaching, lowest) = (new Dictionary<int, float>(), new Dictionary<int, float>());
        bool sawStopping = false;
        var sim = Run(net, 300, s =>
        {
            LowestSpeedNearLine(s, approaching, lowest, c => c.Origin == north);
            sawStopping |= s.Cars.Any(c => c.Doing == CarActivity.StoppingAtSign);
        }, TraitSettings.Off);
        Assert.True(lowest.Count >= 4);
        Assert.All(lowest.Values, v => Assert.True(v <= Units.MphToMetersPerSecond(0.5f), $"lowest {v} m/s"));
        Assert.True(sawStopping);
    }

    [Fact]
    public void AStrongRuleBreakerRollsTheStop()
    {
        var net = Junction((0, 60), (0, 60), (2, 0), (0, 60), northSign: JunctionSign.Stop);
        int north = NodeAt(net, 0, -200);
        var (approaching, lowest) = (new Dictionary<int, float>(), new Dictionary<int, float>());
        Run(net, 300, s => LowestSpeedNearLine(s, approaching, lowest, c => c.Origin == north), Only(Trait.RuleBreaking, 100));
        Assert.True(lowest.Count >= 4);
        Assert.All(lowest.Values, v => Assert.True(v > Units.MphToMetersPerSecond(3), $"lowest {v} m/s"));
    }

    /// <summary>True if a car is on a connector conflicting with another car's connector (a left turner waiting in the
    /// box and the oncoming traffic it waits for excepted).</summary>
    static bool Clash(Simulation sim, Func<Car, bool>? which = null) => sim.Cars.Where(c => c.Segment is Connector && (which?.Invoke(c) ?? true)).Any(a =>
        sim.Cars.Any(b => b != a && b.Segment is Connector bc && sim.Lanes.ConflictsOf((Connector)a.Segment).Contains(bc)
            && !(a.WaitInBoxAt is not null && sim.Lanes.OppositeLeft((Connector)a.Segment, bc))
            && !(b.WaitInBoxAt is not null && sim.Lanes.OppositeLeft(bc, (Connector)a.Segment))));

    /// <summary>A busy main road east–west, side roads with stop signs; main cars only go straight on.</summary>
    static RoadNetwork TwoWayStop(float main = 8, float side = 3) =>
        Junction((main, 60), (main, 60), (side, 0), (side, 0), northSign: JunctionSign.Stop, southSign: JunctionSign.Stop);

    [Fact]
    public void AtATwoWayStopTheMainRoadDrivesThroughAndSideCarsWaitForAGap()
    {
        var net = TwoWayStop();
        int west = NodeAt(net, -200, 0), east = NodeAt(net, 200, 0);
        bool Main(Car c) => c.Origin == west || c.Origin == east;
        var (approaching, lowestMain) = (new Dictionary<int, float>(), new Dictionary<int, float>());
        bool clash = false, waited = false;
        var mainWaited = new HashSet<int>();
        var sim = Run(net, 600, s =>
        {
            LowestSpeedNearLine(s, approaching, lowestMain, Main, near: 60);
            mainWaited.UnionWith(s.Cars.Where(c => Main(c) && c.WaitingSince is not null).Select(c => c.Id));
            clash |= Clash(s, c => !Main(c));
            waited |= s.Cars.Any(c => c.Doing == CarActivity.WaitingForGap);
        }, TraitSettings.Off);
        Assert.False(clash);
        Assert.True(waited);
        // A side driver who turns slowly (corner speed, MILESTONE_6_B) now and then makes a main-road car wait for it.
        Assert.True(mainWaited.Count <= 2, $"{mainWaited.Count} main-road cars waited");
        Assert.True(lowestMain.Count > 120);
        Assert.All(lowestMain.Values, v => Assert.True(v > Units.MphToMetersPerSecond(15), $"a main-road car slowed to {Units.MetersPerSecondToMph(v)} mph"));
        Assert.True(sim.StatsAt(west).Absorbed + sim.StatsAt(east).Absorbed > lowestMain.Count + 12, $"{sim.StatsAt(west).Absorbed + sim.StatsAt(east).Absorbed - lowestMain.Count} side-road cars got through");
    }

    [Fact]
    public void AQueuedMainRoadCarWavesAWaitingSideCarOut()
    {
        // The main road backs up through the junction (its exit takes 5 cars/min); side cars wait at a stop sign.
        var net = Junction((12, 0), (0, 5), (4, 0), (0, 60), northSign: JunctionSign.Stop);
        int Waves(TraitSettings drivers)
        {
            var waved = new HashSet<int>();
            bool clash = false;
            Run(net, 400, s =>
            {
                waved.UnionWith(s.Cars.Where(c => c.Doing == CarActivity.WavingOut).Select(c => c.Id));
                clash |= Clash(s);
            }, drivers);
            Assert.False(clash);
            return waved.Count;
        }
        Assert.True(Waves(TraitSettings.Off) > 0);                       // considerate drivers wave
        Assert.Equal(0, Waves(Only(Trait.Inconsideration, 100)));          // inconsiderate ones never do
    }

    [Fact]
    public void AShortSideApproachStillSeesFastCarsBeyondAJoint()
    {
        // The main road has a joint 30 m before the junction: a waiting side car must look back past it.
        var net = TwoWayStop();
        int center = NodeAt(net, 0, 0);
        Assert.Null(NetworkEditor.SplitRoad(net, RoadFrom(net, center, -200, 0), 0.85f, out _));
        Assert.Null(NetworkEditor.SplitRoad(net, RoadFrom(net, center, 200, 0), 0.15f, out _));
        int west = NodeAt(net, -200, 0), east = NodeAt(net, 200, 0);
        bool Main(Car c) => c.Origin == west || c.Origin == east;
        var (approaching, lowestMain) = (new Dictionary<int, float>(), new Dictionary<int, float>());
        bool mainWaited = false;
        Run(net, 600, s =>
        {
            LowestSpeedNearLine(s, approaching, lowestMain, Main, near: 25);
            mainWaited |= s.Cars.Any(c => Main(c) && c.WaitingSince is not null);
        }, TraitSettings.Off);
        Assert.False(mainWaited);
        Assert.All(lowestMain.Values, v => Assert.True(v > Units.MphToMetersPerSecond(15), $"a main-road car slowed to {Units.MetersPerSecondToMph(v)} mph"));
    }

    [Fact]
    public void AtAnAllWayStopCarsMostlyGoInTheOrderTheyStopped()
    {
        var net = Junction((4, 60), (4, 60), (4, 60), (4, 60), JunctionSign.Stop, JunctionSign.Stop, JunctionSign.Stop, JunctionSign.Stop);
        var stoppedAt = new Dictionary<int, double>();
        int outOfOrder = 0, commits = 0;
        Run(net, 900, s =>
        {
            foreach (Car c in s.Cars.Where(c => c.StopDone))
                stoppedAt.TryAdd(c.Id, s.SimTimeSeconds);
            foreach (Car c in s.Cars.Where(c => c.Reserved is { AtIntersection: true } && stoppedAt.ContainsKey(c.Id) && !c.StopDone))
            {
                double mine = stoppedAt[c.Id];
                stoppedAt.Remove(c.Id);
                commits++;
                // Anyone still waiting that stopped well before this car, at a conflicting connector, was passed over.
                outOfOrder += s.Cars.Count(o => o.StopDone && o.Doing != CarActivity.WaitingForRoom && stoppedAt.TryGetValue(o.Id, out double theirs) && theirs < mine - 2.01
                    && NextConnector(o) is Connector oc && s.Lanes.ConflictsOf(c.Reserved!).Contains(oc) && s.SimTimeSeconds - mine < 5);
            }
        }, TraitSettings.Off);
        // shortcut: a car waiting behind a chain (it yields to a third car) can still be passed over now and then.
        Assert.True(commits > 150, $"{commits} cars went");
        Assert.True(outOfOrder <= commits / 25, $"{outOfOrder} of {commits} out of order");
    }

    [Fact]
    public void ABusyAllWayStopKeepsMoving()
    {
        var net = Junction((20, 60), (20, 60), (20, 60), (20, 60), JunctionSign.Stop, JunctionSign.Stop, JunctionSign.Stop, JunctionSign.Stop);
        var sim = new Simulation();
        sim.Reset(net);
        int last = 0;
        for (int minute = 1; minute <= 10; minute++)
        {
            for (int i = 0; i < 60 / SimulationClock.StepSeconds; i++)
            {
                sim.Step();
                Assert.False(Clash(sim));
            }
            int absorbed = net.Nodes.Keys.Sum(id => sim.StatsAt(id).Absorbed);
            Assert.True(absorbed > last + 5, $"only {absorbed - last} cars got through in minute {minute}");
            last = absorbed;
        }
    }

    [Fact]
    public void AtAYieldCarsGoWithoutStoppingUnlessTrafficIsComing()
    {
        int north = 0;
        float LowestYieldSpeed(float mainRate, out bool waited)
        {
            var net = Junction((mainRate, 60), (mainRate, 60), (3, 0), (0, 0), northSign: JunctionSign.Yield);
            north = NodeAt(net, 0, -200);
            var (approaching, lowest) = (new Dictionary<int, float>(), new Dictionary<int, float>());
            bool w = false;
            Run(net, 600, s =>
            {
                LowestSpeedNearLine(s, approaching, lowest, c => c.Origin == north);
                w |= s.Cars.Any(c => c.Origin == north && c.Doing == CarActivity.WaitingForGap);
            }, TraitSettings.Off);
            waited = w;
            return lowest.Values.Min();
        }
        float alone = LowestYieldSpeed(0, out bool waitedAlone);
        Assert.True(alone > Units.MphToMetersPerSecond(3), $"lowest {Units.MetersPerSecondToMph(alone)} mph");
        Assert.False(waitedAlone);
        Assert.True(LowestYieldSpeed(10, out bool waitedBusy) < 0.5f);
        Assert.True(waitedBusy);
    }

    /// <summary>West cars all turn left (to the north end); east cars come the other way.</summary>
    static RoadNetwork LeftTurns(float crossTraffic = 0) => Junction((4, 0), (15, 0), (crossTraffic, 60), (crossTraffic, 0)) is var net
        && NetworkEditor.SetRoadEnd(net, NodeAt(net, -200, 0), new RoadEnd(4, 60, Units.MphToMetersPerSecond(35))) is null ? net : throw new InvalidOperationException();

    [Fact]
    public void LeftTurnsWaitAtTheLineForAnOncomingGap()
    {
        var net = LeftTurns();
        int west = NodeAt(net, -200, 0), north = NodeAt(net, 0, -200);
        bool clash = false, waited = false;
        var sim = Run(net, 600, s =>
        {
            clash |= Clash(s);
            waited |= s.Cars.Any(c => c.Origin == west && c.Doing == CarActivity.WaitingForGap);
            Assert.DoesNotContain(s.Cars, c => c.WaitInBoxAt is not null);
        }, TraitSettings.Off);
        Assert.False(clash);
        Assert.True(waited);
        Assert.True(sim.StatsAt(north).Absorbed > 20);
    }

    [Fact]
    public void InconsiderateLeftTurnersWaitInTheBox()
    {
        var net = LeftTurns(crossTraffic: 3);
        int west = NodeAt(net, -200, 0), north = NodeAt(net, 0, -200), south = NodeAt(net, 0, 200);
        bool inBox = false, oncomingPassed = false, crossBlocked = false;
        Run(net, 900, s =>
        {
            foreach (Car box in s.Cars.Where(c => c.WaitInBoxAt is not null && c.Segment is Connector))
            {
                inBox = true;
                var conflicts = s.Lanes.ConflictsOf((Connector)box.Segment);
                oncomingPassed |= s.Cars.Any(o => o.Segment is Connector oc && conflicts.Contains(oc) && s.Lanes.OppositeLeft((Connector)box.Segment, oc));
                crossBlocked |= s.Cars.Any(o => (o.Origin == north || o.Origin == south) && o.Segment is Connector oc && conflicts.Contains(oc));
            }
        }, Only(Trait.Inconsideration, 100));
        Assert.True(inBox);
        Assert.True(oncomingPassed);
        Assert.False(crossBlocked);
    }

    [Fact]
    public void DefaultDriversNeverOverlapAndKeepMoving()
    {
        var maps = new[]
        {
            TwoWayStop(),
            Junction((8, 20), (8, 20), (8, 20), (8, 20), JunctionSign.Stop, JunctionSign.Stop, JunctionSign.Stop, JunctionSign.Stop),
            LeftTurns(crossTraffic: 4),
        };
        foreach (var net in maps)
        {
            float smallest = float.MaxValue;
            var sim = Run(net, 250, s => smallest = MathF.Min(smallest, SmallestGap(s)));
            Assert.True(smallest >= 0, $"cars overlapped by {-smallest} m");
            Assert.True(net.Nodes.Keys.Sum(id => sim.StatsAt(id).Absorbed) > 40);
        }
    }

    [Fact]
    public void AggressiveDriversWaitLessAtAStopThanNovices()
    {
        double AverageWait(TraitSettings drivers)
        {
            var net = TwoWayStop(main: 8, side: 4);
            int north = NodeAt(net, 0, -200), south = NodeAt(net, 0, 200);
            var since = new Dictionary<int, double>();
            var waits = new List<double>();
            Run(net, 900, s =>
            {
                foreach (Car c in s.Cars.Where(c => c.Origin == north || c.Origin == south))
                    if (c.StopDone)
                        since.TryAdd(c.Id, s.SimTimeSeconds);
                    else if (c.Reserved is { AtIntersection: true } && since.Remove(c.Id, out double stopped))
                        waits.Add(s.SimTimeSeconds - stopped);
            }, drivers);
            return waits.Average();
        }
        double aggressive = AverageWait(Only(Trait.Aggression, 90)), novice = AverageWait(Only(Trait.Inexperience, 90));
        Assert.True(aggressive < novice, $"aggressive {aggressive:F1} s, novices {novice:F1} s");
    }

    [Fact]
    public void SameSeedSameTraffic()
    {
        (int, Vector2)[] Positions() => [.. Run(TwoWayStop(), 100).Cars.Select(c => (c.Id, c.Position))];
        Assert.Equal(Positions(), Positions());
    }

    static float SmallestGap(Simulation sim) =>
        sim.Cars.Where(c => c.Segment is Lane).GroupBy(c => c.Segment)
            .SelectMany(g => g.OrderBy(c => c.Distance).Zip(g.OrderBy(c => c.Distance).Skip(1), (back, front) => front.Distance - front.Length - back.Distance))
            .DefaultIfEmpty(float.MaxValue).Min();

    [Fact]
    public void TrafficCrossesADividedRoadWithStopSigns()
    {
        // Out of the box: a two-lane road across a divided road. The link between the halves is too short to hold a
        // car, so crossing both halves is one move; it used to be refused forever ("no room") and jam the two-lane road.
        var net = new RoadNetwork();
        Assert.Null(NetworkEditor.AddRoad(net, Free(-200, 0), Free(200, 0), out _, RoadType.TwoLane));
        var (rf, rt, lf, lt) = DividedRoad.Offsets(new(0, -200), new(0, 200));
        Assert.Null(NetworkEditor.AddDividedRoad(net, Free(rf.X, rf.Y), Free(rt.X, rt.Y), Free(lf.X, lf.Y), Free(lt.X, lt.Y), out _, out _));
        foreach (Node node in net.Nodes.Values.ToList())
            if (net.RoadsAt(node.Id).Count == 1)
                SetEnd(net, node.Id, 10, 20);
            else
                foreach (int road in net.RoadsAt(node.Id).Where(r => net.Roads[r].Type == RoadType.OneWay && net.Roads[r].NodeB == node.Id))
                    Assert.Null(NetworkEditor.SetJunctionSign(net, road, node.Id, JunctionSign.Stop));
        int west = NodeAt(net, -200, 0), east = NodeAt(net, 200, 0);
        var (stoppedSince, crossed) = (new Dictionary<int, double>(), new HashSet<int>());
        double longestStop = 0;
        Run(net, 600, s =>
        {
            foreach (Car car in s.Cars.Where(c => c.Origin == west || c.Origin == east)) // the stop-sign side may wait long for gaps
            {
                if (car.Speed > 0.1f)
                    stoppedSince.Remove(car.Id);
                else
                    longestStop = Math.Max(longestStop, s.SimTimeSeconds - (stoppedSince.TryAdd(car.Id, s.SimTimeSeconds) ? s.SimTimeSeconds : stoppedSince[car.Id]));
                if (car.Origin == west && car.Position.X > 20 || car.Origin == east && car.Position.X < -20)
                    crossed.Add(car.Id);
            }
        });
        Assert.True(crossed.Count >= 50, $"{crossed.Count} crossed");
        Assert.True(longestStop < 60, $"a car on the two-lane road stood still for {longestStop:0} s");
    }
    [Fact]
    public void RoundaboutQueuesAtYieldSignsDoNotLockTheRing()
    {
        // Like Richard's manual roundabout: a ring of four 2-lane one-way roads, a yield sign on each arm. A rude car
        // forcing its way in made the ring car stop; the whole yield queue then poured in behind it and locked the ring.
        var net = new RoadNetwork();
        Vector2[] ring = [new(0, -30), new(-30, 0), new(0, 30), new(30, 0)]; // counterclockwise on screen (y down)
        int[] at = new int[4];
        for (int i = 0; i < 4; i++)
        {
            Assert.Null(NetworkEditor.AddRoad(net, i == 0 ? Free(ring[0].X, ring[0].Y) : new RoadAnchor.AtNode(at[i]),
                i == 3 ? new RoadAnchor.AtNode(at[0]) : Free(ring[i + 1].X, ring[i + 1].Y), out int end, RoadType.OneWay));
            if (i == 0)
                at[0] = NodeAt(net, ring[0].X, ring[0].Y);
            if (i < 3)
                at[i + 1] = end;
            Assert.Null(NetworkEditor.MoveCurvePoint(net, net.Roads.Keys.Max(), (ring[i] + ring[(i + 1) % 4]) * 0.7f));
        }
        for (int i = 0; i < 4; i++)
        {
            Assert.Null(NetworkEditor.AddRoad(net, Free(ring[i].X * 5, ring[i].Y * 5), new RoadAnchor.AtNode(at[i]), out _, RoadType.TwoLane));
            Assert.Null(NetworkEditor.SetJunctionSign(net, net.Roads.Keys.Max(), at[i], JunctionSign.Yield));
            SetEnd(net, NodeAt(net, ring[i].X * 5, ring[i].Y * 5), 15, 20);
        }
        var (stoppedSince, ringIds) = (new Dictionary<int, double>(), net.Roads.Values.Where(r => r.Type == RoadType.OneWay).Select(r => r.Id).ToHashSet());
        double longestStop = 0;
        Run(net, 600, s =>
        {
            foreach (Car car in s.Cars.Where(c => c.Segment is Lane l && ringIds.Contains(l.Link.RoadId)))
                if (car.Speed > 0.1f)
                    stoppedSince.Remove(car.Id);
                else
                    longestStop = Math.Max(longestStop, s.SimTimeSeconds - (stoppedSince.TryAdd(car.Id, s.SimTimeSeconds) ? s.SimTimeSeconds : stoppedSince[car.Id]));
        });
        Assert.True(longestStop < 60, $"a car in the ring stood still for {longestStop:0} s");
    }
}
