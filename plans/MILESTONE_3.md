# Milestone 3: Cars v1

From [PLAN.md](PLAN.md), section 10:

> **Cars v1**: road ends with generator/sink rates and default speed limit, speed limit signs and driver limit memory, A\* routing, IDM following, simple uncontrolled junctions.

The first moving traffic. Cars appear at road ends, drive to another road end along the shortest route, follow each other with IDM, slow for turns, take turns at uncontrolled intersections, and obey speed limit signs they remember. Still only the single lane road type (one lane each way), and **every car and driver is identical** ("average"): car specs and personalities come in milestone 5, lane changes in milestone 4.

> **Assumptions to confirm** are marked **[A]** and collected in section 10.

---

## 1. Done when

- [ ] `dotnet build` builds all three projects with no errors or warnings, and `dotnet test` passes.
- [ ] Draw a single road (two road ends). With the simulation playing, cars appear at both ends at random intervals averaging 10 a minute, drive on the **right**, and disappear at the other end.
- [ ] Cars follow each other smoothly: they close up behind slower cars, never overlap, and queue up when the road ahead is blocked.
- [ ] Clicking a road end shows **Node Properties** with generator rate, sink rate and default speed limit (editable), plus live counters: generated, absorbed, waiting to enter. Setting a sink rate to 0 stops cars heading there; setting a low sink rate makes cars queue at that end.
- [ ] A car only goes to road ends with a sink rate above 0, chosen in proportion to sink rate, and never to the end it started at.
- [ ] Cars take the shortest route through a network of several intersections, and slow down to turn (a 90° turn at about 10 mph).
- [ ] At an uncontrolled intersection cars slow down, yield to traffic from the right, and turn left only when oncoming traffic leaves a gap. Four busy approaches never lock up for good. Cars don't enter an intersection when there's no room on the far side.
- [ ] The **Speed limit** tool places a sign on the right side of the road for the direction nearest the click. Selecting a sign shows **Sign Properties**: limit (15–75 mph), Flip direction, Delete sign. Signs show their number beside the road, and are hidden when zoomed far out.
- [ ] Cars drive at the last limit they passed (or their road end's default), keep it through turns onto a road without a sign, and change speed when they pass a new sign.
- [ ] Clicking a car selects it and shows a small **Car** panel: speed, the limit it thinks applies and the actual one, what it's doing, where it came from and where it's going, and a Remove car button **[A]**.
- [ ] Editing roads while cars drive works: cars on a road that changed disappear, the rest re-route. Adding, changing or deleting signs doesn't remove any cars.
- [ ] Splitting, merging and deleting roads keeps signs on the right piece of road (or deletes them with their road). Joints and intersections carry no road end values at all; a Node that becomes a road end again starts with the defaults.
- [ ] Save and load keep rates, default limits and signs. Milestone 2 map files still open. New/Open clear all cars.
- [ ] The bottom bar shows the number of cars.
- [ ] The same map played from the start gives the same traffic every time (seeded random numbers).

---

## 2. Tools

Nothing new.

---

## 3. Folder layout

New and changed files only.

```
E:\Projects\Traffic\
├── plans\MILESTONE_3.md
├── Traffic.Core\
│   ├── Units\Units.cs                   + mph ↔ m/s
│   ├── Geometry\Polyline.cs             + point and direction at a distance, offset
│   ├── Network\
│   │   ├── Node.cs                      + generator/sink rates, default speed limit
│   │   ├── SpeedSign.cs                 new
│   │   ├── RoadNetwork.cs               + Signs, Clone copies them
│   │   └── LaneGraph.cs                 new: lanes, connectors, conflicts, priorities (built from the network)
│   ├── Editing\NetworkEditor.cs         + sign edits, road end edits; split/merge/delete carry signs
│   ├── Persistence\MapFile.cs           format 2
│   └── Simulation\
│       ├── Simulation.cs                grows: spawning, stepping cars, sinks, edits while running
│       ├── Car.cs                       new
│       ├── Router.cs                    new: A*
│       └── Idm.cs                       new: the car-following formula
├── Traffic.Core.Tests\
│   ├── LaneGraphTests.cs, RouterTests.cs, IdmTests.cs, TrafficScenarioTests.cs     new
│   └── NetworkEditorTests.cs, MapFileTests.cs                                     grow
└── Traffic.Godot\
    ├── EditorState.cs                   selection becomes one value; + PlaceSign tool
    ├── Main.cs / Main.tscn              + Cars view, SignTool, car count
    ├── Views2D\
    │   ├── RoadsView.cs                 + signs
    │   └── CarsView.cs                  new
    ├── Tools\
    │   ├── Picker.cs                    + cars and signs
    │   ├── SelectTool.cs                + select cars and signs
    │   └── SignTool.cs                  new
    └── UI\LeftToolbar.cs                + Speed limit button, road end fields, Sign and Car panels
```

---

## 4. How a car sees the road

Everything a car drives on is a **segment**: either a **lane** (along a road) or a **connector** (inside a Node, from one road's lane to another's). A car's route is a list of segments, and its position is "this far along this segment".

- **Lane**: one per road and direction, `LaneId(int RoadId, bool Forward)` where `Forward` means driving from Node A to Node B. For a single lane road its center is `Width / 4` to the **right** of the centerline (`RoadCurve.RightNormal`, right-hand traffic). The lane's points are the flattened centerline offset by that much, so its length is its real driving length (a little longer on the outside of a bend).
- **Trimming**: a lane stops `JoinRadius` short of a Node with 2+ roads (that's where the **stop line** is) and starts `JoinRadius` after one. At a road end it runs right to the Node: cars appear and disappear there.
- **Connector**: at every Node with 2+ roads, one from each incoming lane to each outgoing lane, **except back onto the same road** (no U-turns in this milestone **[A]**). Its shape is a quadratic Bézier (`RoadCurve`) from the lane end to the next lane start, with its control point where the two lanes' directions cross; if they don't cross in front (straight on), it's a straight line.
- **Turn** of a connector, from the angle between the lane directions: within 30° is **Straight**, otherwise **Right** or **Left**. In the y-down coordinates of MILESTONE_2 section 4, `Cross(in, out) > 0` is a right turn.
- **Turn speed** of a connector: `sqrt(LateralAccel × radius)`, radius ≈ length ÷ angle turned (radians), `LateralAccel = 2.5 m/s²` (about 0.25 g). A 90° turn on 24 ft roads comes out around 10 mph. Through an **intersection** (3+ roads) every connector is also capped at `UncontrolledSpeedMph = 15`; at a **joint** (2 roads) only the turn speed applies **[A]**.

So a car on a 4-way intersection's south approach going left uses: south road's northbound lane → connector (left) → west road's westbound lane.

Joints get connectors too, so a car drives across a joint exactly as through an intersection, just without anyone to yield to.

---

## 5. Traffic.Core

Namespace `Traffic.Core`, no Godot. Meters, seconds, m/s inside; mph and feet only in the UI.

### `Units`
| Member | Value |
|---|---|
| `const float MetersPerSecondPerMph` | 0.44704 |
| `MphToMetersPerSecond(float)`, `MetersPerSecondToMph(float)` | |

### `Polyline` (additions)
- `(Vector2 Point, Vector2 Direction) At(line, float distance)`: position and unit direction at a distance along a polyline (clamped to its ends).
- `Offset(line, float distance)`: each sample moved sideways by `distance` along the right normal. Used for lanes.

### `Node` (additions)
`RoadEnd? End`: the road end values, present **only while the Node is a road end** (exactly one road), `null` for joints and intersections. Joints and intersections therefore have no generator, sink or speed data, and cars never change their expected speed there: only when they're created (the road end's default limit) and when they pass a speed limit sign.

```csharp
public sealed record RoadEnd(float GeneratorPerMinute, float SinkPerMinute, float DefaultSpeedLimit);   // limit in m/s
```

| Field | Meaning | Default |
|---|---|---|
| `GeneratorPerMinute` | Average cars created per minute. 0–60. | 10 |
| `SinkPerMinute` | Most cars that can leave per minute. 0–60. | 20 |
| `DefaultSpeedLimit` | What new cars from here believe the limit is. 15–75 mph in steps of 5. | 35 mph |

The defaults are constants (`RoadEnd.Default`) until the Settings… dialog arrives (section 9). **Rule**: after every edit, a Node that isn't a road end has `End = null`, and a road end without values gets `RoadEnd.Default`. So a road end that becomes a joint drops its values, and if it later becomes a road end again it starts from the defaults (PLAN section 4.5; bringing back the exact earlier values needs undo, milestone 10).

Counters (generated, absorbed, waiting to enter) are simulation data, not Node data: they live in `Simulation` (`RoadEndStats(int nodeId)`), are not saved, and reset with the cars.

### `SpeedSign` (Network)
```csharp
public sealed class SpeedSign(int id, int roadId, float t, bool forward, float limit)   // limit in m/s
```
- Sits at curve parameter `t` on a road and applies to one direction (`Forward` = traffic going A → B). Drawn on the right side of that direction.
- `RoadNetwork` gets `IReadOnlyDictionary<int, SpeedSign> Signs`, a `nextSignId` counter, and `Clone` copies them.

### `NetworkEditor` (additions)
| Edit | Behavior |
|---|---|
| `AddSign(network, roadId, t, forward, limit, out signId)` | |
| `SetSignLimit(network, signId, limit)` | 15–75 mph, a multiple of 5 (checked after converting to mph and rounding). |
| `FlipSign(network, signId)` | Applies it to the other direction. |
| `DeleteSign(network, signId)` | |
| `SetRoadEnd(network, nodeId, generator, sink, defaultLimit)` | Refused unless the Node is a road end, or a value is out of range. |

Existing edits look after signs:
- **Split** at `s`: a sign at `t < s` moves to the first half at `t / s`, otherwise to the second at `(t − s) / (1 − s)`. Exact, because splitting doesn't change the shape.
- **Merge** (deleting a joint): each sign moves to the point on the merged road closest to where it stood (`RoadCurve.Closest`), and keeps its direction of travel (flipped if the merged road runs the other way).
- **Delete road**: its signs go with it.
- **Move Node / bend road**: `t` stays, so signs slide with the road.

None of these changes a lane, so editing signs never disturbs cars (section 5, edits while running).

### `LaneGraph` (Network)
Built from a `RoadNetwork` (`LaneGraph.Build(network)`), immutable, rebuilt by `Simulation` whenever `Network.Version` changes. It's pure geometry and rules, so the 3D view and later milestones can read it too.

| Member | Meaning |
|---|---|
| `IReadOnlyDictionary<LaneId, Lane> Lanes` | `Lane`: points, `Length`, `FromNode`, `ToNode`, signs on it as `(distance, limit)` sorted by distance. |
| `IReadOnlyList<Connector> ConnectorsAt(int nodeId)` | `Connector`: `Id`, `NodeId`, `From`, `To` (lane ids), points, `Length`, `Turn`, `MaxSpeed`. |
| `IEnumerable<Connector> From(LaneId lane)` | The connectors leaving a lane's end, for routing. |
| `IReadOnlyList<Conflict> ConflictsOf(int connectorId)` | Other connectors at the same Node that **cross** it (flattened paths intersect) or **merge** with it (same exit lane). Connectors from the same lane never conflict; the cars just follow each other. |
| `Priority Who(int a, int b)` | For two conflicting connectors at an uncontrolled Node: `First`, `Second`, or `Equal` (section 5, junctions). |

Connector ids are only stable within one graph. To recognise "the same" segment after an edit, a car's segment is keyed by its `LaneId`, or for a connector by `(NodeId, From, To)`.

### `Idm` (Simulation)
The Intelligent Driver Model, one static method:

```
gap* = s0 + max(0, v·T + v·Δv / (2·sqrt(a·b)))
accel = a · [1 − (v / v0)^4 − (gap* / gap)²]          (no leader: drop the last term)
```

`v` own speed, `v0` desired speed, `Δv` closing speed on the leader, `gap` bumper to bumper. The result is clamped to `−MaxBraking … a`.

Everyone uses the same "average driver" values until milestone 5 **[A]**:

| Parameter | Value |
|---|---|
| Max acceleration `a` | 1.5 m/s² (0–60 mph in about 18 s if held, typical gentle driving) |
| Comfortable braking `b` | 2.0 m/s² |
| Time gap `T` | 1.5 s |
| Minimum gap `s0` | 2 m (about 7 ft) |
| `MaxBraking` | 8 m/s² (emergency stop) |
| Car size | 15 × 6 ft |

### `Car` (Simulation)
| Member | Meaning |
|---|---|
| `int Id` | Spawn order. |
| `int Origin`, `int Destination` | Road end Node ids. |
| `IReadOnlyList<Segment> Route`, `int RouteIndex`, `float Distance` | Where it is: `Route[RouteIndex]`, `Distance` meters along it. |
| `float Speed` | m/s. |
| `float RememberedLimit` | m/s. Starts at the origin's default limit. |
| `float ActualLimit` | m/s. The last sign actually passed (seen or not), else the origin's default: PLAN section 4.6's "actual limit", shown in the Car panel. |
| `Vector2 Position`, `float Heading`, `PreviousPosition`, `PreviousHeading` | World pose now and one tick ago, so views can interpolate with `Clock.Alpha`. |
| `float Hue` | 0–1, random, for drawing. |
| `CarActivity Doing` | `Driving`, `Following`, `SlowingForTurn`, `Yielding`, `WaitingForRoom`, `WaitingToExit`. Shown in the Car panel. |
| `double WaitingSince` | Sim time it last stopped at a stop line; used to break deadlocks. |

`Simulation` exposes `IReadOnlyList<Car> Cars` (kept in spawn order, so every loop runs in the same order and replays are identical), `LaneGraph Lanes`, `RoadEndStats(nodeId)`, `RemoveCar(id)` and `Reset(network)`.

### `Router` (Simulation)
`IReadOnlyList<Segment>? Route(LaneGraph graph, LaneId start, int destinationNode)`: **A\*** over lanes, where moving from a lane to the next costs the next connector's length plus the next lane's length, and the heuristic is the straight-line distance to the destination. The goal is any lane that ends at the destination Node. Returns null when unreachable.

Cost is **distance**, not travel time **[A]**: a road's speed depends on which signs a car passed earlier, so time-weighting waits until routes also react to congestion.

### `Simulation.Step()`: one tick
1. **Network changed?** (`Network.Version` differs from the last tick) Rebuild the `LaneGraph`. A car keeps its place if its current segment still exists with the same start point and length (within 1 mm); otherwise it's removed. Survivors re-route from their current lane (from the connector's exit lane if on a connector). If the destination is gone, isn't a road end any more, or can't be reached, pick a new one; if none can be reached, remove the car **[A]**.
2. **Spawn**. Each road end with a generator rate above 0 keeps a "next arrival" time drawn from an exponential distribution (random arrivals around the average, PLAN section 4.5). When it's due, the arrival joins that end's **waiting** count. The front waiting car enters when the first stretch of the outgoing lane is free (the nearest car is at least `s0 + v·T + car length` away at the entry speed), at a speed of `min(default limit, what IDM allows behind that car)`. Its destination is chosen among the other road ends with sink above 0, weighted by sink rate; if A\* can't reach the one chosen, it's dropped from the candidates and another is drawn. With no reachable destination the arrival is discarded.
3. **Decide** every car's acceleration from the state at the start of the tick (all cars decide before any moves): the minimum of
   - IDM behind the **leader**: the nearest car ahead along its own route (current segment, then the next ones, up to 200 m ahead).
   - IDM with no leader, desired speed `v0 = min(RememberedLimit, the cap ahead)`. A cap ahead is a connector's `MaxSpeed` at distance `d`; it lowers `v0` to `sqrt(cap² + 2·b·d)` so the car brakes gently into the turn rather than at the last moment.
   - IDM behind a **stopped virtual car at the stop line**, when the junction rules (below) say wait, or when its destination's sink isn't ready.
