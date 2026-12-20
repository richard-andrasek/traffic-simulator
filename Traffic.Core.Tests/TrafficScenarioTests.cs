using Traffic.Core;
using static Traffic.Core.Tests.TestMaps;

namespace Traffic.Core.Tests;

public class TrafficScenarioTests
{
    /// <summary>Bumper-to-bumper gaps between consecutive cars on each lane, as a check that nobody overlaps.</summary>
    static float SmallestGap(Simulation sim) =>
        sim.Cars.Where(c => c.Segment is Lane).GroupBy(c => c.Segment)
            .SelectMany(g => g.OrderBy(c => c.Distance).Zip(g.OrderBy(c => c.Distance).Skip(1), (back, front) => front.Distance - front.Length - back.Distance))
            .DefaultIfEmpty(float.MaxValue).Min();

    [Fact]
    public void CarsDriveTheLengthOfARoadWithoutOverlapping()
    {
        var net = Straight(300);
        float smallest = float.MaxValue;
        var sim = Run(net, 600, s => smallest = MathF.Min(smallest, SmallestGap(s)));
        foreach (int end in net.Nodes.Keys)
        {
            var stats = sim.StatsAt(end);
            Assert.InRange(stats.Generated, 70, 130); // 10 a minute for 10 minutes, random arrivals
            Assert.InRange(stats.Absorbed, 60, 130);
        }
        Assert.True(smallest >= 0, $"cars overlapped by {-smallest} m");
    }

    [Fact]
    public void ASlowSinkMakesAQueue()
    {
        var net = Straight(300);
        SetEnd(net, NodeAt(net, 0, 0), 10, 20);
        SetEnd(net, NodeAt(net, 300, 0), 0, 2);
        float smallest = float.MaxValue;
        var sim = Run(net, 600, s => smallest = MathF.Min(smallest, SmallestGap(s)));
        Assert.InRange(sim.StatsAt(NodeAt(net, 300, 0)).Absorbed, 18, 21);
        Assert.Contains(sim.Cars, c => c.Doing == CarActivity.WaitingToExit);
        Assert.True(sim.Cars.Count(c => c.Speed < 0.1f) > 5);
        Assert.True(smallest >= 0, $"cars overlapped by {-smallest} m");
    }

    [Fact]
    public void BusyFourWayNeverLocksUpOrOverlapsConnectors()
    {
        var net = Cross();
        foreach (int end in net.Nodes.Keys.Where(id => net.KindOf(id) == NodeKind.RoadEnd).ToList())
            SetEnd(net, end, 20, 20);
        var sim = new Simulation();
        sim.Reset(net);
        int lastAbsorbed = 0;
        for (int minute = 1; minute <= 30; minute++)
        {
            for (int i = 0; i < 60 / SimulationClock.StepSeconds; i++)
            {
                sim.Step();
                var inside = sim.Cars.Where(c => c.Segment is Connector).Select(c => (Connector)c.Segment).ToList();
                // A left turner waiting in the box shares the junction with the oncoming traffic it waits for.
                foreach (Car a in sim.Cars.Where(c => c.Segment is Connector))
                    Assert.DoesNotContain(inside, b => sim.Lanes.ConflictsOf((Connector)a.Segment).Contains(b)
                        && !(a.WaitInBoxAt is not null && sim.Lanes.OppositeLeft((Connector)a.Segment, b))
                        && !sim.Cars.Any(w => w.Segment == b && w.WaitInBoxAt is not null && sim.Lanes.OppositeLeft(b, (Connector)a.Segment)));
            }
            int absorbed = net.Nodes.Keys.Sum(id => sim.StatsAt(id).Absorbed);
            Assert.True(absorbed > lastAbsorbed + 5, $"only {absorbed - lastAbsorbed} cars got through in minute {minute}");
            lastAbsorbed = absorbed;
        }
    }

