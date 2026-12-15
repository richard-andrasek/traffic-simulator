using System.Numerics;

namespace Traffic.Core;

/// <summary>The object the view talks to: the road network, the clock, and the cars driving on it.</summary>
public sealed class Simulation
{
    public const int Seed = 1;
    const float LookAhead = 200;            // meters a driver looks ahead for leaders and turns
    const float SameTimeSeconds = 2;        // arrivals this close count as "at the same time": then the car on the right goes first
    const float DeadlockAfterSeconds = 5;   // a car waiting this long goes if it has waited longest of those it yields to
    const float StopLineMargin = 0.5f;      // meters; cars waiting at a line stop this far short of it
    const float DecisionMargin = 5;         // meters beyond stopping distance where a car starts checking a junction
    const float MinDecisionDistance = 10;   // meters
    const float MinEstimateSpeed = 1;       // m/s; arrival times of stopped cars are worked out at this speed
    const float SpawnSpacing = 1;           // meters beyond the minimum gap a new car needs behind the last one

    readonly List<Car> cars = [];
    readonly Dictionary<int, EndState> ends = [];
    Dictionary<Segment, List<Car>> onSegment = [];
    Random random = new(Seed);
    int nextCarId = 1;
    RoadNetwork? builtNetwork;
    long builtVersion;

    sealed class EndState
    {
        public float Rate;
        public double NextArrival = double.PositiveInfinity, NextExit;
        public int Waiting, Generated, Absorbed;
    }

    public readonly record struct RoadEndStats(int Generated, int Absorbed, int Waiting);

    public SimulationClock Clock { get; } = new();

    /// <summary>Replaced as a whole with Reset (File ▸ New and Open).</summary>
    public RoadNetwork Network { get; private set; } = new();

    public LaneGraph Lanes { get; private set; } = LaneGraph.Build(new RoadNetwork());

    /// <summary>In spawn order, so every loop runs in the same order and a map replays identically.</summary>
    public IReadOnlyList<Car> Cars => cars;

    /// <summary>Fixed steps run so far.</summary>
    public long Tick { get; private set; }

    public double SimTimeSeconds => Tick * SimulationClock.StepSeconds;

    public RoadEndStats StatsAt(int nodeId) => ends.TryGetValue(nodeId, out EndState? e) ? new(e.Generated, e.Absorbed, e.Waiting) : default;

    /// <summary>A new network with no cars, fresh counters and the same random seed, so a map replays the same.</summary>
    public void Reset(RoadNetwork network)
    {
        Network = network;
        cars.Clear();
        ends.Clear();
        random = new(Seed);
        nextCarId = 1;
        Tick = 0;
        builtNetwork = null;
    }

    public void RemoveCar(int carId) => cars.RemoveAll(c => c.Id == carId);

    public void Advance(double realSeconds)
    {
        for (int steps = Clock.Advance(realSeconds); steps > 0; steps--)
            Step();
    }

    /// <summary>One fixed step: follow edits, spawn, every car decides, then every car moves.</summary>
    public void Step()
    {
        Sync();
        Spawn();
        onSegment = cars.GroupBy(c => c.Segment).ToDictionary(g => g.Key, g => g.OrderBy(c => c.Distance).ToList());
        foreach (Car car in cars)
            Decide(car);
        foreach (Car car in cars.ToArray())
            Move(car);
        Tick++;
    }

    /// <summary>After an edit: rebuild lanes, drop cars whose lane or connector changed shape, re-route the rest.</summary>
    void Sync()
    {
        if (Network == builtNetwork && Network.Version == builtVersion)
            return;
        (builtNetwork, builtVersion) = (Network, Network.Version);
        Lanes = LaneGraph.Build(Network);
        foreach (int nodeId in ends.Keys.ToList())
            if (!Network.Nodes.TryGetValue(nodeId, out Node? node) || node.End is null)
                ends.Remove(nodeId);
        cars.RemoveAll(car => !Reroute(car));
    }