4. **Move**: `Speed = max(0, Speed + accel·dt)`, `Distance += ` the matching distance; past the end of a segment, carry on into the next. **Hard guarantee while accidents are off** (PLAN section 7): if a car would end up closer than 0 to its leader, it's placed right behind it at the leader's speed.
5. **Signs**: a car whose lane distance passes a sign sets `ActualLimit` and `RememberedLimit` to it. In this milestone a sign is never missed **[A]**; missing signs comes with distraction in milestone 5. The memory carries across junctions untouched.
6. **Sinks**: a car that reaches the end of its destination lane leaves if the sink is ready (at most one car every `60 / SinkPerMinute` seconds), and the absorbed counter goes up. Otherwise it waits at the end, and cars behind it queue.
7. `Tick++`.

### Junctions: uncontrolled intersections
Every intersection is uncontrolled in this milestone (junction control comes in milestone 6). PLAN section 5.2's rules, made concrete. They only apply at Nodes with 3+ roads.

**Priority between two conflicting connectors** (precomputed in `LaneGraph.Who`):
1. **Opposite approaches** (the roads they come from leave the Node within 30° of opposite directions): a **left turn yields** to the other one (straight or right). Both left, or neither: `Equal`.
2. **Otherwise, yield to the right**: connector A yields to B if B's road is on A's right: `Cross(A's heading into the Node, the direction B's road leaves the Node) > 0`. This is always one-sided, so there's no tie.

