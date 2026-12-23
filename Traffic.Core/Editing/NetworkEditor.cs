using System.Numerics;

namespace Traffic.Core;

/// <summary>
/// Every change to a RoadNetwork, and the rules it must keep. Each edit runs on a clone, is checked,
/// and only then replaces the real network's contents. Edits return null when done, or the reason they
/// were refused (the network is then untouched). To preview an edit, run it on network.Clone().
/// </summary>
public static class NetworkEditor
{
    public const float MinRoadLengthFeet = 20;
    public const float MinJunctionAngleDegrees = 20;
    public const float MinRoadWidthFeet = 10;
    public const float MaxRoadWidthFeet = 100;

    const float MinRoadLength = MinRoadLengthFeet * Units.MetersPerFoot;
    const float MinJunctionAngle = MinJunctionAngleDegrees * MathF.PI / 180;
    const float AngleTolerance = 1e-4f;      // radians; lets a road clamped to exactly 20° pass
    const float SamePointDistance = 0.01f;   // meters; crossings this close to a shared Node are the Node itself

    sealed class Refused(string reason) : InvalidOperationException(reason);

    /// <summary>Adds a straight road of the given type with its defaults, splitting roads at its anchors and
    /// wherever it crosses one.</summary>
    public static string? AddRoad(RoadNetwork network, RoadAnchor from, RoadAnchor to, out int endNode, RoadType type = RoadType.SingleLane)
    {
        int end = 0;
        string? refusal = Apply(network, trial =>
        {
            var (start, finish) = ResolveAnchors(trial, from, to);
            end = finish;
            return AddChain(trial, start, finish, type);
        });
        endNode = end;
        return refusal;
    }

    /// <summary>
    /// A divided road: two 2-lane one-way roads in one edit, the right one driving rightFrom → rightTo and the left
    /// one leftTo → leftFrom (back the other way). Each road snaps, splits and crosses on its own. The view works out
    /// the anchors with DividedRoad.Offsets. The out values are the Nodes at rightTo and leftTo, for the next click.
    /// </summary>
    public static string? AddDividedRoad(RoadNetwork network, RoadAnchor rightFrom, RoadAnchor rightTo, RoadAnchor leftFrom, RoadAnchor leftTo,
        out int rightEnd, out int leftEnd)
    {
        (int Right, int Left) ends = default;
        string? refusal = Apply(network, trial =>
        {
            // Turn every anchor into a point first: making the right road can split a road a left anchor is on.
            var points = new[] { rightFrom, rightTo, leftTo, leftFrom }.Select(a => (Anchor: a, Point: PointOf(trial, a))).ToArray();
            var right = ResolveAnchors(trial, points[0].Anchor, points[1].Anchor);
            var touched = AddChain(trial, right.Start, right.End, RoadType.OneWay);
            int leftStart = ResolveAt(trial, points[2].Anchor, points[2].Point), leftFinish = ResolveAt(trial, points[3].Anchor, points[3].Point);
            ends = (right.End, leftStart);
            return [.. touched, .. AddChain(trial, leftStart, leftFinish, RoadType.OneWay)];
        });
        (rightEnd, leftEnd) = ends;
        return refusal;
    }

    /// <summary>A road joining an all-way stop at either end gets a stop sign there too, so it stays all-way.</summary>
    static List<int> AddChain(RoadNetwork trial, int start, int finish, RoadType type)
    {
        var allWay = new[] { start, finish }.Where(trial.IsAllWayStop).ToList();
        List<int> chain = [start, .. SplitCrossings(trial, start, finish), finish];
        for (int i = 1; i < chain.Count; i++)
        {
            Vector2 a = trial.Nodes[chain[i - 1]].Position, b = trial.Nodes[chain[i]].Position;
            Road road = trial.AddRoad(chain[i - 1], chain[i], (a + b) / 2, type, RoadTypes.DefaultWidth(type));
            foreach (int node in allWay.Where(n => n == road.NodeA || n == road.NodeB))
                road.SetSignInto(node, JunctionSign.Stop); // Normalize drops it if a one-way road leaves there
        }
        return chain;
    }