    bool Reroute(Car car)
    {
        Segment old = car.Segment;
        Segment? now = Lanes.Find(old);
        if (now is null || Vector2.Distance(now.Points[0], old.Points[0]) > 1e-3f || MathF.Abs(now.Length - old.Length) > 1e-3f)
            return false;
        LaneId lane = now is Lane l ? l.Id : ((Connector)now).To;
        var route = IsDestination(car.Destination) ? RouteTo(lane, car.Destination) : null;
        if (route is null)
        {
            if (PickDestination(lane, car.Origin) is not var (destination, newRoute))
                return false;
            (car.Destination, route) = (destination, newRoute);
        }
        car.Route = now is Connector ? [now, .. route] : route;
        car.RouteIndex = 0;
        car.Reserved = now as Connector; // WaitingSince is kept, so an edit doesn't make everyone tie for longest waiter
        return true;
    }

    bool IsDestination(int nodeId) => Network.Nodes.TryGetValue(nodeId, out Node? node) && node.End is { SinkPerMinute: > 0 };

    List<Segment>? RouteTo(LaneId start, int destination) => Router.Route(Lanes, start, destination, Network.Nodes[destination].Position);

    /// <summary>A reachable road end other than the origin, chosen in proportion to sink rate.</summary>
    (int Destination, List<Segment> Route)? PickDestination(LaneId start, int origin)
    {
        var candidates = Network.Nodes.Values.Where(n => n.Id != origin && n.End is { SinkPerMinute: > 0 }).OrderBy(n => n.Id).ToList();
        while (candidates.Count > 0)
        {
            double pick = random.NextDouble() * candidates.Sum(n => n.End!.SinkPerMinute);
            Node chosen = candidates[^1];
            foreach (Node n in candidates)
                if ((pick -= n.End!.SinkPerMinute) < 0)
                {
                    chosen = n;
                    break;
                }
            if (RouteTo(start, chosen.Id) is { } route)
                return (chosen.Id, route);
            candidates.Remove(chosen);
        }
        return null;
    }

    /// <summary>Random arrivals at each road end; an arrival waits until there's room on the road.</summary>
    void Spawn()
    {
        double now = SimTimeSeconds;
        foreach (Node node in Network.Nodes.Values.OrderBy(n => n.Id))
        {
            if (node.End is not RoadEnd end || Network.RoadsAt(node.Id).Count != 1)
                continue;
            if (!ends.TryGetValue(node.Id, out EndState? state))
                ends[node.Id] = state = new();
            if (end.GeneratorPerMinute != state.Rate)
            {
                state.Rate = end.GeneratorPerMinute;
                state.NextArrival = state.Rate > 0 ? now + NextArrivalGap(state.Rate) : double.PositiveInfinity;
            }
            for (; now >= state.NextArrival; state.NextArrival += NextArrivalGap(state.Rate))
                state.Waiting++;
            if (state.Waiting > 0)
                TryEnter(node, end, state);
        }
    }

    double NextArrivalGap(float perMinute) => -Math.Log(1 - random.NextDouble()) * 60 / perMinute; // exponential: random arrivals

    void TryEnter(Node node, RoadEnd end, EndState state)
    {
        Lane lane = Lanes.Lanes[LaneGraph.Out(Network, Network.RoadsAt(node.Id)[0], node.Id)];
        float start = Math.Min(Car.Length, lane.Length), speed = end.DefaultSpeedLimit;
        if (cars.Where(c => c.Segment == lane).MinBy(c => c.Distance) is Car last)
        {
            float gap = last.Distance - Car.Length - start;
            if (gap < Idm.MinGap + SpawnSpacing)
                return;
            speed = Math.Clamp((gap - Idm.MinGap) / Idm.TimeGap, 0, speed);
        }
        state.Waiting--;
        if (PickDestination(lane.Id, node.Id) is not var (destination, route))
            return; // nowhere reachable to go: the arrival is dropped
        var car = new Car(nextCarId++, node.Id, end.DefaultSpeedLimit, random.NextSingle())
        {
            Destination = destination,
            Route = route,
            Distance = start,
            Speed = speed,
        };
        PassSigns(car, lane, -1, start);
        car.UpdatePose();
        (car.PreviousPosition, car.PreviousHeading) = (car.Position, car.Heading);
        cars.Add(car);
        state.Generated++;
    }