**Going or waiting**: once a car is within its stopping distance plus 5 m of the stop line (at least 10 m), it checks every tick until it crosses the line. It **waits** at the line if any of these holds:
- A car is **on** a conflicting connector (crossing or merging) right now. This applies whatever the priority: nobody drives into a car already in the intersection.
- **First come, first served**: the front car of a conflicting lane will get to its stop line first (stopped cars count from when they stopped, moving ones by distance ÷ speed). Priority only decides arrivals **within `SameTimeSeconds = 2`** of each other: then the car with priority goes first, and for `Equal` pairs the earlier one (ties go to the lower car id).
- (A conflicting car that is itself waiting for room on its exit lane doesn't count: it can't go.)
- There isn't room on the **exit lane** for the whole car past the connector ("don't block the box").

**Breaking deadlocks**: four cars arriving at once all yield to their right and would wait forever. So once a car has waited more than `DeadlockAfterSeconds = 5`, it ignores a waiting car that has waited less time than it (`WaitingSince`, ties by car id). In any circle of waiting cars the longest waiter then goes first.

Once a car crosses the stop line it's committed and doesn't check again.

### `MapFile`: format 2
```json
"nodes": [ { "id": 1, "x": 0.0, "y": 0.0, "elevation": 0.0,
             "end": { "generatorPerMinute": 10.0, "sinkPerMinute": 20.0, "defaultSpeedLimit": 15.6464 } },
           { "id": 2, "x": 60.96, "y": 0.0, "elevation": 0.0 } ],
"signs": [ { "id": 1, "road": 3, "t": 0.25, "forward": true, "limit": 11.176 } ]
```
- Only road ends have `end`; joints and intersections leave it out (an `end` on one is ignored, since the rule above runs after loading).
- Format 1 files still load: road ends get the defaults and there are no signs. Saving always writes format 2.
- Load checks (trust boundary): rates finite and 0–60, limits inside 15–75 mph, sign `road` exists, `t` in 0–1, no duplicate sign ids.
- Cars are not saved; a loaded map starts empty and fills up.