    static Vector2 PointOf(RoadNetwork net, RoadAnchor anchor) => anchor switch
    {
        RoadAnchor.AtNode a => GetNode(net, a.NodeId).Position,
        RoadAnchor.OnRoad r => net.CurveOf(GetRoad(net, r.RoadId).Id).PointAt(r.T),
        RoadAnchor.Free f => f.Position,
        _ => throw new ArgumentOutOfRangeException(nameof(anchor)),
    };

    /// <summary>Like Resolve, but an anchor on a road that has since been split finds the piece now at its point.</summary>
    static int ResolveAt(RoadNetwork net, RoadAnchor anchor, Vector2 point)
    {
        if (anchor is not RoadAnchor.OnRoad || net.Roads.ContainsKey(((RoadAnchor.OnRoad)anchor).RoadId))
            return Resolve(net, anchor);
        if (net.Nodes.Values.FirstOrDefault(n => Vector2.Distance(n.Position, point) < SamePointDistance) is Node node)
            return node.Id;
        var (road, t) = net.Roads.Keys.Select(id => (Id: id, Hit: net.CurveOf(id).Closest(point))).MinBy(x => x.Hit.Distance) is var best
            ? (best.Id, best.Hit.T) : default;
        return Split(net, road, t).Node;
    }

    /// <summary>Moves a Node; each attached road's Curve point moves half as far, so straight roads stay straight.</summary>
    public static string? MoveNode(RoadNetwork network, int nodeId, Vector2 position) => Apply(network, trial =>
    {
        Node node = GetNode(trial, nodeId);
        Vector2 delta = position - node.Position;
        node.Position = position;
        foreach (int roadId in trial.RoadsAt(nodeId))
            trial.Roads[roadId].CurvePoint += delta / 2;
        return [nodeId, .. trial.RoadsAt(nodeId).Select(id => trial.Roads[id].OtherEnd(nodeId))];
    });

    public static string? MoveCurvePoint(RoadNetwork network, int roadId, Vector2 position) => Apply(network, trial =>
    {
        Road road = GetRoad(trial, roadId);
        road.CurvePoint = position;
        return [road.NodeA, road.NodeB];
    });

    public static string? StraightenRoad(RoadNetwork network, int roadId) => Apply(network, trial =>
    {
        Road road = GetRoad(trial, roadId);
        road.CurvePoint = (trial.Nodes[road.NodeA].Position + trial.Nodes[road.NodeB].Position) / 2;
        return [road.NodeA, road.NodeB];
    });

    public static string? SplitRoad(RoadNetwork network, int roadId, float t, out int newNode)
    {
        int created = 0;
        string? refusal = Apply(network, trial =>
        {
            Road road = GetRoad(trial, roadId);
            created = Split(trial, roadId, t).Node;
            return [created, road.NodeA, road.NodeB];
        });
        newNode = created;
        return refusal;
    }

    public static string? SetRoadWidth(RoadNetwork network, int roadId, float width) => Apply(network, trial =>
    {
        if (!(width >= MinRoadWidthFeet * Units.MetersPerFoot && width <= MaxRoadWidthFeet * Units.MetersPerFoot))
            throw new Refused($"Width must be {MinRoadWidthFeet}–{MaxRoadWidthFeet} ft");
        GetRoad(trial, roadId).Width = width;
        return [];
    });

    /// <summary>Switches type; the width (and a one-way road's lane count) go back to the new type's defaults.
    /// Signs for a direction the road no longer has, and pockets it can't have, go.</summary>
    public static string? SetRoadType(RoadNetwork network, int roadId, RoadType type) => Apply(network, trial =>
    {
        Road road = GetRoad(trial, roadId);
        if (road.Type == type)
            return [];
        (road.Type, road.OneWayLanes, road.Width) = (type, RoadTypes.DefaultOneWayLanes, RoadTypes.DefaultWidth(type));
        return [road.NodeA, road.NodeB];
    });