    void Decide(Car car)
    {
        float v = car.Speed;

        // Desired speed: the remembered limit, lowered ahead of turns so the car brakes into them gently.
        float v0 = car.RememberedLimit, ahead = -car.Distance;
        for (int k = car.RouteIndex; k < car.Route.Count && ahead < LookAhead; ahead += car.Route[k++].Length)
            if (car.Route[k] is Connector c)
                v0 = MathF.Min(v0, MathF.Sqrt(c.MaxSpeed * c.MaxSpeed + 2 * Idm.ComfortableBraking * MathF.Max(0, ahead)));
        float accel = Idm.Acceleration(v, v0);
        car.Doing = v0 < car.RememberedLimit ? CarActivity.SlowingForTurn : CarActivity.Driving;

        (car.LeaderGap, car.LeaderSpeed) = FindLeader(car);
        if (car.LeaderGap is float gap)
        {
            float following = Idm.Acceleration(v, v0, gap, car.LeaderSpeed);
            if (following < accel)
                (accel, car.Doing) = (following, CarActivity.Following);
        }

        if (StopLine(car) is float toLine)
            accel = MathF.Min(accel, Idm.Acceleration(v, v0, toLine + Idm.MinGap - StopLineMargin, 0));
        car.Acceleration = accel;
    }

    /// <summary>Distance to a line the car must wait at (its exit isn't ready, or a junction rule says wait), or null.</summary>
    float? StopLine(Car car)
    {
        if (car.Segment is not Lane lane)
            return null;
        float toEnd = lane.Length - car.Distance;
        if (car.RouteIndex == car.Route.Count - 1)
        {
            if (SinkReady(car.Destination))
                return null;
            car.Doing = CarActivity.WaitingToExit;
            return toEnd;
        }
        // Only the first car in the lane decides at a junction; the ones behind just follow it.
        if (car.Route[car.RouteIndex + 1] is not Connector { AtIntersection: true } next || car.Reserved == next || CarsOn(lane)[^1] != car
            || toEnd > MathF.Max(car.Speed * car.Speed / (2 * Idm.ComfortableBraking) + DecisionMargin, MinDecisionDistance))
            return null;
        if (MustWait(car, next, toEnd) is CarActivity why)
        {
            car.Doing = why;
            car.WaitingSince ??= SimTimeSeconds;
            return toEnd;
        }
        (car.Reserved, car.WaitingSince) = (next, null); // committed: others now see the connector as taken
        return null;
    }

    bool SinkReady(int nodeId) =>
        ends.TryGetValue(nodeId, out EndState? e) && SimTimeSeconds >= e.NextExit && Network.Nodes[nodeId].End is { SinkPerMinute: > 0 };

    /// <summary>The uncontrolled intersection rules (MILESTONE_3 section 5): why the car must wait, or null to go.</summary>
    CarActivity? MustWait(Car car, Connector next, float toLine)
    {
        double now = SimTimeSeconds;
        double arrived = car.WaitingSince ?? now + toLine / MathF.Max(car.Speed, MinEstimateSpeed);
        foreach (Connector other in Lanes.ConflictsOf(next))
        {
            if (cars.Any(o => o != car && (o.Reserved == other || o.Segment == other)))
                return CarActivity.Yielding; // nobody drives into a car already in the intersection
            // Only the first car in that lane can get there before this one; the cars queued behind it can't.
            if (CarsOn(Lanes.Lanes[other.From]).LastOrDefault() is Car o && o.RouteIndex + 1 < o.Route.Count && o.Route[o.RouteIndex + 1] == other)
            {
                if (NoRoom(o, other))
                    continue; // it can't go anyway, so don't wait for it
                // Deadlock breaker: after a while, the longest waiter goes (ties to the lower car id).
                if (o.WaitingSince is double theirWait && car.WaitingSince is double mine && now - mine > DeadlockAfterSeconds
                    && (mine, car.Id).CompareTo((theirWait, o.Id)) < 0)
                    continue;
                // First come, first served: when they reach (or reached) their stop line. Priority (yield to the
                // right, left turns yield to oncoming) only decides arrivals within SameTimeSeconds of each other.
                double theirs = o.WaitingSince ?? now + (o.Segment.Length - o.Distance) / MathF.Max(o.Speed, MinEstimateSpeed);
                bool wait = Lanes.Who(next, other) switch
                {
                    Priority.Second => theirs < arrived + SameTimeSeconds,
                    Priority.First => theirs < arrived - SameTimeSeconds,
                    _ => theirs < arrived || theirs == arrived && o.Id < car.Id,
                };
                if (wait)
                    return CarActivity.Yielding;
            }
        }
        return NoRoom(car, next) ? CarActivity.WaitingForRoom : null;
    }