---

## 6. Traffic.Core.Tests

`LaneGraphTests`
- A road drawn toward +x: its Forward lane is `Width / 4` below the centerline (+y), its backward lane above.
- Lanes stop `JoinRadius` short of a 3-road Node and run right to a road end.
- A 4-way intersection has 4 × 3 = 12 connectors (no U-turns); a joint has 2.
- At a + intersection: south-to-north straight crosses west-to-east straight; south's right turn and west's straight merge into the same lane and conflict; two connectors from the same lane don't.
- Priorities: a straight from the right has priority; a left turn yields to the opposite straight and right turn.
- A 90° connector is a Right turn with a speed near 10 mph; a straight one has no turn cap but is capped at 15 mph in an intersection, and not at a joint.
- Signs show up on the right lane at the right distance.

`RouterTests`
- Picks the shorter of two routes around a block.
- Never routes back onto the same road at a Node.
- Returns null for a destination in a separate network.

`IdmTests`
- From standstill on an empty road, the car reaches within 1% of `v0` and stays there.
- Approaching a stopped car from 35 mph, it stops at least `s0` behind it without exceeding `MaxBraking`.
- Above `v0` (after passing a lower limit sign), it slows down.

`TrafficScenarioTests` (run the real `Simulation` for some simulated minutes)
- One road, both ends 10/min: after 10 minutes about 100 cars generated per end (within a loose statistical bound), cars absorbed at the far ends, every car's gap to its leader stays ≥ 0 every tick.
- Sink at 2/min: cars queue at that end and absorbed stays near 2 a minute.
- A + intersection with all four ends generating 20/min for 30 minutes: cars keep being absorbed through the whole run (no lasting deadlock), and two cars are never on conflicting connectors at the same time.
- Passing a 25 mph sign sets `RememberedLimit` to 25 mph; after a turn onto a road with no sign it's still 25.
- Deleting a road removes only the cars on it; adding a sign removes none.
- The same map and seed give the same car positions after 2,000 ticks.

