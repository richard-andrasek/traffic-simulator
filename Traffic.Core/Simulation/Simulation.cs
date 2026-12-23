using System.Numerics;

namespace Traffic.Core;

/// <summary>The object the view talks to: the road network, the clock, and the cars driving on it.</summary>
public sealed class Simulation
{
    public const int Seed = 1;
    const float LookAhead = 200;            // meters a driver looks ahead for leaders and turns
    const float StopLineMargin = 0.5f;      // meters; cars waiting at a line stop this far short of it
    const float DecisionMargin = 5;         // meters beyond stopping distance where a car starts checking a junction
    const float MinDecisionDistance = 10;   // meters
    const float MinEstimateSpeed = 1;       // m/s; arrival times of stopped cars are worked out at this speed
    const float SpawnSpacing = 1;           // meters beyond the minimum gap a new car needs behind the last one
    const int MaxWaiting = 100;             // a generator's queue of cars not yet on the map stops growing here
    const float NoChangeNearEndSeconds = 2; // no lane changes this close (in time) to the end of a lane
    const float LetInSeconds = 4;           // zipper: a car lets in at most one merger this often
    const float MergeWaitSpeed = 3;         // m/s; below this near the end of its lane, a merger asks to be let in
    const float WaveSpeed = 2, WaveDistance = 10; // m/s, m: a main-road car crawling this slowly, this near its line, may wave a side car out
    const float WaveSeconds = 6;            // a wave lapses if the side car hasn't gone by then
    const float WaveAfterSeconds = 10;      // only a side car that has waited this long gets waved out
    const float FrustrationBuildSeconds = 60, FrustrationDrainSeconds = 30;
    const float FrustratedBelow = 0.6f;     // share of desired speed under which a driver grows frustrated
    const float SwingPeriodSeconds = 30;    // intoxicated speed swings
    const float WeavePeriodSeconds = 4;     // weaving within the lane
    const float FullWanderSpeed = 10;       // m/s (about 22 mph); weaving and drift shrink to nothing as a car stops
    const float MinChangeSpeed = 2;         // m/s (about 4 mph); slower cars only change lanes when their lane doesn't lead their way
    const float BlanksPerMinute = 1;        // distraction blanks at distraction 100 …
    const float MinBlankSeconds = 1, MaxBlankSeconds = 2;
    const float WrongTurnChance = 0.01f;    // per intersection, at unfamiliarity 100
    const float SuddenBrakeChance = 0.3f;   // per turn at an intersection, at indecision 100
    const float SuddenBrakeNear = 30, SuddenBrakeFar = 60; // meters before the line
    const float SuddenBrakeSeconds = 1, SuddenBrakeFactor = 1.5f;
    const float DriftChance = 0.01f;        // per road entered, at inexperience 100
    const float DriftSeconds = 3;
    const float StopZone = 10 * Units.MetersPerFoot;            // a stop counts within this distance of the line
    const float RollingStopSpeed = 3 * Units.MetersPerSecondPerMph; // stopping no slower than this is rolling: no pause
    const float LeftAcrossGap = 4.1f, RightGap = 6.2f, StraightGap = 6.5f, LeftGap = 7.1f; // base critical gaps, s (HCM)
    const float GapLookSpeed = SpeedLimits.MaxMph * Units.MetersPerSecondPerMph; // how far upstream a gap is looked for
    const float BoxWaitMargin = 2.5f;       // meters; a left turner waiting in the box stops this short of oncoming paths
    const float StoppedSpeed = 0.5f;        // m/s; a car slower than this has stopped (at a red it then has to start up again)
    // Leaving the queue at a light: at least this acceleration (m/s²), and these shares of the driver's usual time gap and
    // reaction time. Tuned to 1,700–1,900 cars per hour per lane with default drivers.
    const float QueueAcceleration = 2, QueueTimeGap = 0.8f, QueueReaction = 0.5f;
    const float UpToSpeed = 0.9f;           // share of the desired speed at which a car has left the queue
    const float LaneWidth = RoadTypes.LaneWidthFeet * Units.MetersPerFoot;
    const float SlideSpeed = LaneWidth / Mobil.LaneChangeSeconds; // m/s sideways

    readonly List<Car> cars = [];
    readonly Dictionary<int, EndState> ends = [];
    readonly Dictionary<int, SignalController> signals = [];
    Dictionary<Segment, List<Car>> onSegment = [];
    Random random = new(Seed);
    Random driverRandom = new(DriverSeed);
    const int DriverSeed = Seed + 1;        // specs, traits and mistakes: their own stream, so arrivals don't depend on them
    const int SignalSeedStep = 7919;        // spreads the random starts of lights with neighboring Node ids
    TraitSettings drivers = TraitSettings.Default;
    int nextCarId = 1;
    RoadNetwork? builtNetwork;
    long builtVersion;

    sealed class EndState
    {
        public (int Destination, List<LinkId> Links)? Next; // the waiting car's trip, picked once
        public (CarSpecs Specs, Traits Traits)? Driver;      // and its car and driver
        public float Rate;
        public double NextArrival = double.PositiveInfinity, NextExit;
        public int Waiting, Generated, Absorbed;
    }

    public readonly record struct RoadEndStats(int Generated, int Absorbed, int Waiting);

    public SimulationClock Clock { get; } = new();

    /// <summary>Replaced as a whole with Reset (File ▸ New and Open).</summary>
    public RoadNetwork Network { get; private set; } = new();

    public LaneGraph Lanes { get; private set; } = LaneGraph.Build(new RoadNetwork());

    /// <summary>The traffic lights, by Node id; in step with Lanes.</summary>
    public IReadOnlyDictionary<int, SignalController> Signals => signals;

    /// <summary>In spawn order, so every loop runs in the same order and a map replays identically.</summary>
    public IReadOnlyList<Car> Cars => cars;

    /// <summary>Fixed steps run so far.</summary>
    public long Tick { get; private set; }

    public double SimTimeSeconds => Tick * SimulationClock.StepSeconds;

    /// <summary>The Driver… settings: new cars are rolled from them. Saved with the map.</summary>
    public TraitSettings Drivers
    {
        get => drivers;
        set
        {
            drivers = value;
            foreach (EndState end in ends.Values)
                end.Driver = null; // the waiting cars get drivers from the new settings too
        }
    }

    /// <summary>New drivers for every car on the road; their cars stay the same.</summary>
    public void RerollDrivers()
    {
        foreach (Car car in cars)
            car.Traits = Personality.Roll(Drivers, driverRandom);
    }

    public RoadEndStats StatsAt(int nodeId) => ends.TryGetValue(nodeId, out EndState? e) ? new(e.Generated, e.Absorbed, e.Waiting) : default;