    /// <summary>Don't block the box: true when the whole car wouldn't fit on the connector's exit lane.</summary>
    bool NoRoom(Car car, Connector next)
    {
        Lane exit = Lanes.Lanes[next.To];
        float room = CarsOn(exit).FirstOrDefault() is Car lastOut ? lastOut.Distance - Car.Length : exit.Length;
        room -= cars.Count(o => o != car && (o.Reserved?.To == next.To || o.Segment is Connector c && c.To == next.To)) * (Car.Length + Idm.MinGap);
        return room < Car.Length + Idm.MinGap;
    }

    List<Car> CarsOn(Segment segment) => onSegment.TryGetValue(segment, out var list) ? list : [];

    /// <summary>Bumper-to-bumper gap to the nearest car ahead along the route, and its speed.</summary>
    (float? Gap, float Speed) FindLeader(Car car)
    {
        float ahead = -car.Distance; // from the car's front to the start of the segment being looked at
        for (int k = car.RouteIndex; k < car.Route.Count && ahead < LookAhead; ahead += car.Route[k++].Length)
        {
            Segment segment = car.Route[k];
            foreach (Car o in CarsOn(segment))
                if (o != car && (k > car.RouteIndex || o.Distance > car.Distance || o.Distance == car.Distance && o.Id < car.Id))
                    return (ahead + o.Distance - Car.Length, o.Speed);
            // A car that just left this lane on any connector may still have its rear in the lane.
            if (segment is Lane lane)
            {
                Car? rear = Lanes.From(lane.Id).SelectMany(CarsOn).Where(o => o != car && o.Distance < Car.Length).MinBy(o => o.Distance);
                if (rear is not null)
                    return (ahead + lane.Length + rear.Distance - Car.Length, rear.Speed);
            }
        }
        return (null, 0);
    }

    void Move(Car car)
    {
        const float dt = (float)SimulationClock.StepSeconds;
        (car.PreviousPosition, car.PreviousHeading) = (car.Position, car.Heading);
        float a = car.Acceleration, v = car.Speed, speed = v + a * dt;
        float step = speed >= 0 ? v * dt + a * dt * dt / 2 : v * v / (-2 * a);
        speed = MathF.Max(0, speed);
        // Accidents are off: never closer than bumper to bumper (leaders only move forward, so the gap
        // measured before anyone moved is safe).
        if (car.LeaderGap is float gap && step > MathF.Max(0, gap))
            (step, speed) = (MathF.Max(0, gap), MathF.Min(speed, car.LeaderSpeed));
        car.Speed = speed;

        float from = car.Distance, to = from + step;
        while (true)
        {
            Segment segment = car.Segment;
            if (segment is Lane lane)
                PassSigns(car, lane, from, MathF.Min(to, lane.Length));
            if (to <= segment.Length)
                break;
            if (car.RouteIndex == car.Route.Count - 1)
            {
                if (SinkReady(car.Destination))
                {
                    EndState end = ends[car.Destination];
                    end.Absorbed++;
                    end.NextExit = SimTimeSeconds + 60 / Network.Nodes[car.Destination].End!.SinkPerMinute;
                    cars.Remove(car);
                    return;
                }
                (to, car.Speed) = (segment.Length, 0);
                break;
            }
            (to, from) = (to - segment.Length, -1);
            car.RouteIndex++;
        }
        car.Distance = to;

        // Release a reserved connector once the car's rear has left it.
        if (car.Reserved is Connector reserved)
        {
            int at = IndexOf(car.Route, reserved);
            if (at < 0 || at < car.RouteIndex - 1 || at == car.RouteIndex - 1 && car.Distance >= Car.Length)
                car.Reserved = null;
        }
        car.UpdatePose();
    }

    static int IndexOf(IReadOnlyList<Segment> route, Segment segment)
    {
        for (int i = 0; i < route.Count; i++)
            if (route[i] == segment)
                return i;
        return -1;
    }

    /// <summary>Signs passed between two distances along a lane. Signs are never missed in this milestone.</summary>
    static void PassSigns(Car car, Lane lane, float from, float to)
    {
        foreach (var (distance, limit) in lane.Signs)
            if (distance > from && distance <= to)
                (car.ActualLimit, car.RememberedLimit) = (limit, limit);
    }
}