`NetworkEditorTests` (additions)
- Split moves a sign onto the correct half at the same world position; merge keeps it within 1 m of where it was, same direction of travel; delete road deletes its signs.
- Connecting a second road to a road end with custom rates makes its `End` null; deleting that road again gives it `RoadEnd.Default`.
- `SetRoadEnd` on a joint, a negative rate, and 80 mph are refused.

`MapFileTests` (additions)
- Rates, limits and signs survive save and load.
- A format 1 file loads with default rates and no signs.
- A sign on a missing road throws `InvalidDataException`.

---

## 7. Traffic.Godot

### Scene additions
```
Main
├── Ground, Roads
├── Cars (Node2D, Views2D/CarsView.cs)        above Roads
├── SelectTool, DrawRoadTool
├── SignTool (Node, Tools/SignTool.cs)
└── ...
```

### `EditorState.cs`
- Tools: `Select`, `DrawRoad`, `PlaceSign`.
- The selection becomes one value instead of a field per kind: `Selection? Selected`, where `Selection` is `Road(int)`, `Node(int)`, `Sign(int)` or `Car(int)` (records, like `RoadAnchor`). `Prune` also drops a selected sign or car that no longer exists (a selected car that leaves the map clears the selection, and the panel goes back to the road types).

### `Picker.cs`
Order: selected road's handles, Nodes, **signs** (within 10 px), **cars** (the car's rectangle plus 4 px), roads. For the sign tool it returns the road, `t`, and which side was clicked: `Dot(click − PointAt(t), RightNormal(t)) > 0` means the right side of A → B travel, so the sign applies to `Forward`.