    /// <summary>A new network with no cars, fresh counters and the same random seed, so a map replays the same.</summary>
    public void Reset(RoadNetwork network)
    {
        Network = network;
        cars.Clear();
        ends.Clear();
        signals.Clear();
        random = new(Seed);
        driverRandom = new(DriverSeed);
        nextCarId = 1;
        Tick = 0;
        builtNetwork = null;
    }

    public void RemoveCar(int carId) => cars.RemoveAll(c => c.Id == carId);

    public void Advance(double realSeconds)
    {
        Sync(); // also while paused, so a new light shows right away
        for (int steps = Clock.Advance(realSeconds); steps > 0; steps--)
            Step();
    }

    /// <summary>One fixed step: follow edits, spawn, every car decides, then every car moves.</summary>
    public void Step()
    {
        Sync();
        foreach (SignalController signal in signals.Values)
            signal.Advance(SimulationClock.StepSeconds);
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
        SyncSignals();
    }

    /// <summary>A new light starts at a random point of its cycle, drawn from its Node id so lights don't affect each
    /// other; one whose phases changed starts over; the others only take new times.</summary>
    void SyncSignals()
    {
        foreach (int nodeId in signals.Keys.Except(Lanes.Signals.Keys).ToList())
            signals.Remove(nodeId);
        foreach (var (nodeId, plan) in Lanes.Signals)
        {
            var greens = Network.Nodes[nodeId].Signal!.Greens;
            if (signals.TryGetValue(nodeId, out SignalController? signal) && signal.HasPhases(plan))
                signal.Retime(plan, greens);
            else
                signals[nodeId] = new(plan, greens, signal is null ? new Random(Seed + SignalSeedStep * nodeId).NextDouble() : null);
        }
    }