    /// <summary>One-way roads: 1–4 lanes. The width goes back to 12 ft per lane + 2 ft.</summary>
    public static string? SetLaneCount(RoadNetwork network, int roadId, int lanes) => Apply(network, trial =>
    {
        Road road = GetRoad(trial, roadId);
        if (road.Type != RoadType.OneWay)
            throw new Refused("Only one-way roads have a lane count");
        if (lanes is < 1 or > RoadTypes.MaxOneWayLanes)
            throw new Refused($"One-way roads have 1–{RoadTypes.MaxOneWayLanes} lanes");
        (road.OneWayLanes, road.Width) = (lanes, RoadTypes.DefaultWidth(RoadType.OneWay, lanes));
        return [];
    });

    /// <summary>One-way roads: drive the other way. Same id and shape; pockets swap ends; speed signs keep their spot
    /// and keep applying to the road's traffic; a stop or yield sign moves to the end it now drives into.</summary>
    public static string? ReverseRoad(RoadNetwork network, int roadId) => Apply(network, trial =>
    {
        Road road = GetRoad(trial, roadId);
        if (road.Type != RoadType.OneWay)
            throw new Refused("Only one-way roads can be reversed");
        (road.NodeA, road.NodeB, road.PocketsAtA, road.PocketsAtB) = (road.NodeB, road.NodeA, road.PocketsAtB, road.PocketsAtA);
        foreach (SpeedSign sign in trial.Signs.Values.Where(s => s.RoadId == roadId).ToList())
            trial.SetSign(sign with { T = 1 - sign.T });
        return [road.NodeA, road.NodeB];
    });

    public static string? SetBulbDiameter(RoadNetwork network, int roadId, float diameter) => Apply(network, trial =>
    {
        Road road = GetRoad(trial, roadId);
        if (road.Type != RoadType.CulDeSac)
            throw new Refused("Only cul-de-sacs have a bulb");
        if (!InFeet(diameter, RoadTypes.MinBulbFeet, RoadTypes.MaxBulbFeet))
            throw new Refused($"Bulb must be {RoadTypes.MinBulbFeet}–{RoadTypes.MaxBulbFeet} ft");
        road.BulbDiameter = diameter;
        return [];
    });

    /// <summary>Turn pockets on the approach into one end of the road; that end must be an intersection.</summary>
    public static string? SetPockets(RoadNetwork network, int roadId, int nodeId, Pockets pockets) => Apply(network, trial =>
    {
        Road road = GetRoad(trial, roadId);
        if (nodeId != road.NodeA && nodeId != road.NodeB)
            throw new Refused("That Node isn't an end of this road");
        if (pockets != Pockets.None && trial.KindOf(nodeId) != NodeKind.Intersection)
            throw new Refused("Pockets only go on the approach to an intersection");
        if (!RoadTypes.CanHave(road.Type, pockets))
            throw new Refused("Left pockets only go on one-way roads");
        if (nodeId == road.NodeA)
            road.PocketsAtA = pockets;
        else
            road.PocketsAtB = pockets;
        return [];
    });

    public static string? SetPocketLength(RoadNetwork network, int roadId, float length) => Apply(network, trial =>
    {
        if (!InFeet(length, RoadTypes.MinPocketFeet, RoadTypes.MaxPocketFeet))
            throw new Refused($"Pockets are {RoadTypes.MinPocketFeet}–{RoadTypes.MaxPocketFeet} ft long");
        GetRoad(trial, roadId).PocketLength = length;
        return [];
    });

    static bool InFeet(float meters, float min, float max) => meters >= min * Units.MetersPerFoot - 1e-4f && meters <= max * Units.MetersPerFoot + 1e-4f;

    /// <summary>Removes the road, and any Node left with no roads.</summary>
    public static string? DeleteRoad(RoadNetwork network, int roadId) => Apply(network, trial =>
    {
        Road road = GetRoad(trial, roadId);
        trial.RemoveRoad(roadId);
        foreach (int nodeId in new[] { road.NodeA, road.NodeB })
            if (trial.RoadsAt(nodeId).Count == 0)
                trial.RemoveNode(nodeId);
        return [];
    });