### `SignTool.cs`
Active when the **Speed limit** button is pressed. A ghost sign follows the mouse on the side of the road it would go on; click places a 35 mph sign there and selects it. Esc returns to Select. Clicks off a road do nothing.

### `SelectTool.cs`
Click a car or sign to select it. Delete removes the selected sign, or the selected car. Signs aren't dragged in this milestone (delete and place again).

### `CarsView.cs`
Redrawn every frame. Each car is a filled 15 × 6 ft rectangle at its interpolated pose (`Lerp(PreviousPosition, Position, Clock.Alpha)`, same for heading), color from `Hue`, with a darker front edge so you can see which way it faces. At least 3 px long, so cars stay visible as dots when zoomed out. The selected car gets an outline and its remaining route drawn as a thin line.

Drawn with `_Draw` rather than PLAN's `MultiMeshInstance2D` **[A]**: simpler, and fine for hundreds of cars. The switch comes when a measurement asks for it (PLAN section 9).

### `RoadsView.cs`
Draws each sign as a small white rectangle (about 2 × 2.5 ft, black border) beside the right edge of its lane with the limit number on it, hidden below the same zoom as markings. The selected sign gets a highlight from `SelectTool`.

### `LeftToolbar.cs`
- Road types section gets a **Speed limit** button after Single lane.
- **Node Properties** for a road end adds: Generator (`SpinBox`, cars/min, 0–60, step 0.1), Sink (same), Default limit (`SpinBox`, mph, 15–75, step 5), and read-only counters: Generated, Absorbed, Waiting. Edits go through `NetworkEditor.SetRoadEnd`.
- **Sign Properties** (new): Limit (`SpinBox`, mph, 15–75, step 5), **Flip direction**, **Delete sign**.
- **Car** (new, read-only): Speed (mph), Thinks limit / actual, Doing, From / To (Node ids for now), **Remove car**. Values refresh every frame while shown.