    /// <summary>What the light shows a connector's traffic; null without a light.</summary>
    SignalLight? LightOf(Connector c) => c.Phase is int phase ? signals[c.NodeId].LightOf(phase) : null;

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
        state.Driver ??= (CarSpecs.Roll(driverRandom), Personality.Roll(Drivers, driverRandom));
        var (specs, traits) = state.Driver.Value;
        DriverParams p = Personality.Params(traits, specs, 0);
        if (state.Next is not var (destination, links))
        {
            state.Waiting--; // nowhere reachable to go: the arrival is dropped
            return;
        }
        var lanes = Lanes.LanesOf(link).Where(l => l.Pocket == Pockets.None).Reverse()
            .OrderBy(l => links.Count > 1 && !Lanes.Serves(l.Id, links[1]));
        foreach (Lane lane in lanes)
            if (RoomToEnter(lane, end.DefaultSpeedLimit, specs.Length, p) is float speed)
            {
                state.Waiting--;
                (state.Next, state.Driver) = (null, null);
                Enter(node, end, state, lane, destination, links, speed, specs, traits);
                return;
            }
    }

    /// <summary>The speed a new car can enter the lane at, or null if there's no room.</summary>
    float? RoomToEnter(Lane lane, float speed, float length, DriverParams p)
    {
        float start = Math.Min(length, lane.Length);
        if (cars.Where(c => c.Segment == lane).MinBy(c => c.Distance) is not Car last)
            return speed;
        // At the limit if there's a safe following gap for it, else no slower than the car ahead (waiting until
        // there's a safe gap for that), so cars only start stopped when the road at the generator is stopped.
        float room = last.Distance - last.Length - start - p.MinGap - SpawnSpacing;
        return room < MathF.Min(speed, last.Speed) * p.TimeGap ? null : MathF.Min(speed, MathF.Max(last.Speed, room / p.TimeGap));
    }

    void Enter(Node node, RoadEnd end, EndState state, Lane lane, int destination, List<LinkId> links, float speed, CarSpecs specs, Traits traits)
    {
        float start = Math.Min(specs.Length, lane.Length);
        var car = new Car(nextCarId++, node.Id, end.DefaultSpeedLimit, random.NextSingle(), specs, traits)
        {
            Phase = driverRandom.NextSingle() * 2 * MathF.PI,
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
        const float dt = (float)SimulationClock.StepSeconds;
        float v = car.Speed;
        double now = SimTimeSeconds;
        GiveUpMissedTurn(car);

        // Impatience: frustration builds while stuck well under the desired speed (not while waiting to leave the map).
        bool stuck = v < FrustratedBelow * car.DesiredSpeed && car.Doing != CarActivity.WaitingToExit;
        car.Frustration = Math.Clamp(car.Frustration + (stuck ? dt / FrustrationBuildSeconds : -dt / FrustrationDrainSeconds), 0, 1);
        DriverParams p = Personality.Params(car.Traits, car.Specs, car.Frustration);
        // A car that stood at a light watches for the green, pulls away briskly and stays close, until it is up to speed.
        car.LeavingQueue = v < StoppedSpeed ? NextConnector(car)?.Phase is not null : car.LeavingQueue && v < UpToSpeed * car.DesiredSpeed;
        if (car.LeavingQueue)
            p = p with { MaxAcceleration = MathF.Min(MathF.Max(QueueAcceleration, p.MaxAcceleration), car.Specs.MaxAcceleration), TimeGap = QueueTimeGap * p.TimeGap, ReactionTime = QueueReaction * p.ReactionTime };
        car.Params = p;
        TurnMistakes(car);

        (float v0, car.Doing, float brake) = DesiredSpeed(car);
        car.DesiredSpeed = v0;
        float accel = Idm.Acceleration(p, v, v0);
        if (v > v0)
            accel = MathF.Min(accel, -MathF.Min(brake, p.MaxBraking));

        // The car acts on the leader as it saw it one reaction time ago; a distracted driver sometimes stops looking.
        (car.LeaderGap, car.LeaderSpeed) = FindLeader(car);
        if (now >= car.BlankUntil && Chance(car, Trait.Distraction, BlanksPerMinute * dt / 60))
            car.BlankUntil = now + MinBlankSeconds + (MaxBlankSeconds - MinBlankSeconds) * driverRandom.NextSingle();
        car.See(Tick, now < car.BlankUntil);
        if (car.Perceived(Tick, p.ReactionTime) is (float gap, float leaderSpeed))
        {
            float following = Idm.Acceleration(p, v, v0, gap, leaderSpeed);
            if (following < accel)
                (accel, car.Doing) = (following, CarActivity.Following);
        }

        if (StopLine(car) is float toLine)
            accel = MathF.Min(accel, Idm.Acceleration(p, v, v0, toLine + p.MinGap - StopLineMargin, 0));
        if (LetInGap(car) is var (mergerGap, mergerSpeed))
            accel = MathF.Min(accel, Idm.Acceleration(p, v, v0, mergerGap, mergerSpeed));
        if (car.BrakeAt >= 0 && car.Segment is Lane lane && lane.Length - car.Distance <= car.BrakeAt)
            (car.BrakeAt, car.BrakeUntil) = (-1, now + SuddenBrakeSeconds);
        if (now < car.BrakeUntil)
            accel = MathF.Min(accel, -MathF.Min(SuddenBrakeFactor * p.ComfortableBraking, p.MaxBraking));
        car.Acceleration = accel;
    }

    /// <summary>True with the given chance at score 100, scaled down with the driver's score (never at 0).</summary>
    bool Chance(Car car, Trait trait, float atHundred) => car.Traits[trait] > 0 && driverRandom.NextSingle() < atHundred * car.Traits[trait] / 100;

    /// <summary>
    /// Mistakes before an intersection, rolled once per intersection when it gets close: a wrong turn (another
    /// connector from the same lane, then a new route from there) and sudden braking before a turn.
    /// </summary>
    void TurnMistakes(Car car)
    {
        if (car.Segment is not Lane lane || car.RouteIndex + 1 >= car.Route.Count || car.Route[car.RouteIndex + 1] is not Connector { AtIntersection: true } next
            || car.Considered == next || car.Reserved is not null || lane.Length - car.Distance > MathF.Max(SuddenBrakeFar, DecisionDistance(car)))
            return;
        car.Considered = next;
        var others = Lanes.From(lane.Id).Where(c => c.To.Link != next.To.Link).ToList();
        if (others.Count > 0 && Chance(car, Trait.Unfamiliarity, WrongTurnChance)
            && TurnOnto(car, lane, [others[driverRandom.Next(others.Count)].To.Link]))
            car.Considered = next = (Connector)car.Route[car.RouteIndex + 1];
        if (next.Turn != Turn.Straight && Chance(car, Trait.Indecision, SuddenBrakeChance))
            car.BrakeAt = SuddenBrakeNear + (SuddenBrakeFar - SuddenBrakeNear) * driverRandom.NextSingle();
    }

    /// <summary>
    /// Tactical layer: MOBIL against the lanes either side, biased toward lanes that lead on along the route as the end
    /// of this one gets close. A car waiting at a lane that ends asks the car behind its gap to let it in (zipper).
    /// </summary>
    void ConsiderLaneChange(Car car)
    {
        DriverParams p = car.Params;
        if (car.Segment is not Lane lane || car.Reserved is not null || SimTimeSeconds - car.LastLaneChange < p.SecondsBetweenChanges
            || lane.Length - car.Distance < car.Speed * NoChangeNearEndSeconds || car.Speed < MinChangeSpeed && LeadsOn(car, lane))
        {
            car.WantChange = null;
            return;
        }
        float along = lane.Along(car.Distance), urgency = Urgency(car, lane, car.Distance);
        var mine = CarsOn(lane);
        Car? oldFollower = mine.IndexOf(car) is > 0 and var i ? mine[i - 1] : null;
        (float Now, float After) old = (0, 0);
        if (oldFollower is not null)
        {
            float toMe = car.Distance - car.Length - oldFollower.Distance;
            old = (oldFollower.Acceleration, car.LeaderGap is float g
                ? Idm.Acceleration(oldFollower.Params, oldFollower.Speed, oldFollower.DesiredSpeed, toMe + car.Length + g, car.LeaderSpeed)
                : Idm.Acceleration(oldFollower.Params, oldFollower.Speed, oldFollower.DesiredSpeed));
        }

        (Lane Lane, float Distance, Car? Follower, int Side, float Score)? best = null;
        foreach (int side in new[] { -1, 1 })
        {
            if (Lanes.Neighbor(lane.Id, side) is not Lane next || !next.Covers(along))
                continue;
            float d = next.FromAlong(along);
            if (d < car.Length || d > next.Length)
                continue;
            var (leaderGap, leaderSpeed, follower, followerGap) = Around(next, d, car);
            bool letIn = follower is not null && follower.LetIn == car; // it is already holding back for this car
            // Never in front of a car committed to the junction ahead: it would be stuck behind this one, holding the junction.
            if (leaderGap < p.ChangeGap || followerGap < (letIn ? 0 : p.ChangeGap) || follower?.Reserved is not null)
                continue;
            float ownAfter = leaderGap is float.PositiveInfinity
                ? Idm.Acceleration(p, car.Speed, car.DesiredSpeed)
                : Idm.Acceleration(p, car.Speed, car.DesiredSpeed, leaderGap, leaderSpeed);
            (float, float) newFollower = follower is null || letIn ? (0, 0)
                : (follower.Acceleration, Idm.Acceleration(follower.Params, follower.Speed, follower.DesiredSpeed, followerGap, car.Speed));
            float urgencyAfter = Urgency(car, next, d);
            if (!Mobil.ShouldChange(p, (car.Acceleration, ownAfter), newFollower, old, urgency, urgencyAfter, side > 0))
                continue;
            float score = ownAfter - car.Acceleration - Mobil.StrategicBias * (urgencyAfter - urgency);
            if (best is null || score > best.Value.Score)
                best = (next, d, follower, side, score);
        }

        // The driver must want the same change for a whole hold (reaction time and indecision) before making it.
        if (best is var (_, _, _, wanted, _) && car.WantChange?.Side != wanted)
            car.WantChange = (wanted, SimTimeSeconds);
        else if (best is null)
            car.WantChange = null;
        if (best is var (to, distance, newBehind, direction, _) && SimTimeSeconds - car.WantChange!.Value.Since >= p.LaneChangeHold)
        {
            car.WantChange = null;
            float spacing = Vector2.Distance(lane.At(car.Distance).Point, to.At(distance).Point);
            mine.Remove(car);
            if (!onSegment.TryGetValue(to, out var theirs))
                onSegment[to] = theirs = [];
            theirs.Insert(theirs.Count(c => c.Distance < distance), car);
            (car.Route, car.RouteIndex, car.Distance) = (Lanes.Path(to, car.Links, car.LinkIndex), 0, distance);
            car.LateralOffset -= direction * spacing;
            car.LastLaneChange = SimTimeSeconds;
            car.ForgetPerception(); // the driver has just looked at the new lane
            Decide(car);
            car.Doing = CarActivity.ChangingLane;
            if (newBehind is not null)
                Decide(newBehind);
        }
        else if (best is null && LaneEndsShort(car) && Lanes.From(lane.Id).Count == 0 && car.Speed < MergeWaitSpeed)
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
        // The car asked decides once; one that refuses isn't asked again for a while, and the merger waits for the next.
        if (CarsOn(beside).LastOrDefault(c => c.Distance <= d - car.Length) is Car behind && behind.LetIn is null && behind.Reserved is null
            && SimTimeSeconds - behind.LastLetIn >= LetInSeconds)
        {
            if (driverRandom.NextSingle() < behind.Params.LetInChance)
                behind.LetIn = car;
            else
                behind.LastLetIn = SimTimeSeconds;
        }
    }

    /// <summary>Around a spot d along a lane: the gap to and speed of the car ahead (infinite if none), and the car
    /// behind with its gap. Gaps are bumper to bumper for `car` if its front were at d.</summary>
    (float LeaderGap, float LeaderSpeed, Car? Follower, float FollowerGap) Around(Lane lane, float d, Car car)
    {
        var list = CarsOn(lane);
        int ahead = list.FindIndex(c => c.Distance > d);
        Car? leader = ahead >= 0 ? list[ahead] : null, follower = (ahead >= 0 ? ahead : list.Count) is > 0 and var k ? list[k - 1] : null;
        float leaderGap = leader is not null ? leader.Distance - leader.Length - d : float.PositiveInfinity, leaderSpeed = leader?.Speed ?? 0;
        if (leader is null && Lanes.From(lane.Id).SelectMany(CarsOn).Where(o => o.Distance < o.Length).MinBy(o => o.Distance) is Car rear)
            (leaderGap, leaderSpeed) = (lane.Length - d + rear.Distance - rear.Length, rear.Speed); // its rear is still in the lane
        float followerGap = follower is not null ? d - car.Length - follower.Distance : float.PositiveInfinity;
        // A car still on a connector into the lane is behind too (its distance counted back from the lane's start).
        if (follower is null && onSegment.Where(kv => kv.Key is Connector c && c.To == lane.Id)
                .SelectMany(kv => kv.Value.Select(o => (Car: o, At: o.Distance - kv.Key.Length))).OrderByDescending(x => x.At).FirstOrDefault() is { Car: not null } x)
            (follower, followerGap) = (x.Car, d - car.Length - x.At);
        return (leaderGap, leaderSpeed, follower, followerGap);
    }

    /// <summary>
    /// Strategic layer: 0 when the lane leads on along the car's route, otherwise rising to 1 as the end of the lane
    /// gets close, over UrgencyDistance for each lane change still needed.
    /// </summary>
    float Urgency(Car car, Lane lane, float distance)
    {
        if (LeadsOn(car, lane))
            return 0;
        var targets = Lanes.LanesOf(lane.Link).Where(l => LeadsOn(car, l)).ToList();
        if (targets.Count == 0)
            return 0;
        int changes = targets.Min(t => Math.Abs(t.Id.Index - lane.Id.Index));
        return Math.Clamp(1 - (lane.Length - distance) / changes / car.Params.UrgencyDistance, 0, 1);
    }

    /// <summary>The remembered limit as this driver sees it (faster or slower, swinging if drunk, never above the car's
    /// top speed), lowered ahead of turns and bends so the car brakes into them gently. Brake: the deceleration that
    /// still meets every cap in time (IDM alone brakes too gently above v0).</summary>
    (float Speed, CarActivity Why, float Brake) DesiredSpeed(Car car)
    {
        DriverParams p = car.Params;
        float swing = 1 + p.SpeedSwing * MathF.Sin(2 * MathF.PI * (float)(SimTimeSeconds / SwingPeriodSeconds) + car.Phase);
        (float v0, CarActivity why, float brake) = (MathF.Min(car.RememberedLimit * p.SpeedFactor * swing, car.Specs.TopSpeed), CarActivity.Driving, 0f);
        void Cap(float cap, float distance, CarActivity reason)
        {
            float allowed = MathF.Sqrt(cap * cap + 2 * p.ComfortableBraking * MathF.Max(0, distance));
            if (allowed < v0)
                (v0, why) = (allowed, reason);
            brake = MathF.Max(brake, (car.Speed * car.Speed - cap * cap) / (2 * MathF.Max(distance, 1)));
        }
        float ahead = -car.Distance;
        for (int k = car.RouteIndex; k < car.Route.Count && ahead < LookAhead; ahead += car.Route[k++].Length)
            if (car.Route[k] is Connector c)
                Cap(c.MaxSpeed * p.CornerSpeed, ahead, CarActivity.SlowingForTurn);
            else
                foreach (var (at, cap) in ((Lane)car.Route[k]).CurveCaps)
                    if (ahead + at > -car.Length && ahead + at < LookAhead) // still under the car counts too
                        Cap(cap * p.CornerSpeed, ahead + at, CarActivity.SlowingForCurve);
        return (v0, why, brake);
    }

    /// <summary>The connector the car is on or drives next.</summary>
    static Connector? NextConnector(Car car) => car.Segment as Connector ?? (car.RouteIndex + 1 < car.Route.Count ? car.Route[car.RouteIndex + 1] as Connector : null);

    static float DecisionDistance(Car car) => MathF.Max(car.Speed * car.Speed / (2 * car.Params.ComfortableBraking) + DecisionMargin, MinDecisionDistance);

    /// <summary>True when the car's lane ends without leading on along its route (it needs a lane change).</summary>
    static bool LaneEndsShort(Car car) => car.RouteIndex == car.Route.Count - 1 && car.LinkIndex < car.Links.Count - 1;

    /// <summary>The lane leads on along the route to the destination, or to a lane the car can change lanes in: a lane
    /// too short to hold it (the link between the halves of a divided road) doesn't count.</summary>
    bool LeadsOn(Car car, Lane lane)
    {
        if (car.LinkIndex >= car.Links.Count - 1)
            return true;
        var path = Lanes.Path(lane, car.Links, car.LinkIndex);
        return path.Count > 1 && (path.Count > 3 || car.LinkIndex + 1 == car.Links.Count - 1 || !TooShort(car, (Lane)path[^1]));
    }

    static bool TooShort(Car car, Lane lane) => lane.Length < car.Length + car.Params.MinGap;

    /// <summary>Missed turn: at the decision point, still in a lane that doesn't lead on along the route but does lead
    /// somewhere. The car carries on and re-routes from where its lane goes (past a too-short lane: from where that goes).</summary>
    void GiveUpMissedTurn(Car car)
    {
        if (car.Segment is not Lane lane || LeadsOn(car, lane) || lane.Length - car.Distance > DecisionDistance(car))
            return;
        var last = (Lane)car.Route[^1];
        TurnOnto(car, lane, Lanes.From(last.Id).Select(c => c.To.Link).Distinct().ToList(), last == lane ? [] : [last.Link]); // none: a lane that ends, wait for a gap instead (StopLine)
    }

    /// <summary>Re-routes the car through the nearest of the given next links (to its destination, or else to any
    /// destination). False if none leads anywhere.</summary>
    bool TurnOnto(Car car, Lane lane, List<LinkId> exits, List<LinkId>? via = null)
    {
        var best = exits.Select(link => RouteTo(link, car.Destination)).Where(r => r is not null)
            .MinBy(r => Router.Length(Lanes, r!));
        if (best is null)
        {
            if (exits.Select(link => PickDestination(link, car.Origin)).FirstOrDefault(p => p is not null) is not var (destination, links))
                return false;
            (car.Destination, best) = (destination, links);
        }
        (car.Links, car.LinkIndex) = ([lane.Link, .. via ?? [], .. best], 0);
        (car.Route, car.RouteIndex) = (Lanes.Path(lane, car.Links, 0), 0);
        return true;
    }

    /// <summary>Zipper: the gap to a merger this car is letting in, or null (and then it lets no one in). A car committed
    /// to the junction ahead lets no one in: the merger would be stuck in front of it while it holds the junction.</summary>
    (float Gap, float Speed)? LetInGap(Car car)
    {
        if (car.LetIn is not Car merger)
            return null;
        if (car.Reserved is null && cars.Contains(merger) && merger.Segment is Lane from && car.Segment is Lane lane && lane.Link == from.Link
            && Math.Abs(lane.Id.Index - from.Id.Index) == 1 && LaneEndsShort(merger) && lane.Covers(from.Along(merger.Distance)))
        {
            float gap = lane.FromAlong(from.Along(merger.Distance)) - merger.Length - car.Distance;
            if (gap >= 0)
                return (gap, merger.Speed);
        }
        (car.LetIn, car.LastLetIn) = (null, SimTimeSeconds);
        return null;
    }

    /// <summary>Distance to a line the car must wait at (its exit isn't ready, a sign or a junction rule says wait), or null.</summary>
    float? StopLine(Car car)
    {
        if (car.Segment is Connector box)
        {
            car.YellowChoice = null;
            return BoxWait(car, box);
        }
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
        if (car.Route[car.RouteIndex + 1] is not Connector next || !(next.AtIntersection || next.Merging || next.Sign != JunctionSign.None || next.Phase is not null))
            return null;
        bool holds = Holds(car, next);
        if (holds && (next.Phase is null || car.Reserved != next)) // (or it is driving two junctions in one go)
            return null;
        // Only the first car in the lane decides at a junction; the ones behind just follow it. At a yellow or red that's
        // the first one not yet on its way in: it must see the light while it can still stop.
        bool closing = LightOf(next) is SignalLight.Yellow or SignalLight.Red;
        if (closing ? CarsOn(lane).SkipWhile(c => c != car).Skip(1).Any(c => c.Reserved?.From != lane.Id) : CarsOn(lane)[^1] != car)
        {
            if (holds)
                car.Reserved = null; // the car ahead stopped for the light after all
            car.YellowChoice = null;
            return null;
        }
        DriverParams p = car.Params;
        if (next.Phase is int phase && LightStop(car, next, signals[next.NodeId], phase, toEnd) is CarActivity atLight)
        {
            if (holds)
                (car.Reserved, car.WaitInBoxAt) = (null, null); // it was on its way in when the light changed
            if (toEnd <= DecisionDistance(car))
                car.Doing = atLight;
            return toEnd;
        }
        if (car.YellowChoice == YellowChoice.Go)
            car.Doing = LightOf(next) == SignalLight.Red ? CarActivity.RunningARed : CarActivity.GoingOnYellow;
        if (holds)
            return null;
        bool stopSign = next.Sign == JunctionSign.Stop;
        if (stopSign && !car.StopDone)
        {
            if (toEnd > StopZone || car.Speed > p.StopSpeed)
            {
                if (toEnd <= DecisionDistance(car))
                    car.Doing = CarActivity.StoppingAtSign;
                return toEnd;
            }
            (car.StopDone, car.WaitingSince) = (true, SimTimeSeconds); // stopped: it has arrived (all-way order)
        }
        if (toEnd > DecisionDistance(car))
            return null;
        var onward = Onward(car, next);
        // shortcut: two lights around a link too short to hold a car aren't timed together, so cars go by the first one; revisit with coordination (v2).
        // A car waiting in the box blocks its whole lane.
        if ((cars.Any(o => o.WaitInBoxAt is not null && o.Reserved?.From == lane.Id) ? CarActivity.Yielding
            : MustWait(car, next, toEnd) ?? (onward is null ? null : MustWait(car, onward, toEnd + next.Length + Lanes.Lanes[next.To].Length))) is CarActivity why)
        {
            bool light = next.Phase is not null;
            // Waiting for an oncoming gap to turn left: at a light the driver pulls into the box to wait, elsewhere only
            // an inconsiderate one may.
            if (why == CarActivity.WaitingForGap && next.Turn == Turn.Left && !stopSign && (light || !car.PullInRolled))
            {
                car.PullInRolled = true;
                if ((light || Chance(car, Trait.Inconsideration, 1)) && MustWait(car, next, toEnd, ignoreOncoming: true) is null && BoxSpot(next) is float spot)
                {
                    Commit(car, next);
                    car.WaitInBoxAt = spot;
                    return null;
                }
            }
            // No room on the far side of a light: an inconsiderate driver may enter anyway and block the box.
            if (light && why == CarActivity.WaitingForRoom && !car.BlockBoxRolled)
            {
                car.BlockBoxRolled = true;
                if (Chance(car, Trait.Inconsideration, 1))
                {
                    Commit(car, next);
                    return null;
                }
            }
            if (LightOf(next) == SignalLight.Red)
                car.YellowChoice = YellowChoice.Stop; // it was going to run the light, but can't get in
            (car.Doing, car.ClearSince) = (why, null);
            if (why != CarActivity.WavingOut)
                car.WaitingSince ??= SimTimeSeconds;
            return toEnd;
        }
        // A car that had to wait goes only once the way has been clear for its hesitation time; at a stop sign that's
        // its stop pause (none when rolling the stop).
        float hesitation = !stopSign ? p.Hesitation : p.StopSpeed >= RollingStopSpeed ? 0 : p.StopPause;
        if (car.WaitingSince is not null && SimTimeSeconds - (car.ClearSince ??= SimTimeSeconds) < hesitation)
        {
            car.Doing = stopSign ? CarActivity.StoppingAtSign : CarActivity.Hesitating;
            return toEnd;
        }
        Commit(car, next);
        return null;
    }

    /// <summary>What the car does at a yellow or red it stops for, or on a green it hasn't started up for yet; null when
    /// the light lets it go on (MILESTONE_7A sections 4.4 and 4.5).</summary>
    CarActivity? LightStop(Car car, Connector next, SignalController signal, int phase, float toLine)
    {
        double now = SimTimeSeconds;
        bool looking = now >= car.BlankUntil;
        SignalLight light = signal.LightOf(phase);
        if (light == SignalLight.Green)
        {
            car.YellowChoice = null;
            if (!car.StoppedForLight)
                return null;
            if (!looking || now - (car.ClearSince ??= now) < car.Params.StopPause)
                return CarActivity.Hesitating;
            (car.StoppedForLight, car.ClearSince) = (false, null);
            return null;
        }
        if (light == SignalLight.Yellow && car.YellowChoice is null && !car.StoppedForLight && (!looking || signal.Elapsed < car.Params.ReactionTime))
            return null; // hasn't noticed yet
        car.YellowChoice ??= ChooseAtYellow(car, next, toLine, (float)signal.SecondsToRed(phase));
        if (car.YellowChoice == YellowChoice.Go)
            return null;
        // Whatever it was waiting for on green starts afresh on the next one.
        (car.WaitingSince, car.ClearSince, car.BlockBoxRolled) = (null, null, false);
        car.StoppedForLight |= car.Speed < StoppedSpeed;
        return light == SignalLight.Yellow ? CarActivity.StoppingForYellow : car.StoppedForLight ? CarActivity.StoppedAtRed : CarActivity.StoppingAtRed;
    }

    /// <summary>Go if stopping would take harder braking than the driver likes for a yellow and it expects to get there
    /// before the red is older than the driver would run, or if the car can't stop at all.</summary>
    YellowChoice ChooseAtYellow(Car car, Connector next, float toLine, float toRed)
    {
        DriverParams p = car.Params;
        float misjudged = p.GapError > 0 ? 0.75f * p.GapError * (2 * driverRandom.NextSingle() - 1) : 0;
        float braking = car.Speed * car.Speed / (2 * MathF.Max(toLine * (1 + misjudged), 0.1f));
        float lineSpeed = MathF.Min(car.Speed, next.MaxSpeed * p.CornerSpeed); // slower for a turn
        bool inTime = toLine <= (toRed + p.RedRunSeconds) * (car.Speed + lineSpeed) / 2;
        return braking > p.YellowBrake && inTime || braking > p.MaxBraking ? YellowChoice.Go : YellowChoice.Stop;
    }

    /// <summary>Committed: others now see the connector as taken, and this junction's decisions are forgotten.</summary>
    static void Commit(Car car, Connector next) =>
        (car.Reserved, car.WaitingSince, car.ClearSince, car.StopDone, car.GapJudgement, car.PullInRolled, car.WaveRolled, car.BlockBoxRolled, car.StoppedForLight) =
            (next, null, null, false, null, false, false, false, false);

    /// <summary>Where a left turner pulling into the box waits: short of the first oncoming path, or null if too close.</summary>
    float? BoxSpot(Connector next) =>
        Lanes.ConflictsOf(next).Where(o => Lanes.OppositeLeft(next, o)).Select(o => Lanes.MeetAlong(next, o) - BoxWaitMargin)
            .DefaultIfEmpty(0).Min() is var spot and > 1 ? spot : null;

    /// <summary>A left turner waiting in the box: the distance to its waiting spot while the oncoming gap isn't there
    /// or a car is in a conflicting path, else null (and it drives on).</summary>
    float? BoxWait(Car car, Connector box)
    {
        if (car.WaitInBoxAt is not float spot)
            return null;
        float? gap = null;
        foreach (Connector other in Lanes.ConflictsOf(box))
        {
            if (cars.Any(o => o != car && Holds(o, other))
                || Lanes.OppositeLeft(box, other) && SoonestArrival(other, null, gap ??= GapNeeded(car, box)) < gap)
            {
                car.Doing = CarActivity.WaitingForGap;
                return MathF.Max(0, spot - car.Distance);
            }
        }
        (car.WaitInBoxAt, car.GapJudgement) = (null, null);
        return null;
    }

    bool SinkReady(int nodeId) =>
        ends.TryGetValue(nodeId, out EndState? e) && SimTimeSeconds >= e.NextExit && Network.Nodes[nodeId].End is { SinkPerMinute: > 0 };

    /// <summary>Signs give each connector a rank: no sign above yield above stop.</summary>
    static int Rank(Connector c) => -(int)c.Sign;

    /// <summary>
    /// The junction rules (MILESTONE_6 section 4.2): why the car must wait, or null to go. Nobody drives into a car
    /// already in the junction; lower ranks give way to higher ones by gap acceptance, and so does a left turn to
    /// oncoming traffic (except between stop signs); equal ranks take turns first come, first served (MILESTONE_3).
    /// ignoreOncoming leaves out the oncoming traffic of a left turn (to see if it could pull into the box).
    /// </summary>
    CarActivity? MustWait(Car car, Connector next, float toLine, bool ignoreOncoming = false)
    {
        double now = SimTimeSeconds;
        float arriving = toLine / MathF.Max(car.Speed, MinEstimateSpeed);
        double arrived = car.WaitingSince ?? now + arriving;
        if (car.WavingOut is Car waved)
        {
            if (waved.Reserved is null && cars.Contains(waved) && now - car.WaveSince < WaveSeconds)
                return CarActivity.WavingOut;
            car.WavingOut = null; // it went (and is now in the junction), or the wave lapsed
        }
        float? gap = null, through = null;
        foreach (Connector other in Lanes.ConflictsOf(next))
        {
            bool stops = next.Sign == JunctionSign.Stop && other.Sign == JunctionSign.Stop; // all-way: no gap acceptance
            bool oncoming = !stops && Lanes.OppositeLeft(next, other);
            if (ignoreOncoming && oncoming)
                continue;
            // Nobody drives into a car already in (or committed to) the junction, unless one of them will be through
            // well before the other gets there. A left turner waiting in the box blocks every path but the oncoming
            // ones it waits for.
            if (cars.Any(o => o != car && Holds(o, other) && (o.WaitInBoxAt is null
                    ? ClearTime(o, other) + car.Params.ClearMargin > arriving && Arriving(o, other) < arriving + (through ??= ClearTime(car, next)) + car.Params.ClearMargin
                    : !Lanes.OppositeLeft(other, next))))
                return oncoming && next.Phase is not null ? CarActivity.WaitingForGap : CarActivity.Yielding; // a left turner at a light waits for it in the box
            // Another phase of the light: its cars face red, except one that is about to run it.
            if (other.Phase != next.Phase)
            {
                if (car.YellowChoice != YellowChoice.Go && CarsOn(Lanes.Lanes[other.From]).Any(o => o.YellowChoice == YellowChoice.Go))
                    return CarActivity.Yielding;
                continue;
            }
            int rank = Rank(next), theirs = Rank(other);
            if (theirs < rank || theirs == rank && !stops && Lanes.OppositeLeft(other, next))
                continue; // they give way to this car
            if (theirs > rank || oncoming)
            {
                if (theirs > rank && WavedOut(car, other))
                    continue;
                if (SoonestArrival(other, theirs > rank ? next : null, gap ??= GapNeeded(car, next)) < gap)
                    return CarActivity.WaitingForGap;
                continue;
            }
            // Only the first car in that lane can get there before this one; the cars queued behind it can't.
            if (CarsOn(Lanes.Lanes[other.From]).LastOrDefault() is Car o && o.RouteIndex + 1 < o.Route.Count && o.Route[o.RouteIndex + 1] == other)
            {
                if (NoRoom(o, other))
                    continue; // it can't go anyway, so don't wait for it
                // Deadlock breaker: after a while, the boldest goes (ties to the longest waiter, then the lower car id).
                if (o.WaitingSince is double theirWait && car.WaitingSince is double mine && now - mine > car.Params.DeadlockWait
                    && (car.EffectiveAggression, -mine, -car.Id).CompareTo((o.EffectiveAggression, -theirWait, -o.Id)) > 0)
                    continue;
                // First come, first served: when they reach (or reached) their stop line, or at a stop sign when they
                // completed their stop. Priority (yield to the right, left turns yield to oncoming) only decides
                // arrivals within SameTimeSeconds of each other.
                double theirArrival = o.WaitingSince ?? now + (o.Segment.Length - o.Distance) / MathF.Max(o.Speed, MinEstimateSpeed);
                bool wait = Lanes.Who(next, other) switch
                {
                    Priority.Second => theirArrival < arrived + car.Params.SameTimeSeconds,
                    Priority.First => !next.Merging && theirArrival < arrived - car.Params.SameTimeSeconds, // the main road never yields to a ramp
                    _ => theirArrival < arrived || theirArrival == arrived && o.Id < car.Id,
                };
                if (wait)
                    return CarActivity.Yielding;
            }
        }
        return NoRoom(car, next) ? CarActivity.WaitingForRoom : null;
    }

    /// <summary>Seconds until a car committed to a connector reaches its start (0 once on it), at its present speed.</summary>
    static float Arriving(Car o, Connector connector)
    {
        int at = IndexOf(o.Route, connector);
        float distance = -o.Distance;
        for (int k = o.RouteIndex; k < at; k++)
            distance += o.Route[k].Length;
        return MathF.Max(0, distance) / MathF.Max(o.Speed, MinEstimateSpeed);
    }

    /// <summary>Seconds until a car in (or committed to) a connector has its rear out of it, speeding up as hard as it can.</summary>
    static float ClearTime(Car o, Connector connector)
    {
        int at = IndexOf(o.Route, connector);
        float remaining = o.Length - o.Distance;
        for (int k = o.RouteIndex; k <= at; k++)
            remaining += o.Route[k].Length;
        if (remaining <= 0)
            return 0;
        // Speeding up at most to the connector's speed (or its desired speed), then holding it.
        float a = o.Params.MaxAcceleration, v = o.Speed, top = MathF.Max(v, MathF.Min(connector.MaxSpeed * o.Params.CornerSpeed, o.DesiredSpeed));
        float speedUp = (top - v) / a, speedUpDistance = (v + top) / 2 * speedUp;
        return remaining <= speedUpDistance ? (MathF.Sqrt(v * v + 2 * a * remaining) - v) / a : speedUp + (remaining - speedUpDistance) / top;
    }

    /// <summary>Waving out (MILESTONE_6_B): the front car of a main-road lane, crawling near its line and not yet
    /// committed, may wave out a side-road car that has waited a while, by its let-in chance, asked once per junction. It then holds
    /// at its line (MustWait) until the side car has gone, without counting as waiting.</summary>
    bool WavedOut(Car car, Connector other)
    {
        if (SimTimeSeconds - (car.WaitingSince ?? SimTimeSeconds) < WaveAfterSeconds || CarsOn(Lanes.Lanes[other.From]).LastOrDefault() is not Car o || o.Reserved is not null
            || o.RouteIndex + 1 >= o.Route.Count || o.Route[o.RouteIndex + 1] != other || o.Speed > WaveSpeed || o.Segment.Length - o.Distance > WaveDistance)
            return false;
        if (!o.WaveRolled)
        {
            o.WaveRolled = true;
            if (driverRandom.NextSingle() < o.Params.LetInChance)
                (o.WavingOut, o.WaveSince) = (car, SimTimeSeconds);
        }
        return o.WavingOut == car;
    }

    /// <summary>Gap acceptance (MILESTONE_6 section 4.3): the gap this driver needs for this movement, rolled
    /// misjudgment included, less the time it has already hesitated since the way looked clear.</summary>
    float GapNeeded(Car car, Connector next)
    {
        float baseGap = next.Sign == JunctionSign.None ? LeftAcrossGap
            : next.Merging || next.Turn == Turn.Right ? RightGap
            : next.Turn == Turn.Straight ? StraightGap : LeftGap;
        car.GapJudgement ??= car.Params.GapError * (2 * driverRandom.NextSingle() - 1);
        float hesitated = car.ClearSince is double since ? (float)(SimTimeSeconds - since) : 0;
        // Barging (MILESTONE_6_B): at a sign, a frustrated rule breaker takes a smaller gap than it should.
        float barging = next.Sign == JunctionSign.None ? 0 : 0.5f * car.Traits[Trait.RuleBreaking] / 100 * car.Frustration;
        return baseGap * car.Params.GapFactor * (1 + car.GapJudgement.Value) * (1 - barging) - hesitated;
    }

    /// <summary>
    /// The soonest arrival (seconds) at a connector's line of any car whose route goes through it: looking upstream
    /// through lanes, joints and intersections as far as a car at the top speed limit covers in `horizon` seconds.
    /// Cars waiting at a line upstream don't count: they reserve before they go, and that protects the crossing car.
    /// For a car at a sign (`mine` given), the car waiting at the front of the conflicting lane does count (it goes the
    /// moment its way clears), so a queue at a yield sign can't pour out behind the first car that forced its way in;
    /// unless it waits for room in a lane other than `mine`'s: it can't go anyway. When the front car doesn't count,
    /// nothing behind it does either. Between equal ranks (a left turn and oncoming traffic) waiting cars never count,
    /// or three cars each waiting on the next could lock an uncontrolled junction. At a light, once the first car stops
    /// for the yellow or the light is red, only cars that decided to go count.
    /// </summary>
    float SoonestArrival(Connector other, Connector? mine, float horizon)
    {
        float reach = horizon * GapLookSpeed, soonest = float.PositiveInfinity;
        Lane first = Lanes.Lanes[other.From];
        Car? front = CarsOn(first).LastOrDefault();
        if (front is { WaitingSince: not null } && (mine is null || front.Doing == CarActivity.WaitingForRoom && other.To != mine.To))
            return soonest;
        SignalLight? light = LightOf(other);
        bool closed = light == SignalLight.Red || light == SignalLight.Yellow && CarsOn(first).Any(o => o.YellowChoice == YellowChoice.Stop);
        var queue = new Queue<(Segment Segment, float ToLine)>([(first, first.Length)]); // ToLine: segment start to the line
        var seen = new HashSet<Segment>();
        while (queue.TryDequeue(out var item))
        {
            var (segment, toLine) = item;
            if (!seen.Add(segment))
                continue;
            foreach (Car o in CarsOn(segment))
                if ((o.WaitingSince is null || o == front) && (!closed || o.YellowChoice == YellowChoice.Go) && IndexOf(o.Route, other) > o.RouteIndex)
                    soonest = MathF.Min(soonest, (toLine - o.Distance) / MathF.Max(o.Speed, MinEstimateSpeed));
            if (toLine >= reach)
                continue;
            if (segment is Lane lane)
                foreach (Connector c in Lanes.Into(lane.Id))
                    queue.Enqueue((c, toLine + c.Length));
            else if (Lanes.Lanes[((Connector)segment).From] is var before)
                queue.Enqueue((before, toLine + before.Length));
        }
        return soonest;
    }

    /// <summary>Don't block the box: true when the whole car wouldn't fit on the connector's exit lane (counting how far
    /// the last car out will have moved on by the time this one gets to the line).</summary>
    bool NoRoom(Car car, Connector next)
    {
        if (Onward(car, next) is Connector on)
            return NoRoom(car, on);
        Lane exit = Lanes.Lanes[next.To];
        float arriving = (car.Segment is Lane lane ? lane.Length - car.Distance : 0) / MathF.Max(car.Speed, MinEstimateSpeed);
        float room = CarsOn(exit).FirstOrDefault() is Car lastOut ? lastOut.Distance - lastOut.Length + lastOut.Speed * arriving : exit.Length;
        room -= cars.Where(o => o != car && o.Segment != exit && (o.Reserved is Connector r && (r.To == next.To || Onward(o, r)?.To == next.To) || o.Segment is Connector c && c.To == next.To)).Sum(o => o.Length + o.Params.MinGap);
        return room < car.Length + car.Params.MinGap;
    }

    /// <summary>The connector a car goes straight on into when next's exit lane can't hold it (the link between the
    /// two halves of a divided road): the two count as one junction, decided, reserved and driven in one go.</summary>
    Connector? Onward(Car car, Connector next)
    {
        int at = IndexOf(car.Route, next);
        return at >= 0 && at + 2 < car.Route.Count && car.Route[at + 2] is Connector on
            && TooShort(car, Lanes.Lanes[next.To]) ? on : null;
    }

    /// <summary>The car is in, or committed to, this connector.</summary>
    bool Holds(Car o, Connector c) => o.Segment == c || o.Reserved is Connector r && (r == c || Onward(o, r) == c);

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
                    return (ahead + o.Distance - o.Length, o.Speed);
            // At a merge, a car on another connector into the same lane that is nearer its end is ahead too.
            if (segment is Connector c)
            {
                float left = c.Length - Math.Max(0, -ahead);
                var merger = Lanes.ConflictsOf(c).Where(x => x.To == c.To).SelectMany(x => CarsOn(x).Select(o => (Car: o, Left: x.Length - o.Distance)))
                    .Where(m => m.Left < left || m.Left == left && m.Car.Id < car.Id).OrderBy(m => m.Left).FirstOrDefault();
                if (merger.Car is not null)
                    return (ahead + c.Length - merger.Left - merger.Car.Length, merger.Car.Speed);
            }
            // A car that just left this lane on any connector may still have its rear in the lane.
            if (segment is Lane lane)
            {
                Car? rear = Lanes.From(lane.Id).SelectMany(CarsOn).Where(o => o != car && o.Distance < o.Length).MinBy(o => o.Distance);
                if (rear is not null)
                    return (ahead + lane.Length + rear.Distance - rear.Length, rear.Speed);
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
        car.StoppedSeconds = speed < StoppedSpeed ? car.StoppedSeconds + dt : 0;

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
            else if (car.Drift is null && Chance(car, Trait.Inexperience, DriftChance)) // a new road: an inexperienced driver may drift over a line
                car.Drift = ((driverRandom.Next(2) * 2 - 1) * (LaneWidth - car.Width + LaneWidth * driverRandom.NextSingle()) / 2, SimTimeSeconds);
        }
        car.Distance = to;
        car.LateralOffset -= Math.Clamp(car.LateralOffset, -SlideSpeed * dt, SlideSpeed * dt);
        car.Wander = car.Params.Weave * MathF.Sin(2 * MathF.PI * (float)(SimTimeSeconds / WeavePeriodSeconds) + car.Phase);
        if (car.Drift is var (amplitude, since))
        {
            float t = (float)(SimTimeSeconds - since) / DriftSeconds;
            if (t >= 1)
                car.Drift = null;
            else
                car.Wander += amplitude * MathF.Sin(MathF.PI * t);
        }
        car.Wander *= MathF.Min(1, car.Speed / FullWanderSpeed); // a stopped car doesn't swerve

        // Release a reserved connector once the car's rear has left it.
        if (car.Reserved is Connector reserved)
        {
            int at = IndexOf(car.Route, reserved);
            float rearPast = car.Distance; // how far the front is past the reserved connector's end
            for (int k = at + 1; k < car.RouteIndex; k++)
                rearPast += car.Route[k].Length;
            if (at < 0 || at < car.RouteIndex && rearPast >= car.Length)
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

    /// <summary>Signs passed between two distances along a lane. A distracted or drunk driver may miss one.</summary>
    void PassSigns(Car car, Lane lane, float from, float to)
    {
        foreach (var (distance, limit) in lane.Signs)
            if (distance > from && distance <= to)
            {
                car.ActualLimit = limit;
                if (driverRandom.NextSingle() >= car.Params.MissSignChance)
                    car.RememberedLimit = limit;
            }
    }
}