    /// <summary>Road end: deletes its road. Joint: merges its two roads, keeping the longer one's type and width.
    /// Intersection: refused.</summary>
    public static string? DeleteNode(RoadNetwork network, int nodeId) => Apply(network, trial =>
    {
        GetNode(trial, nodeId);
        var roads = trial.RoadsAt(nodeId).ToArray();
        switch (roads.Length)
        {
            case 0:
                trial.RemoveNode(nodeId);
                return [];
            case 1:
                return DeleteRoad(trial, roads[0]) is { } reason ? throw new Refused(reason) : [];
            case 2:
                return [.. Merge(trial, nodeId, roads[0], roads[1])];
            default:
                throw new Refused("Can't delete an intersection; delete a road instead");
        }
    });

    /// <summary>A stop or yield sign (or None) on the approach of one road into a Node.</summary>
    public static string? SetJunctionSign(RoadNetwork network, int roadId, int nodeId, JunctionSign sign) => Apply(network, trial =>
    {
        Road road = GetRoad(trial, roadId);
        GetNode(trial, nodeId);
        if (nodeId != road.NodeA && nodeId != road.NodeB)
            throw new Refused("That Node isn't an end of this road");
        CheckTakesSigns(trial, nodeId);
        if (!road.DrivesInto(nodeId))
            throw new Refused("That road's traffic doesn't drive into this Node");
        road.SetSignInto(nodeId, sign);
        return [];
    });

    /// <summary>The same sign (or None) on every approach into a Node: All-way stop, Clear signs.</summary>
    public static string? SetAllApproaches(RoadNetwork network, int nodeId, JunctionSign sign) => Apply(network, trial =>
    {
        GetNode(trial, nodeId);
        CheckTakesSigns(trial, nodeId);
        foreach (Road road in trial.ApproachesTo(nodeId))
            road.SetSignInto(nodeId, sign);
        return [];
    });

    /// <summary>Places a traffic light on an intersection, joint or merge (its stop and yield signs go), or removes it.</summary>
    public static string? SetSignal(RoadNetwork network, int nodeId, bool on) => Apply(network, trial =>
    {
        Node node = GetNode(trial, nodeId);
        if (on && !trial.TakesSignal(nodeId))
            throw new Refused("Traffic lights only go on intersections, joints and merges");
        node.Signal = on ? node.Signal ?? new([]) : null; // Normalize gives it default greens and clears the signs
        return [];
    });

    /// <summary>Green seconds of one phase of a traffic light.</summary>
    public static string? SetGreen(RoadNetwork network, int nodeId, int phase, float seconds) => Apply(network, trial =>
    {
        Node node = GetNode(trial, nodeId);
        if (node.Signal is null || phase < 0 || phase >= node.Signal.Greens.Count)
            throw new Refused("That light phase no longer exists");
        if (!SignalSettings.IsValidGreen(seconds))
            throw new Refused($"Greens are {SignalSettings.MinGreen}–{SignalSettings.MaxGreen} s");
        float[] greens = [.. node.Signal.Greens];
        greens[phase] = seconds;
        node.Signal = new(greens);
        return [];
    });

    static void CheckTakesSigns(RoadNetwork net, int nodeId)
    {
        if (net.Nodes[nodeId].Signal is not null)
            throw new Refused("This Node has a traffic light");
        if (!net.TakesJunctionSigns(nodeId))
            throw new Refused("Stop and yield signs only go at intersections, joints and merges");
    }

    public static string? AddSign(RoadNetwork network, int roadId, float t, bool forward, float limit, out int signId)
    {
        int id = 0;
        string? refusal = Apply(network, trial =>
        {
            Road road = GetRoad(trial, roadId);
            CheckLimit(limit);
            forward |= road.Type == RoadType.OneWay; // a one-way road only has traffic going A → B
            id = trial.SetSign(new SpeedSign(0, roadId, Math.Clamp(t, 0, 1), forward, limit)).Id;
            return [];
        });
        signId = id;
        return refusal;
    }