### `Main.cs`
Status label adds `Cars N`. File ▸ New and Open call `Simulation.Reset(network)`, which swaps the network and clears cars, counters, the clock's tick and the random seed, so a reloaded map replays the same. (Relying on step 1 isn't enough: a loaded map can reuse road ids with the same shapes.)

---

## 8. Task order

1. `Units` mph, `Polyline.At` and `Offset`.
2. Node road-end fields and the reset rule, `SpeedSign`, `RoadNetwork.Signs`, the new `NetworkEditor` edits and sign handling in split/merge/delete, with tests.
3. `MapFile` format 2 with tests.
4. `LaneGraph` lanes and connectors (no conflicts yet), with tests.
5. `Router` and `Idm`, with tests.
6. `Car` and `Simulation.Step` on a single road: spawning, following, sinks. Scenario test.
7. `CarsView`; watch cars on one road, then through joints and a T (no yielding yet, so expect cars passing through each other in the intersection).
8. Conflicts, priorities, yielding and the deadlock rule; the + intersection scenario test. Watch a busy 4-way.
9. Signs: lane signs in `LaneGraph`, limit memory, `SignTool`, sign drawing, Sign Properties.
10. Node Properties road-end fields and counters; Car panel; selection of cars and signs.
11. Edits while running (step 1 of `Step`), with the test.
12. Walk through section 1's checklist. Commit and tag `milestone-3`.

---

## 9. Not in this milestone

- Car specs, personalities, reaction time, missing signs, mistakes (milestone 5). Everyone drives the same.
- Lane changes, multi-lane roads, other road types, cul-de-sacs (milestone 4).
- Slowing for bends **along** a road (only turns at Nodes slow cars down). Comes with curves in milestone 4.
- U-turns, turning around at dead ends. A road end with sink 0 is never a destination, so cars never need to turn around.
- Stop signs, yield signs, lights, roundabouts (milestones 6–8).
- Re-routing around jams; routes only change when the network is edited.
- Settings… dialog: road end defaults are constants for now.
- Traffic multiplier in the bottom bar, stats beyond the car count, color modes, Follow camera (milestone 10 / PLAN section 8).
- Dragging signs; editing car or driver values.
- Saving cars in the map file.
- Spatial grid for finding leaders and conflicts: cars are grouped by segment each tick, which is fast enough until a measurement says otherwise.

---

## 10. Assumptions (all confirmed)

