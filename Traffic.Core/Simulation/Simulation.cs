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
    const int MaxWaiting = 100;             // a generator's queue of cars not yet on the map stops growing here
    const float UrgencyDistance = 300;      // meters (about 1,000 ft) per lane change needed, over which urgency builds
    const float NoChangeNearEndSeconds = 2; // no lane changes this close (in time) to the end of a lane
    const float MinChangeGap = 1;           // meters; a lane change never leaves less than this to either neighbor
    const float LetInSeconds = 4;           // zipper: a car lets in at most one merger this often
    const float MergeWaitSpeed = 3;         // m/s; below this near the end of its lane, a merger asks to be let in
    const float SlideSpeed = RoadTypes.LaneWidthFeet * Units.MetersPerFoot / Mobil.LaneChangeSeconds; // m/s sideways

    readonly List<Car> cars = [];
    readonly Dictionary<int, EndState> ends = [];
    Dictionary<Segment, List<Car>> onSegment = [];
    Random random = new(Seed);
    int nextCarId = 1;
    RoadNetwork? builtNetwork;
    long builtVersion;

    sealed class EndState
    {
        public (int Destination, List<LinkId> Links)? Next; // the waiting car's trip, picked once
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
        foreach (Car car in cars)
            ConsiderLaneChange(car);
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
        foreach (EndState end in ends.Values)
            end.Next = null; // routes are re-picked on the new lanes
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
        Lane lane = now as Lane ?? Lanes.Lanes[((Connector)now).To];
        var links = IsDestination(car.Destination) ? RouteTo(lane.Link, car.Destination) : null;
        if (links is null)
        {
            if (PickDestination(lane.Link, car.Origin) is not var (destination, newLinks))
                return false;
            (car.Destination, links) = (destination, newLinks);
        }
        (car.Links, car.LinkIndex) = (links, 0);
        var path = Lanes.Path(lane, links, 0);
        car.Route = now is Connector ? [now, .. path] : path;
        car.RouteIndex = 0;
        car.Reserved = now as Connector; // WaitingSince is kept, so an edit doesn't make everyone tie for longest waiter
        return true;
    }

    bool IsDestination(int nodeId) => Network.Nodes.TryGetValue(nodeId, out Node? node) && node.End is { SinkPerMinute: > 0 };

    List<LinkId>? RouteTo(LinkId start, int destination) => Router.Route(Lanes, start, destination, Network.Nodes[destination].Position);

    /// <summary>A reachable road end other than the origin, chosen in proportion to sink rate.</summary>
    (int Destination, List<LinkId> Links)? PickDestination(LinkId start, int origin)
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
            if (!Lanes.HasLink(LaneGraph.Out(Network, Network.RoadsAt(node.Id)[0], node.Id)))
                continue; // the end of a one-way road: no lane leads out, so it never generates
            if (end.GeneratorPerMinute != state.Rate)
            {
                state.Rate = end.GeneratorPerMinute;
                state.NextArrival = state.Rate > 0 ? now + NextArrivalGap(state.Rate) : double.PositiveInfinity;
            }
            for (; now >= state.NextArrival; state.NextArrival += NextArrivalGap(state.Rate))
                state.Waiting = Math.Min(state.Waiting + 1, MaxWaiting);
            if (state.Waiting > 0)
                TryEnter(node, end, state);
        }
    }

    double NextArrivalGap(float perMinute) => -Math.Log(1 - random.NextDouble()) * 60 / perMinute; // exponential: random arrivals

    /// <summary>The waiting car's destination is picked first; it then enters the rightmost lane with room that leads
    /// on along its route, else the rightmost lane with room.</summary>
    void TryEnter(Node node, RoadEnd end, EndState state)
    {
        LinkId link = LaneGraph.Out(Network, Network.RoadsAt(node.Id)[0], node.Id);
        state.Next ??= PickDestination(link, node.Id);
        if (state.Next is not var (destination, links))
        {
            state.Waiting--; // nowhere reachable to go: the arrival is dropped
            return;
        }
        var lanes = Lanes.LanesOf(link).Where(l => l.Pocket == Pockets.None).Reverse()
            .OrderBy(l => links.Count > 1 && !Lanes.Serves(l.Id, links[1]));
        foreach (Lane lane in lanes)
            if (RoomToEnter(lane, end.DefaultSpeedLimit) is float speed)
            {
                state.Waiting--;
                state.Next = null;
                Enter(node, end, state, lane, destination, links, speed);
                return;
            }
    }

    /// <summary>The speed a new car can enter the lane at, or null if there's no room.</summary>
    float? RoomToEnter(Lane lane, float speed)
    {
        float start = Math.Min(Car.Length, lane.Length);
        if (cars.Where(c => c.Segment == lane).MinBy(c => c.Distance) is not Car last)
            return speed;
        // At the limit if there's a safe following gap for it, else no slower than the car ahead (waiting until
        // there's a safe gap for that), so cars only start stopped when the road at the generator is stopped.
        float room = last.Distance - Car.Length - start - Idm.MinGap - SpawnSpacing;
        return room < MathF.Min(speed, last.Speed) * Idm.TimeGap ? null : MathF.Min(speed, MathF.Max(last.Speed, room / Idm.TimeGap));
    }

    void Enter(Node node, RoadEnd end, EndState state, Lane lane, int destination, List<LinkId> links, float speed)
    {
        float start = Math.Min(Car.Length, lane.Length);
        var car = new Car(nextCarId++, node.Id, end.DefaultSpeedLimit, random.NextSingle())
        {
            Destination = destination,
            Links = links,
            Route = Lanes.Path(lane, links, 0),
            Distance = start,
            Speed = speed,
        };
        PassSigns(car, lane, -1, start);
        car.Speed = MathF.Min(car.Speed, DesiredSpeed(car).Speed); // e.g. starting on a bend
        car.UpdatePose();
        (car.PreviousPosition, car.PreviousHeading) = (car.Position, car.Heading);
        cars.Add(car);
        state.Generated++;
    }

    void Decide(Car car)
    {
        float v = car.Speed;
        GiveUpMissedTurn(car);

        (float v0, car.Doing, float brake) = DesiredSpeed(car);
        car.DesiredSpeed = v0;
        float accel = Idm.Acceleration(v, v0);
        if (v > v0)
            accel = MathF.Min(accel, -MathF.Min(brake, Idm.MaxBraking));

        (car.LeaderGap, car.LeaderSpeed) = FindLeader(car);
        if (car.LeaderGap is float gap)
        {
            float following = Idm.Acceleration(v, v0, gap, car.LeaderSpeed);
            if (following < accel)
                (accel, car.Doing) = (following, CarActivity.Following);
        }

        if (StopLine(car) is float toLine)
            accel = MathF.Min(accel, Idm.Acceleration(v, v0, toLine + Idm.MinGap - StopLineMargin, 0));
        if (LetInGap(car) is var (mergerGap, mergerSpeed))
            accel = MathF.Min(accel, Idm.Acceleration(v, v0, mergerGap, mergerSpeed));
        car.Acceleration = accel;
    }

    /// <summary>
    /// Tactical layer: MOBIL against the lanes either side, biased toward lanes that lead on along the route as the end
    /// of this one gets close. A car waiting at a lane that ends asks the car behind its gap to let it in (zipper).
    /// </summary>
    void ConsiderLaneChange(Car car)
    {
        if (car.Segment is not Lane lane || car.Reserved is not null || SimTimeSeconds - car.LastLaneChange < Mobil.MinSecondsBetweenChanges
            || lane.Length - car.Distance < car.Speed * NoChangeNearEndSeconds)
            return;
        float along = lane.Along(car.Distance), urgency = Urgency(car, lane, car.Distance);
        var mine = CarsOn(lane);
        Car? oldFollower = mine.IndexOf(car) is > 0 and var i ? mine[i - 1] : null;
        (float Now, float After) old = (0, 0);
        if (oldFollower is not null)
        {
            float toMe = car.Distance - Car.Length - oldFollower.Distance;
            old = (oldFollower.Acceleration, car.LeaderGap is float g
                ? Idm.Acceleration(oldFollower.Speed, oldFollower.DesiredSpeed, toMe + Car.Length + g, car.LeaderSpeed)
                : Idm.Acceleration(oldFollower.Speed, oldFollower.DesiredSpeed));
        }

        (Lane Lane, float Distance, Car? Follower, int Side, float Score)? best = null;
        foreach (int side in new[] { -1, 1 })
        {
            if (Lanes.Neighbor(lane.Id, side) is not Lane next || !next.Covers(along))
                continue;
            float d = next.FromAlong(along);
            if (d < Car.Length || d > next.Length)
                continue;
            var (leaderGap, leaderSpeed, follower, followerGap) = Around(next, d);
            bool letIn = follower is not null && follower.LetIn == car; // it is already holding back for this car
            if (leaderGap < MinChangeGap || followerGap < (letIn ? 0 : MinChangeGap))
                continue;
            float ownAfter = leaderGap is float.PositiveInfinity
                ? Idm.Acceleration(car.Speed, car.DesiredSpeed)
                : Idm.Acceleration(car.Speed, car.DesiredSpeed, leaderGap, leaderSpeed);
            (float, float) newFollower = follower is null || letIn ? (0, 0)
                : (follower.Acceleration, Idm.Acceleration(follower.Speed, follower.DesiredSpeed, followerGap, car.Speed));
            float urgencyAfter = Urgency(car, next, d);
            if (!Mobil.ShouldChange((car.Acceleration, ownAfter), newFollower, old, urgency, urgencyAfter, side > 0))
                continue;
            float score = ownAfter - car.Acceleration - Mobil.StrategicBias * (urgencyAfter - urgency);
            if (best is null || score > best.Value.Score)
                best = (next, d, follower, side, score);
        }

        if (best is var (to, distance, newBehind, direction, _))
        {
            float spacing = Vector2.Distance(lane.At(car.Distance).Point, to.At(distance).Point);
            mine.Remove(car);
            if (!onSegment.TryGetValue(to, out var theirs))
                onSegment[to] = theirs = [];
            theirs.Insert(theirs.Count(c => c.Distance < distance), car);
            (car.Route, car.RouteIndex, car.Distance) = (Lanes.Path(to, car.Links, car.LinkIndex), 0, distance);
            car.LateralOffset -= direction * spacing;
            car.LastLaneChange = SimTimeSeconds;
            Decide(car);
            car.Doing = CarActivity.ChangingLane;
            if (newBehind is not null)
                Decide(newBehind);
        }
        else if (LaneEndsShort(car) && Lanes.From(lane.Id).Count == 0 && car.Speed < MergeWaitSpeed)
            AskToBeLetIn(car, lane, along);
    }

    /// <summary>Zipper: the first car behind this one in the lane it needs holds back for it, if it hasn't just let
    /// someone else in.</summary>
    void AskToBeLetIn(Car car, Lane lane, float along)
    {
        LinkId next = car.Links[car.LinkIndex + 1];
        var target = Lanes.LanesOf(lane.Link).Where(l => Lanes.Serves(l.Id, next)).MinBy(l => Math.Abs(l.Id.Index - lane.Id.Index));
        if (target is null || Lanes.Neighbor(lane.Id, Math.Sign(target.Id.Index - lane.Id.Index)) is not Lane beside || !beside.Covers(along))
            return;
        float d = beside.FromAlong(along);
        if (CarsOn(beside).LastOrDefault(c => c.Distance <= d - Car.Length) is Car behind && behind.LetIn is null
            && SimTimeSeconds - behind.LastLetIn >= LetInSeconds)
            behind.LetIn = car;
    }

    /// <summary>Around a spot d along a lane: the gap to and speed of the car ahead (infinite if none), and the car
    /// behind with its gap. Gaps are bumper to bumper for a car whose front would be at d.</summary>
    (float LeaderGap, float LeaderSpeed, Car? Follower, float FollowerGap) Around(Lane lane, float d)
    {
        var list = CarsOn(lane);
        int ahead = list.FindIndex(c => c.Distance > d);
        Car? leader = ahead >= 0 ? list[ahead] : null, follower = (ahead >= 0 ? ahead : list.Count) is > 0 and var k ? list[k - 1] : null;
        float leaderGap = leader is not null ? leader.Distance - Car.Length - d : float.PositiveInfinity, leaderSpeed = leader?.Speed ?? 0;
        if (leader is null && Lanes.From(lane.Id).SelectMany(CarsOn).Where(o => o.Distance < Car.Length).MinBy(o => o.Distance) is Car rear)
            (leaderGap, leaderSpeed) = (lane.Length - d + rear.Distance - Car.Length, rear.Speed); // its rear is still in the lane
        float followerGap = follower is not null ? d - Car.Length - follower.Distance : float.PositiveInfinity;
        // A car still on a connector into the lane is behind too (its distance counted back from the lane's start).
        if (follower is null && onSegment.Where(kv => kv.Key is Connector c && c.To == lane.Id)
                .SelectMany(kv => kv.Value.Select(o => (Car: o, At: o.Distance - kv.Key.Length))).OrderByDescending(x => x.At).FirstOrDefault() is { Car: not null } x)
            (follower, followerGap) = (x.Car, d - Car.Length - x.At);
        return (leaderGap, leaderSpeed, follower, followerGap);
    }

    /// <summary>
    /// Strategic layer: 0 when the lane leads on along the car's route, otherwise rising to 1 as the end of the lane
    /// gets close, over UrgencyDistance for each lane change still needed.
    /// </summary>
    float Urgency(Car car, Lane lane, float distance)
    {
        if (car.LinkIndex >= car.Links.Count - 1)
            return 0;
        LinkId next = car.Links[car.LinkIndex + 1];
        if (Lanes.Serves(lane.Id, next))
            return 0;
        var targets = Lanes.LanesOf(lane.Link).Where(l => Lanes.Serves(l.Id, next)).ToList();
        if (targets.Count == 0)
            return 0;
        int changes = targets.Min(t => Math.Abs(t.Id.Index - lane.Id.Index));
        return Math.Clamp(1 - (lane.Length - distance) / changes / UrgencyDistance, 0, 1);
    }

    /// <summary>The remembered limit, lowered ahead of turns and bends so the car brakes into them gently.</summary>
    /// <summary>Brake: the deceleration that still meets every cap in time (IDM alone brakes too gently above v0).</summary>
    static (float Speed, CarActivity Why, float Brake) DesiredSpeed(Car car)
    {
        (float v0, CarActivity why, float brake) = (car.RememberedLimit, CarActivity.Driving, 0f);
        void Cap(float cap, float distance, CarActivity reason)
        {
            float allowed = MathF.Sqrt(cap * cap + 2 * Idm.ComfortableBraking * MathF.Max(0, distance));
            if (allowed < v0)
                (v0, why) = (allowed, reason);
            brake = MathF.Max(brake, (car.Speed * car.Speed - cap * cap) / (2 * MathF.Max(distance, 1)));
        }
        float ahead = -car.Distance;
        for (int k = car.RouteIndex; k < car.Route.Count && ahead < LookAhead; ahead += car.Route[k++].Length)
            if (car.Route[k] is Connector c)
                Cap(c.MaxSpeed, ahead, CarActivity.SlowingForTurn);
            else
                foreach (var (at, cap) in ((Lane)car.Route[k]).CurveCaps)
                    if (ahead + at > -Car.Length && ahead + at < LookAhead) // still under the car counts too
                        Cap(cap, ahead + at, CarActivity.SlowingForCurve);
        return (v0, why, brake);
    }

    float DecisionDistance(Car car) => MathF.Max(car.Speed * car.Speed / (2 * Idm.ComfortableBraking) + DecisionMargin, MinDecisionDistance);

    /// <summary>True when the car's lane ends without leading on along its route (it needs a lane change).</summary>
    static bool LaneEndsShort(Car car) => car.RouteIndex == car.Route.Count - 1 && car.LinkIndex < car.Links.Count - 1;

    /// <summary>Missed turn: at the decision point, still in a lane that doesn't lead on along the route but does lead
    /// somewhere. The car carries on and re-routes from where its lane goes.</summary>
    void GiveUpMissedTurn(Car car)
    {
        if (car.Segment is not Lane lane || !LaneEndsShort(car) || lane.Length - car.Distance > DecisionDistance(car))
            return;
        var exits = Lanes.From(lane.Id).Select(c => c.To.Link).Distinct().ToList();
        if (exits.Count == 0)
            return; // a lane that ends: wait for a gap instead (StopLine)
        var best = exits.Select(link => RouteTo(link, car.Destination)).Where(r => r is not null)
            .MinBy(r => Router.Length(Lanes, r!));
        if (best is null)
        {
            if (exits.Select(link => PickDestination(link, car.Origin)).FirstOrDefault(p => p is not null) is not var (destination, links))
                return;
            (car.Destination, best) = (destination, links);
        }
        (car.Links, car.LinkIndex) = ([lane.Link, .. best], 0);
        (car.Route, car.RouteIndex) = (Lanes.Path(lane, car.Links, 0), 0);
    }

    /// <summary>Zipper: the gap to a merger this car is letting in, or null (and then it lets no one in).</summary>
    (float Gap, float Speed)? LetInGap(Car car)
    {
        if (car.LetIn is not Car merger)
            return null;
        if (cars.Contains(merger) && merger.Segment is Lane from && car.Segment is Lane lane && lane.Link == from.Link
            && Math.Abs(lane.Id.Index - from.Id.Index) == 1 && LaneEndsShort(merger) && lane.Covers(from.Along(merger.Distance)))
        {
            float gap = lane.FromAlong(from.Along(merger.Distance)) - Car.Length - car.Distance;
            if (gap >= 0)
                return (gap, merger.Speed);
        }
        (car.LetIn, car.LastLetIn) = (null, SimTimeSeconds);
        return null;
    }

    /// <summary>Distance to a line the car must wait at (its exit isn't ready, or a junction rule says wait), or null.</summary>
    float? StopLine(Car car)
    {
        if (car.Segment is not Lane lane)
            return null;
        float toEnd = lane.Length - car.Distance;
        if (LaneEndsShort(car))
        {
            // Only a lane that goes nowhere (a lane drop) is waited at; otherwise the car gives up near the end.
            if (Lanes.From(lane.Id).Count > 0)
                return null;
            car.Doing = CarActivity.WaitingToMerge;
            return toEnd;
        }
        if (car.RouteIndex == car.Route.Count - 1)
        {
            if (SinkReady(car.Destination))
                return null;
            car.Doing = CarActivity.WaitingToExit;
            return toEnd;
        }
        // Only the first car in the lane decides at a junction; the ones behind just follow it.
        if (car.Route[car.RouteIndex + 1] is not Connector next || !(next.AtIntersection || next.Merging) || car.Reserved == next
            || CarsOn(lane)[^1] != car || toEnd > DecisionDistance(car))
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
                    Priority.First => !next.Merging && theirs < arrived - SameTimeSeconds, // the main road never yields to a ramp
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
            // At a merge, a car on another connector into the same lane that is nearer its end is ahead too.
            if (segment is Connector c)
            {
                float left = c.Length - Math.Max(0, -ahead);
                var merger = Lanes.ConflictsOf(c).Where(x => x.To == c.To).SelectMany(x => CarsOn(x).Select(o => (Car: o, Left: x.Length - o.Distance)))
                    .Where(m => m.Left < left || m.Left == left && m.Car.Id < car.Id).OrderBy(m => m.Left).FirstOrDefault();
                if (merger.Car is not null)
                    return (ahead + c.Length - merger.Left - Car.Length, merger.Car.Speed);
            }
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
                if (!LaneEndsShort(car) && SinkReady(car.Destination))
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
            if (car.Segment is Connector)
                car.LinkIndex++;
        }
        car.Distance = to;
        car.LateralOffset -= Math.Clamp(car.LateralOffset, -SlideSpeed * dt, SlideSpeed * dt);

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