    public static string? SetSignLimit(RoadNetwork network, int signId, float limit) => Apply(network, trial =>
    {
        CheckLimit(limit);
        trial.SetSign(GetSign(trial, signId) with { Limit = limit });
        return [];
    });

    /// <summary>Makes the sign apply to the other direction of travel.</summary>
    public static string? FlipSign(RoadNetwork network, int signId) => Apply(network, trial =>
    {
        SpeedSign sign = GetSign(trial, signId);
        if (trial.Roads[sign.RoadId].Type == RoadType.OneWay)
            throw new Refused("A one-way road only has one direction");
        trial.SetSign(sign with { Forward = !sign.Forward });
        return [];
    });

    public static string? DeleteSign(RoadNetwork network, int signId) => Apply(network, trial =>
    {
        GetSign(trial, signId);
        trial.RemoveSign(signId);
        return [];
    });

    /// <summary>Generator and sink rates (cars per minute) and default speed limit (m/s) of a road end.</summary>
    public static string? SetRoadEnd(RoadNetwork network, int nodeId, RoadEnd end) => Apply(network, trial =>
    {
        Node node = GetNode(trial, nodeId);
        if (trial.KindOf(nodeId) != NodeKind.RoadEnd)
            throw new Refused("Only road ends have rates and a default limit");
        if (end.Problem() is { } problem)
            throw new Refused(problem);
        node.End = end;
        return [];
    });

    /// <summary>
    /// For drawing: if a road from `from` to `target` would leave less than 20° from a road already there,
    /// swings target round `from` (same distance) to exactly 20° on the side it was on. Returns null if no
    /// direction fits (roads there packed under 40° apart).
    /// </summary>
    public static Vector2? ClampToMinAngle(RoadNetwork network, RoadAnchor from, Vector2 target)
    {
        Vector2 origin;
        List<Vector2> directions;
        switch (from)
        {
            case RoadAnchor.AtNode(int nodeId) when network.Nodes.TryGetValue(nodeId, out Node? node):
                origin = node.Position;
                directions = [.. network.RoadsAt(nodeId).Select(id => network.DirectionFrom(id, nodeId))];
                break;
            case RoadAnchor.OnRoad(int roadId, float t) when network.Roads.ContainsKey(roadId):
                RoadCurve curve = network.CurveOf(roadId);
                origin = curve.PointAt(t);
                directions = [curve.DirectionAt(t), -curve.DirectionAt(t)];
                break;
            default:
                return target;
        }

        Vector2 offset = target - origin;
        float distance = offset.Length();
        if (distance < SamePointDistance)
            return target;
        var roadAngles = directions.Select(d => MathF.Atan2(d.Y, d.X)).ToList();
        bool Fits(float angle) => roadAngles.All(r => AngleDifference(angle, r) >= MinJunctionAngle - AngleTolerance);

        float wanted = MathF.Atan2(offset.Y, offset.X);
        if (Fits(wanted))
            return target;
        foreach (float candidate in roadAngles.SelectMany(r => new[] { r + MinJunctionAngle, r - MinJunctionAngle })
                     .OrderBy(c => AngleDifference(c, wanted)))
            if (Fits(candidate))
                return origin + distance * new Vector2(MathF.Cos(candidate), MathF.Sin(candidate));
        return null;
    }

    /// <summary>For drawing: moves a free end out along the cursor's direction so the road is at least 20 ft long.</summary>
    public static Vector2 StretchToMinLength(Vector2 origin, Vector2 target)
    {
        const float StretchMargin = 0.01f; // meters; keeps the stretched road clear of the limit despite rounding
        Vector2 offset = target - origin;
        if (offset.Length() >= MinRoadLength)
            return target;
        Vector2 direction = offset.LengthSquared() > 0 ? Vector2.Normalize(offset) : Vector2.UnitX;
        return origin + (MinRoadLength + StretchMargin) * direction;
    }