1. ✅ **Confirmed: Every car and driver is the same** until milestone 5: 15 × 6 ft, IDM with `a` 1.5 m/s², `b` 2.0 m/s², time gap 1.5 s, minimum gap 7 ft, emergency braking 8 m/s². Desired speed is exactly the remembered limit.
2. ✅ **Confirmed: Signs are never missed** in this milestone; the limit memory (carrying a limit through turns) works fully.
3. ✅ **Confirmed: Routes use the shortest distance**, not travel time, and only change when the network is edited.
4. ✅ **Confirmed: Uncontrolled intersection rules** as in section 5: left turns yield to the opposite direction, otherwise yield to the right; first come first served on ties (as built: first come first served wins, priority only within 2 s); the longest waiter breaks a deadlock; nobody enters a connector a crossing car is on, or without room on the far side.
5. ✅ **Confirmed: Speeds through Nodes**: turns at a comfortable 0.25 g sideways (about 10 mph for a 90° turn), and every movement through an intersection (3+ roads) at most 15 mph. Joints (bends between two roads) only slow for the bend.
6. ✅ **Confirmed: No U-turns** at Nodes, no turning around at dead ends. A car never picks its own road end as a destination. An arrival with nowhere reachable to go is discarded.
7. ✅ **Confirmed: Edits while the simulation runs**: cars on a lane or connector whose shape changed are removed; everyone else re-routes. New/Open clear all cars. Cars aren't saved.
8. ✅ **Confirmed: Spawning**: random arrivals around the generator rate; an arrival waits (counted as "Waiting") until there's room and then enters at its default limit, or slower if a car is close ahead. The **sink rate** is the most cars that can leave per minute, spread evenly (one every 60 / rate seconds).
9. ✅ **Confirmed: Road end values** (generator rate, sink rate, default speed limit) exist **only on road ends**. Joints and intersections have none, so cars only pick up an expected speed where they're created and at speed limit signs. When a road end becomes a joint its values are dropped; if it becomes a road end again (say the second road is deleted) it starts from the defaults of 10/min, 20/min and 35 mph, which are constants until the Settings… dialog. The exact old values come back only with undo in milestone 10. Rates 0–60 per minute in steps of 0.1.
10. ✅ **Confirmed: Signs**: placed by clicking a road; the side you click picks the direction; new signs are 35 mph. Sign Properties: limit, Flip direction, Delete. Map files move to format 2 and still read format 1.
11. ✅ **Confirmed: A small read-only Car panel** now (speed, thinks/actual limit, doing, from/to, Remove car), so you can check the limit memory and junction behavior; milestone 5 turns it into the full Car Properties panel.
12. ✅ **Confirmed: Cars drawn with `_Draw`**, not `MultiMeshInstance2D`, until a performance measurement asks for it.
13. ✅ **Confirmed: No collisions at all** (accidents are milestone 9): cars on the same route are never placed closer than bumper to bumper, and conflicting connectors are never used at the same time.

---

## 11. As built (2026-12-14)

The code follows this plan, with these differences:

- **Lane and connector geometry lives in a `Segment` base class** (`Lane` and `Connector` derive from it) with `Points`, `Length` and `At(distance)`. No `Polyline.At` / `Offset` were needed.
- **`SetRoadEnd(network, nodeId, RoadEnd)`** takes the whole `RoadEnd` record; the panel changes one field with `end with { … }`. Speed limit ranges and the 5 mph step live in `SpeedLimits`, shared by signs and road ends.
- **Only the first car in a lane decides at an intersection**; cars behind it just follow. When the first car decides to go it **reserves** its connector right away (not when it crosses the stop line), and holds it until its rear has left. Others treat a reserved connector as taken, so two cars can never decide to go into conflicting connectors in the same tick.
- **IDM's free-road braking is capped at comfortable braking** (2 m/s²). Plain IDM brakes at up to 8 m/s² just after a car passes a much lower limit sign.
- **Selection** is one value in `EditorState`: a `PickKind` (Road, Node, Sign, Car) plus an id, rather than separate `Selection` records.
- **After placing a sign** the tool goes back to Select with the new sign selected, so Sign Properties opens at once. Click Speed limit again for the next sign.
- The Car panel shows origin and destination as Node ids.
- **First come, first served beats yield to the right** (changed 2026-12-15 at Richard's request): a car that clearly got there first goes, even if the other car has priority. Priority only settles arrivals within 2 s of each other. This replaced the `CriticalGapSeconds` gap check, under which a busy road on the right could hold a straight-going car forever.
- **A car that can't go is ignored** (2026-12-15, Richard): a car doesn't wait for a conflicting car that is itself held because its exit lane is full. That car isn't moving, so there's nothing to yield to.
- **Car heading** (2026-12-15, Richard): a car points from the spot on its path one car length back to its front bumper, so front and back both stay on the lane through a turn (within about 1 ft on a tight 90° turn, down from 11 ft).
- **Capacity**: one busy uncontrolled + intersection passes about 15 cars a minute in total. Four road ends at the default 10 a minute (40 a minute) will queue; that's realistic for an uncontrolled junction and is what stop signs and lights (milestones 6 and 7) are for.