    [Fact]
    public void TJunctionKeepsMovingWhileTheMapIsEdited()
    {
        // Richard's gridlock: a T with a bend, edited while cars wait. Every edit used to reset everyone's waiting
        // time at once, so three cars each yielding to the next tied for "longest waiter" and nobody went.
        var net = new RoadNetwork();
        Assert.Null(NetworkEditor.AddRoad(net, Free(0, 0), Free(160, 160), out int bend));
        Assert.Null(NetworkEditor.AddRoad(net, new RoadAnchor.AtNode(bend), Free(400, -60), out _));
        Assert.Null(NetworkEditor.SplitRoad(net, net.Roads.Keys.First(), 0.55f, out int t));
        Assert.Null(NetworkEditor.AddRoad(net, new RoadAnchor.AtNode(t), Free(148, 38), out _));
        foreach (int end in net.Nodes.Keys.Where(id => net.KindOf(id) == NodeKind.RoadEnd).ToList())
            SetEnd(net, end, 20, 20);
        var sim = new Simulation();
        sim.Reset(net);
        int lastAbsorbed = 0;
        for (int minute = 1; minute <= 15; minute++)
        {
            for (int i = 0; i < 60 / SimulationClock.StepSeconds; i++)
            {
                sim.Step();
                if (i % 100 == 0)
                    Assert.Null(NetworkEditor.AddSign(net, net.Roads.Keys.First(), 0.01f, true, Units.MphToMetersPerSecond(35), out _));
            }
            int absorbed = net.Nodes.Keys.Sum(id => sim.StatsAt(id).Absorbed);
            Assert.True(absorbed > lastAbsorbed + 5, $"only {absorbed - lastAbsorbed} cars got through in minute {minute}");
            lastAbsorbed = absorbed;
        }
    }

    [Fact]
    public void BothBumpersStayOnTheLaneThroughATurn()
    {
        static float ToPolyline(System.Numerics.Vector2 p, System.Numerics.Vector2[] line) =>
            line.Zip(line.Skip(1), (a, b) =>
            {
                var ab = b - a;
                float t = Math.Clamp(System.Numerics.Vector2.Dot(p - a, ab) / ab.LengthSquared(), 0, 1);
                return System.Numerics.Vector2.Distance(p, a + ab * t);
            }).Min();

        float worst = 0;
        int turning = 0;
        Run(Cross(), 300, drivers: TraitSettings.Off, eachTick: sim =>
        {
            foreach (Car car in sim.Cars.Where(c => c.Segment is Connector { Turn: not Turn.Straight }))
            {
                var rear = car.Position - car.Length * new System.Numerics.Vector2(MathF.Cos(car.Heading), MathF.Sin(car.Heading));
                worst = MathF.Max(worst, car.Route.Take(car.RouteIndex + 1).TakeLast(2).Min(seg => ToPolyline(rear, seg.Points)));
                turning++;
            }
        });
        Assert.True(turning > 100);
        Assert.True(worst < 0.5f, $"a rear bumper was {worst} m off the lane");
    }

    [Fact]
    public void ACarStuckForRoomDoesNotHoldUpOthers()
    {
        // West cars all turn left to north, whose sink is so slow the lane fills and they stop for room. Oncoming
        // east cars going straight used to wait for that stuck left-turner forever because it got there first.
        var net = Cross();
        int north = NodeAt(net, 0, -200), south = NodeAt(net, 0, 200), west = NodeAt(net, -200, 0), east = NodeAt(net, 200, 0);
        SetEnd(net, north, 0, 0.1f);
        SetEnd(net, south, 0, 0);
        SetEnd(net, west, 10, 60);
        SetEnd(net, east, 6, 0);
        bool stuckForRoom = false;
        var sim = Run(net, 900, s => stuckForRoom |= s.Cars.Any(c => c.Doing == CarActivity.WaitingForRoom));
        Assert.True(stuckForRoom, "the scenario should make a left-turner wait for room");
        Assert.True(sim.StatsAt(west).Absorbed > 50, $"only {sim.StatsAt(west).Absorbed} east cars got through");
    }