    /// <summary>
    /// For ending a road on the middle of another: a point closer than 20 ft to either end would leave a piece
    /// too short, so it snaps to that end's Node when within 10 ft (or the road is too short to split),
    /// otherwise it slides out to 20 ft from the end.
    /// </summary>
    public static RoadAnchor SnapOntoRoad(RoadNetwork network, int roadId, float t)
    {
        const float SnapMargin = 0.05f; // meters; keeps the slid-out piece clear of the limit despite rounding
        Road road = network.Roads[roadId];
        RoadCurve curve = network.CurveOf(roadId);
        var line = curve.Flatten();
        float length = Polyline.Length(line), along = curve.SplitAt(t).First.Length;
        bool nearA = along <= length / 2;
        float fromEnd = nearA ? along : length - along;
        if (fromEnd >= MinRoadLength)
            return new RoadAnchor.OnRoad(roadId, t);
        if (fromEnd < MinRoadLength / 2 || length < 2 * (MinRoadLength + SnapMargin))
            return new RoadAnchor.AtNode(nearA ? road.NodeA : road.NodeB);
        float target = nearA ? MinRoadLength + SnapMargin : length - MinRoadLength - SnapMargin;
        return new RoadAnchor.OnRoad(roadId, Polyline.Slice(line, 0, target)[^1].T);
    }

    static string? Apply(RoadNetwork network, Func<RoadNetwork, IEnumerable<int>> edit)
    {
        RoadNetwork trial = network.Clone();
        try
        {
            Validate(trial, edit(trial));
        }
        catch (Refused refused)
        {
            return refused.Message;
        }
        trial.Normalize();
        network.ReplaceWith(trial);
        return null;
    }

    static (int Start, int End) ResolveAnchors(RoadNetwork net, RoadAnchor from, RoadAnchor to)
    {
        // Both on the same road: split at the larger t first; the smaller one then sits on the first half at t / s.
        if (from is RoadAnchor.OnRoad f && to is RoadAnchor.OnRoad g && f.RoadId == g.RoadId)
        {
            var (high, low) = f.T >= g.T ? (f, g) : (g, f);
            var split = Split(net, high.RoadId, high.T);
            int lowNode = Split(net, split.First, high.T > 0 ? low.T / high.T : 0).Node;
            return f == high ? (split.Node, lowNode) : (lowNode, split.Node);
        }
        return (Resolve(net, from), Resolve(net, to));
    }

    static int Resolve(RoadNetwork net, RoadAnchor anchor) => anchor switch
    {
        RoadAnchor.AtNode a => GetNode(net, a.NodeId).Id,
        RoadAnchor.OnRoad r => Split(net, GetRoad(net, r.RoadId).Id, r.T).Node,
        RoadAnchor.Free f => net.AddNode(f.Position).Id,
        _ => throw new ArgumentOutOfRangeException(nameof(anchor)),
    };

    /// <summary>Splits every road the straight segment start→end crosses; returns the new Nodes in order along it.</summary>
    static List<int> SplitCrossings(RoadNetwork net, int start, int end)
    {
        Vector2 p = net.Nodes[start].Position, q = net.Nodes[end].Position;
        float length = Vector2.Distance(p, q);
        var crossings = new List<(float S, int Road, float T)>();
        foreach (Road road in net.Roads.Values)
        {
            var line = net.CurveOf(road.Id).Flatten();
            for (int i = 1; i < line.Count; i++)
            {
                var (a, ta) = line[i - 1];
                var (b, tb) = line[i];
                if (!Polyline.SegmentsMeet(p, q, a, b, out float s, out float u))
                    continue;
                Vector2 point = Vector2.Lerp(p, q, s);
                if (Vector2.Distance(point, p) > SamePointDistance && Vector2.Distance(point, q) > SamePointDistance)
                    crossings.Add((s, road.Id, ta + u * (tb - ta)));
            }
        }
        crossings.Sort((x, y) => x.S.CompareTo(y.S));

        var nodes = new List<int>();
        for (int i = 0; i < crossings.Count; i++)
        {
            var (s, roadId, t) = crossings[i];
            // A crossing exactly at a polyline sample is found twice, once on each segment.
            if (i > 0 && crossings[i - 1].Road == roadId && (s - crossings[i - 1].S) * length < SamePointDistance)
                continue;
            var split = Split(net, roadId, t);
            nodes.Add(split.Node);
            for (int j = i + 1; j < crossings.Count; j++)
                if (crossings[j].Road == roadId)
                    crossings[j] = crossings[j].T < t
                        ? (crossings[j].S, split.First, crossings[j].T / t)
                        : (crossings[j].S, split.Second, (crossings[j].T - t) / (1 - t));
        }
        return nodes;
    }

    /// <summary>New Node at t; both halves keep the road's properties and exact shape. Pockets stay at their end.</summary>
    static (int Node, int First, int Second) Split(RoadNetwork net, int roadId, float t)
    {
        Road road = net.Roads[roadId];
        var (first, second) = net.CurveOf(roadId).SplitAt(Math.Clamp(t, 0, 1));
        int node = net.AddNode(first.B).Id;
        var signs = net.RemoveRoad(roadId);
        int a = net.AddRoadLike(road, road.NodeA, node, first.CurvePoint).Id;
        int b = net.AddRoadLike(road, node, road.NodeB, second.CurvePoint).Id;
        (net.Roads[a].PocketsAtB, net.Roads[b].PocketsAtA) = (Pockets.None, Pockets.None);
        (net.Roads[a].SignAtB, net.Roads[b].SignAtA) = (JunctionSign.None, JunctionSign.None);
        // Exact: t maps to t / s on the first half and (t − s) / (1 − s) on the second.
        float s = Math.Clamp(t, 0, 1);
        foreach (SpeedSign sign in signs)
            net.SetSign(sign.T < s || s >= 1 ? sign with { RoadId = a, T = s > 0 ? sign.T / s : 0 } : sign with { RoadId = b, T = (sign.T - s) / (1 - s) });
        return (node, a, b);
    }

    /// <summary>One road from far end to far end through the middle (by length) of the old two-road path, with the
    /// longer road's properties. A one-way result drives the way the longer road's traffic did. Each far end keeps
    /// its pockets and stop or yield sign.</summary>
    static int[] Merge(RoadNetwork net, int nodeId, int roadId1, int roadId2)
    {
        Road r1 = net.Roads[roadId1], r2 = net.Roads[roadId2];
        int far1 = r1.OtherEnd(nodeId), far2 = r2.OtherEnd(nodeId);
        // The path far1 → node → far2 as one polyline.
        var path = Oriented(net, r1, far1).Concat(Oriented(net, r2, nodeId).Skip(1)).ToList();
        Vector2 middle = Polyline.Slice(path, 0, Polyline.Length(path) / 2)[^1].Point;
        Road keep = net.CurveOf(r1.Id).Length >= net.CurveOf(r2.Id).Length ? r1 : r2;
        // Where each sign stood and which way its traffic was heading, to find its place on the merged road.
        var signs = net.Signs.Values.Where(s => s.RoadId == roadId1 || s.RoadId == roadId2).Select(s =>
        {
            RoadCurve curve = net.CurveOf(s.RoadId);
            return (Sign: s, Point: curve.PointAt(s.T), Heading: s.Forward ? curve.DirectionAt(s.T) : -curve.DirectionAt(s.T));
        }).ToList();

        net.RemoveRoad(roadId1);
        net.RemoveRoad(roadId2);
        net.RemoveNode(nodeId);
        // Does the kept road's traffic run far1 → far2? (Only matters for one-way roads.)
        bool along = keep == r1 ? r1.NodeA == far1 : r2.NodeA == nodeId;
        if (keep.Type == RoadType.OneWay && !along)
            (far1, far2) = (far2, far1);
        Road merged = net.AddRoadLike(keep, far1, far2, middle);
        (merged.PocketsAtA, merged.PocketsAtB) = (PocketsAt(r1, r2, far1), PocketsAt(r1, r2, far2));
        (merged.SignAtA, merged.SignAtB) = ((JunctionSign)Math.Max((int)r1.SignInto(far1), (int)r2.SignInto(far1)),
            (JunctionSign)Math.Max((int)r1.SignInto(far2), (int)r2.SignInto(far2)));
        RoadCurve mergedCurve = net.CurveOf(merged.Id);
        foreach (var (sign, point, heading) in signs)
        {
            float t = mergedCurve.Closest(point).T;
            net.SetSign(sign with { RoadId = merged.Id, T = t, Forward = Vector2.Dot(mergedCurve.DirectionAt(t), heading) > 0 });
        }
        return [far1, far2];
    }