    [Fact]
    public void FirstComeFirstServedBeatsYieldToTheRight()
    {
        // Southbound cars cross a steady eastbound stream coming from their right. Under a strict yield-to-the-right
        // rule they starve; first come, first served lets each one go when it got there first.
        var net = Cross();
        int north = NodeAt(net, 0, -200), south = NodeAt(net, 0, 200), west = NodeAt(net, -200, 0), east = NodeAt(net, 200, 0);
        SetEnd(net, north, 4, 0);
        SetEnd(net, south, 0, 20);
        SetEnd(net, west, 30, 0);
        SetEnd(net, east, 0, 20);
        var sim = Run(net, 600);
        int stuck = sim.Cars.Count(c => c.Origin == north) + sim.StatsAt(north).Waiting;
        Assert.True(stuck <= 6, $"{stuck} southbound cars are still queued");
    }

    [Fact]
    public void DriversRememberTheLastSignThroughATurn()
    {
        // From the west end, past a 25 mph sign, then right onto the southern road, which has no sign.
        var net = Cross();
        int west = NodeAt(net, -200, 0);
        foreach (int end in net.Nodes.Keys.Where(id => net.KindOf(id) == NodeKind.RoadEnd).ToList())
            SetEnd(net, end, end == west ? 6 : 0, end == NodeAt(net, 0, 200) ? 20 : 0);
        int westRoad = net.RoadsAt(west)[0];
        bool forward = net.Roads[westRoad].NodeA == west;
        Assert.Null(NetworkEditor.AddSign(net, westRoad, forward ? 0.5f : 0.5f, forward, Units.MphToMetersPerSecond(25), out _));

        var sim = new Simulation();
        sim.Reset(net);
        sim.Drivers = TraitSettings.Off; // nobody misses the sign or speeds
        bool sawTurnedCar = false;
        for (int i = 0; i < 3000; i++)
        {
            sim.Step();
            foreach (Car car in sim.Cars.Where(c => c.Segment is Lane { Id.RoadId: var r } && r != westRoad))
            {
                Assert.Equal(25, Units.MetersPerSecondToMph(car.RememberedLimit), 3);
                Assert.True(car.Speed <= car.RememberedLimit + 0.01f);
                sawTurnedCar = true;
            }
        }
        Assert.True(sawTurnedCar);
    }

    [Fact]
    public void EditsOnlyRemoveCarsOnRoadsThatChanged()
    {
        var net = Cross();
        var sim = Run(net, 120);
        int north = NodeAt(net, 0, -200), northRoad = net.RoadsAt(north)[0];
        int before = sim.Cars.Count, onNorth = sim.Cars.Count(c => c.Segment is Lane { Id.RoadId: var r } && r == northRoad);
        Assert.True(onNorth > 0 && before > onNorth);

        Assert.Null(NetworkEditor.AddSign(net, northRoad, 0.5f, true, Units.MphToMetersPerSecond(45), out _));
        sim.Step();
        Assert.True(sim.Cars.Count >= before - 2); // a car or two may leave the map during the step

        int count = sim.Cars.Count;
        onNorth = sim.Cars.Count(c => c.Segment is Lane { Id.RoadId: var r } && r == northRoad);
        int leavingNow = sim.Cars.Count(c => c.Segment.Length - c.Distance < 2);
        Assert.Null(NetworkEditor.DeleteNode(net, north));
        sim.Step();
        Assert.InRange(sim.Cars.Count, count - onNorth - leavingNow - 4, count - onNorth + 2);
        Assert.DoesNotContain(sim.Cars, c => c.Destination == north);
    }

    [Fact]
    public void SameMapSameTraffic()
    {
        var a = Run(Cross(), 100);
        var b = Run(Cross(), 100);
        Assert.Equal(a.Cars.Select(c => (c.Id, c.Position)), b.Cars.Select(c => (c.Id, c.Position)));
        Assert.NotEmpty(a.Cars);
    }
}