    static Pockets PocketsAt(Road r1, Road r2, int nodeId) => r1.PocketsInto(nodeId) | r2.PocketsInto(nodeId);

    static IEnumerable<(Vector2 Point, float T)> Oriented(RoadNetwork net, Road road, int startNode)
    {
        var line = net.CurveOf(road.Id).Flatten();
        return road.NodeA == startNode ? line : line.Reverse();
    }

    static void Validate(RoadNetwork net, IEnumerable<int> touchedNodes)
    {
        var nodes = touchedNodes.Where(net.Nodes.ContainsKey).Distinct().ToList();
        var roads = nodes.SelectMany(net.RoadsAt).Distinct().Select(id => net.Roads[id]).ToList();

        foreach (Road road in roads)
        {
            if (road.NodeA == road.NodeB)
                throw new Refused("Road would loop onto itself");
            if (net.CurveOf(road.Id).Length < MinRoadLength)
                throw new Refused("Road too short");
        }
        foreach (int nodeId in nodes)
        {
            var at = net.RoadsAt(nodeId);
            for (int i = 0; i < at.Count; i++)
                for (int j = i + 1; j < at.Count; j++)
                {
                    if (net.Roads[at[i]].OtherEnd(nodeId) == net.Roads[at[j]].OtherEnd(nodeId))
                        throw new Refused("Those Nodes are already joined");
                    if (Polyline.AngleBetween(net.DirectionFrom(at[i], nodeId), net.DirectionFrom(at[j], nodeId)) < MinJunctionAngle - AngleTolerance)
                        throw new Refused("Roads too close in angle");
                }
        }
        foreach (Road road in roads)
            foreach (Road other in net.Roads.Values)
                if (other.Id != road.Id && RoadsCross(net, road, other))
                    throw new Refused("Would cross another road");
    }

    /// <summary>True if the two roads meet anywhere except at a Node they share.</summary>
    static bool RoadsCross(RoadNetwork net, Road r, Road s)
    {
        var shared = new[] { r.NodeA, r.NodeB }.Intersect([s.NodeA, s.NodeB]).Select(id => net.Nodes[id].Position).ToList();
        var a = net.CurveOf(r.Id).Flatten();
        var b = net.CurveOf(s.Id).Flatten();
        for (int i = 1; i < a.Count; i++)
            for (int j = 1; j < b.Count; j++)
                if (Polyline.SegmentsMeet(a[i - 1].Point, a[i].Point, b[j - 1].Point, b[j].Point, out float sa, out _))
                {
                    Vector2 point = Vector2.Lerp(a[i - 1].Point, a[i].Point, sa);
                    if (!shared.Any(p => Vector2.Distance(p, point) < SamePointDistance))
                        return true;
                }
        return false;
    }

    static float AngleDifference(float a, float b) => MathF.Abs(MathF.IEEERemainder(a - b, 2 * MathF.PI));

    static void CheckLimit(float limit)
    {
        if (!SpeedLimits.IsValid(limit))
            throw new Refused(SpeedLimits.Rule);
    }

    static SpeedSign GetSign(RoadNetwork net, int id) => net.Signs.TryGetValue(id, out SpeedSign? sign) ? sign : throw new Refused("That sign no longer exists");

    static Node GetNode(RoadNetwork net, int id) => net.Nodes.TryGetValue(id, out Node? node) ? node : throw new Refused("That Node no longer exists");

    static Road GetRoad(RoadNetwork net, int id) => net.Roads.TryGetValue(id, out Road? road) ? road : throw new Refused("That road no longer exists");
}
