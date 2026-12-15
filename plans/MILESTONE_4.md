# Milestone 4: Road types

From [PLAN.md](PLAN.md), section 10:

> **Road types**: multi-lane, divided, one-way (with merging where one-way roads join), turn lanes, cul-de-sacs, curves, transitions. Cars need lane changes to use these, so this milestone also brings **MOBIL lane changes** and **strategic lane targeting**, with every driver using the same default (average) parameters until milestone 5.

Every road type from PLAN section 4.2 except the roundabout (a junction control, milestone 8), and the cars to drive on them: roads with several lanes per direction, cars that change lanes to keep right, to get around a slower car and to reach the lane their next turn needs, lanes that end or begin where two road types join, on- and off-ramps made of one-way roads, turn pockets, cul-de-sacs, and slowing down for bends along a road. **Every car and driver is still identical** ("average"); personalities arrive in milestone 5 and will tune what is built here.

> Assumptions (all confirmed) are collected in section 10.

---

## 1. Done when

- [ ] `dotnet build` builds all three projects with no errors or warnings, and `dotnet test` passes.
- [ ] The left toolbar has a button per road type: **Single lane, Two lane, One-way, Cul-de-sac**, each drawn with the same click-click-double-click chain as today, with a ghost at the type's real width.
- [ ] A **Two lane divided** button draws a pair: the ghost shows two 2-lane one-way roads 16 ft apart, and placing it creates **two separate one-way roads**, one each way (section 4.2). There is no divided road type.
- [ ] Each type is drawn with its markings (section 6): double solid yellow on two lane roads, a yellow left edge, white right edge and direction arrows on one-way roads, dashed white lines between lanes going the same way, and a round bulb at the end of a cul-de-sac.
- [ ] **Road Properties** shows the type as a drop-down and can switch it (the width resets to the new type's default), plus: Lanes (one-way only, 1–4), **Reverse direction** (one-way only), Bulb diameter (cul-de-sac), and turn pockets for each end that is an intersection.
- [ ] Cars on multi-lane roads keep right when the road ahead is clear, move left to get around a car that is slowing down or waiting, and move back right afterwards. They never overlap, and no car changes lanes into a gap smaller than is safe.
- [ ] Before a turn, cars move into a lane that allows it (leftmost lanes or a left pocket for a left turn, rightmost lanes or a right pocket for a right turn), starting gently far away and firmly close to the turn. A car that can't get over in time carries on and re-routes, rather than stopping in a through lane.
- [ ] Where a two lane road joins a single lane road, the right lane ends: cars in it merge left before the joint, taking turns (zipper) when traffic is slow, and nobody gets stuck. Going the other way, the new lane fills up as cars move right.
- [ ] A **divided highway** drawn with the Two lane divided button and given 65 mph signs carries traffic at 65 mph; an **on-ramp** (a one-way road joining it at a Node) merges in from the right, and an **off-ramp** splits off to the right and takes only cars whose route uses it. None of this stops at the 15 mph intersection cap.
- [ ] One-way roads are only driven in their direction. A road end at the start of a one-way road only generates cars; at its end it only absorbs them.
- [ ] A cul-de-sac's bulb end is a road end with the cul-de-sac defaults (0.1/min in, 2/min out, 25 mph).
- [ ] Cars slow down for tight bends along a road (same 0.25 g sideways as turns at Nodes), and speed back up after.
- [ ] The Car panel shows "Changing lane", "Waiting to merge" and "Slowing for curve" when that is what the car is doing.
- [ ] Splitting, merging and deleting roads keep their type, lanes, direction, bulb and pockets on the right pieces (section 5, `NetworkEditor`).
- [ ] Save and load keep every new road property. Milestone 2 and 3 map files still open.
- [ ] The same map played from the start still gives the same traffic every time.

---

## 2. Tools

Nothing new.

---

## 3. Folder layout

New and changed files only.

```
E:\Projects\Traffic\
├── plans\MILESTONE_4.md
├── Traffic.Core\
│   ├── Network\
│   │   ├── Road.cs                      + road types and their defaults, lane count, bulb, turn pockets
│   │   ├── RoadNetwork.cs               + NodeKind.Flow (joints, merges, diverges); cul-de-sac road end defaults
│   │   └── LaneGraph.cs                 several lanes per direction, pockets, lane matching, links, curve caps
│   ├── Geometry\DividedRoad.cs          new: the two offset lines of a divided pair, with corners at bends
│   ├── Geometry\MarkingLayout.cs        markings per type; + Areas (bulbs, pocket widening) and Arrows
│   ├── Editing\NetworkEditor.cs         + AddRoad type, AddDividedRoad, SetRoadType, SetLaneCount, ReverseRoad, SetBulbDiameter, SetPockets
│   ├── Persistence\MapFile.cs           format 3
│   └── Simulation\
│       ├── Simulation.cs                lanes chosen at spawn, lane changes, strategic layer, zipper, curve slowing
│       ├── Car.cs                       + Links (road-level route), lane change state
│       ├── Router.cs                    A* over links instead of lanes
│       └── Mobil.cs                     new: the lane-change formula
├── Traffic.Core.Tests\
│   ├── MobilTests.cs, LaneMatchingTests.cs, RoadTypeTests.cs                      new
│   └── LaneGraphTests.cs, RouterTests.cs, TrafficScenarioTests.cs,
│       NetworkEditorTests.cs, MapFileTests.cs, MarkingLayoutTests.cs              grow
└── Traffic.Godot\
    ├── EditorState.cs                   DrawRoad tool carries a RoadType, or "divided pair"
    ├── Views2D\RoadsView.cs             + areas, arrows; pavement width per type
    ├── Tools\DrawRoadTool.cs            ghost at the type's width, bulb ghost for cul-de-sacs, two ghosts for a divided pair
    ├── Tools\SignTool.cs                one-way roads: signs always face the traffic
    └── UI\LeftToolbar.cs                + type buttons; Road Properties fields
```

---

## 4. Road types

### 4.1 The types

| Type | Lanes each way | Default width | Center | Notes |
|---|---|---|---|---|
| **Single lane** | 1 + 1 | 26 ft | Dashed yellow | As today. |
| **Two lane** | 2 + 2 | 48 ft | Double solid yellow | |
| **One-way** | 1–4, one direction (default 2) | 12 ft per lane + 2 ft | — | Drives from Node A to Node B (the way it was drawn). Changing the lane count resets the width to 12 ft per lane + 2 ft. |
| **Cul-de-sac** | 1 + 1 | 26 ft | Dashed yellow | A single lane road with a turnaround **bulb** (default 80 ft across) at its Node B, the end where you finished drawing, while that Node is a road end. |

- **Switching type** in Road Properties sets the width to the new type's default; signs stay (on a one-way road, signs for the other direction are deleted).
- Lane width = width ÷ lanes across the road. The existing "lane narrower than 9 ft" warning uses this.
- Lanes are counted from the **left** of their direction of travel: lane 0 is next to the center line (or a one-way road's left edge).

### 4.2 Two lane divided: a pair of one-way roads
A divided road is **not a road type**: as PLAN section 4.2 says, it is two one-way roads side by side. The **Two lane divided** toolbar button is a drawing shortcut for that pair.

- **Ghost**: while drawing, two 2-lane one-way road outlines (26 ft each), **16 ft apart** (the gap between their pavement edges, plain ground), centered on the line you draw, with direction arrows.
- **Placing**: each click adds **two one-way roads** in one edit (`NetworkEditor.AddDividedRoad`). The road on the right of the drawn line drives in the drawing direction, the one on the left drives back the other way (right-hand traffic).
- **Connecting**: each of the two roads snaps on its own, exactly like a single road: its end joins an existing Node within the snap radius, splits a road it lands on, and splits any road it crosses. So a divided road crossing a street makes two intersections 16 ft apart, which is how real median crossings work.
- **Bends**: at each click after the first, the two corner Nodes are placed where the offset lines meet, so the roads stay 16 ft apart around the bend (unless a corner snapped onto something existing).
- **Afterwards** they are two ordinary one-way roads: selected, edited, reversed, split or deleted one at a time. Nothing links them.

### 4.3 Turn pockets (the turn lane modifier)
A **pocket** is an extra short lane on the approach to an intersection, used only for one turn. Set per road end in Road Properties ("Approach to Node 7: [ ] Left pocket [ ] Right pocket"), shown only for ends that are intersections. One **pocket length** per road, default 150 ft, clipped to fit the lane.

| Pocket | Where it goes |
|---|---|
| **Right pocket** | Any road type. The pavement widens by one lane on the right, with a 50 ft taper. |
| **Left pocket** | **One-way** roads only: the pavement widens by one lane on the left (on a divided pair, into the 16 ft gap). Not offered on two-way roads in this milestone. |

- A pocket lane allows only its turn; the through lanes next to it lose that turn (with a left pocket, left turns are only made from the pocket).
- Cars enter a pocket by changing lanes once they're past its start, exactly like any lane change.
- Left pockets on two-way roads, and the **center two-way left turn lane**, need the road's lanes to shift sideways along its length. They are left for later.

### 4.4 Lanes at intersections
Turn movements per lane, for right-hand traffic (PLAN section 4.3):

| Lanes on the approach | Left turn from | Straight from | Right turn from |
|---|---|---|---|
| 1 | the lane | the lane | the lane |
| 2 or more | lane 0 | every lane | the rightmost lane |
| with a left pocket | the pocket only | every through lane | as above |
| with a right pocket | as above | every through lane | the pocket only |

- **Where a turn lands**: a left turn enters the exit road's lane 0, a right turn its rightmost lane. Straight on, lane *i* enters lane *i* (from the left; the rightmost lane takes any extra). Cars can change lanes afterwards.
- Fewer connectors means fewer conflicts: one per lane per allowed movement, never two from the same lane to the same road.
- Conflicts, priorities and the deadlock rule from MILESTONE_3 section 5 are unchanged; they already work connector by connector.

### 4.5 Flow nodes: joints, merges and diverges
A Node is now one of:

| Kind | When | Rules |
|---|---|---|
| Road end | 1 road | As before. |
| **Flow** | 2 roads (a joint); or 3+ roads that are **all one-way** with exactly one leading **in** (a diverge, e.g. an off-ramp) or exactly one leading **out** (a merge, e.g. an on-ramp) | Lanes matched by position (below). No 15 mph cap, only the turn speed. No junction rules except at a merge. |
| Intersection | anything else with 3+ roads | Uncontrolled junction rules, 15 mph cap. |

`NodeKind` gets `Flow`; joints are flow nodes, so the existing `Joint` value goes. (A 2-road Node still merges on Delete node; that rule looks at the road count, not the kind.)

**Lane matching** (`LaneGraph`), for a road (or stack of roads) leading in and one leading out:
- **Joint**: lanes are matched from the left. If the road ahead has **fewer** lanes, the rightmost lanes **end** at the joint (no connector: a lane drop, so cars in them must merge left before it). If it has **more**, the rightmost incoming lane feeds every extra lane (a lane add).
- **Merge**: the **main** road is the incoming road heading most nearly straight into the outgoing one; the others are side roads (ramps), on its left or right. The main road's lanes keep their positions on the outgoing road, aligned to the side away from the ramp. The ramp's lanes take the outgoing lanes left on its side. If none are left, the ramp lanes all join the outermost lane on their side, and the ramp **yields** to the main road there (the conflict rules already handle two connectors into one lane; the main road gets `First`).
  - So a ramp joining a 2-lane one-way road that continues as 3 lanes gets its own lane (an acceleration lane), which a later joint down to 2 lanes turns into a lane drop. That is the realistic way to build it, and needs no special code.
- **Diverge**: the mirror image. The main outgoing road is the straightest; its lanes take the incoming lanes from the side away from the ramp. The ramp gets the remaining incoming lanes on its side; if there are none, the outermost incoming lane on that side feeds both (an option lane).
- A joint between a two-way road and a one-way road matches the direction that exists on both; the other direction's lanes just end.

### 4.6 Cul-de-sacs
- The bulb is drawn and the cul-de-sac defaults apply only while the road's Node B is a road end. A cul-de-sac can't be reversed: to put the bulb at the other end, draw it again.
- A road end that becomes the bulb end gets `RoadEnd.CulDeSac` (0.1/min, 2/min, 25 mph, as in PLAN section 4.5) instead of `RoadEnd.Default`.
- Cars arriving at a cul-de-sac are absorbed there (they've reached the houses); cars created there start in the bulb. Driving around the bulb to turn back comes with U-turns and turnarounds (section 9).

---

## 5. Traffic.Core

### `Road` (additions)
```csharp
public enum RoadType { SingleLane, TwoLane, OneWay, CulDeSac }   // new values at the end: format 2 files keep their numbers
[Flags] public enum Pockets { None = 0, Left = 1, Right = 2 }
```

| Member | Meaning |
|---|---|
| `RoadType Type` | Becomes settable (`internal set`). |
| `int OneWayLanes` | 1–4. Used only by one-way roads. |
| `float BulbDiameter` | Meters. Used only by cul-de-sacs. 40–150 ft. |
| `Pockets PocketsAtA`, `PocketsAtB` | Pockets on the approach **into** Node A / Node B. |
| `float PocketLength` | Meters, 50–500 ft. |

`RoadTypes` gets `LanesEachWay(type, oneWayLanes)` → `(Forward, Backward)`, `DefaultWidth(type, oneWayLanes)` and `CanHavePocket(type, Pockets)`.

### `RoadNetwork` (additions)
- `KindOf` returns `Flow` per section 4.5 (and `JoinRadius` is unchanged: half the widest road).
- `NormalizeRoadEnds` gives a new road end `RoadEnd.CulDeSac` when it is Node B of a cul-de-sac road, otherwise `RoadEnd.Default`.

### `NetworkEditor` (additions)
| Edit | Behavior |
|---|---|
| `AddRoad(network, from, to, type, out endNode)` | Takes the type; each new road gets its defaults. |
| `AddDividedRoad(network, rightFrom, rightTo, leftFrom, leftTo, out rightEnd, out leftEnd)` | Two 2-lane one-way roads in one edit: the right one drawn `rightFrom → rightTo`, the left one `leftTo → leftFrom` (so it drives back). Each pair of anchors is resolved, split and crossed like `AddRoad`. The Godot tool works out the offset anchors with `DividedRoad.Offsets(line, gap)` in Geometry. |
| `SetRoadType(network, roadId, type)` | Resets width (and one-way lanes to 2). Deletes signs for a direction the road no longer has. Drops pockets the new type can't have. |
| `SetLaneCount(network, roadId, lanes)` | One-way only, 1–4; resets width. |
| `ReverseRoad(network, roadId)` | One-way only (refused for a cul-de-sac). Swaps Node A and B, so the road keeps its id and shape; pockets swap ends; each sign keeps its place (`t → 1 − t`) and keeps applying to the road's traffic. |
| `SetBulbDiameter(network, roadId, diameter)` | Cul-de-sac only. |
| `SetPockets(network, roadId, nodeId, pockets)`, `SetPocketLength(network, roadId, length)` | Refused if the end isn't an intersection or the type can't have that pocket. |
| `AddSign` | On a one-way road, always for its direction; `FlipSign` is refused there. |

Existing edits:
- **Split**: both halves keep type, width and lanes; the bulb only matters on the half that keeps Node B; pockets at A stay with the first half, pockets at B with the second.
- **Merge**: the merged road keeps the longer road's type, width, lanes and bulb (as today). If it's one-way it runs the way the longer road's traffic ran, reversing if needed. Each end keeps the pockets it had.
- After every edit, pockets on an end that is no longer an intersection are removed.

### `LaneGraph` (changes)
- `LaneId(int RoadId, bool Forward, int Index)`: `Index` from the left (section 4.1). A left pocket is index −1, a right pocket index = lane count.
- `Lane` gains `Index`, `Pocket` (`Pockets.None`, `Left` or `Right`) and `CenterDistance(d)` / `FromCenterDistance(c)`: the distance along the road's centerline matching a distance along the lane. All lanes of a road are built from the same centerline samples, so this is a lookup, and it's how a lane change finds the matching spot on the next lane (lanes on the outside of a bend are longer).
- A pocket lane only covers the last `PocketLength` of the road (after the taper).
- `Neighbors(LaneId)`: the lanes to the left and right in the same direction, where they exist.
- **Links**: `LinkId(int RoadId, bool Forward)` is one direction of one road. `NextLinks(LinkId)` lists the links any of its lanes connect to. Routing works on links (below), lanes are picked as the car drives.
- `ServesNext(LaneId, LinkId next)`: whether the lane has a connector into that link. This is the strategic layer's **target lane** test.
- **Curve caps**: each lane stores the points where a bend limits speed, `(distance, maxSpeed)` with `maxSpeed = sqrt(LateralAccel × radius)`, only where that is under 75 mph. Cars brake into them the same way they brake into a connector's `MaxSpeed`.

### `Router` (change)
A\* over links instead of lanes: moving to the next link costs that road's length, heuristic the straight-line distance, goal any link ending at the destination. `Route(graph, start link, destination)` returns the links, or null. Cost is still distance only.

### `Car` (additions)
| Member | Meaning |
|---|---|
| `IReadOnlyList<LinkId> Links`, `int LinkIndex` | The road-level route. |
| `Route` | Stays: the segments ahead **if the car stays in its lane**: its lane, the connector into the next link, the lane that leads to, and so on while each lane serves the next link. Rebuilt after every lane change. Leaders and caps are found along it exactly as today. |
| `float LateralOffset` | Sideways distance still to cover after a lane change, shrinking to 0 over `LaneChangeSeconds`. Added to the pose, so views (2D now, 3D later) just draw it. |
| `double LastLaneChange` | Sim time of the last change. |

`CarActivity` gains `ChangingLane`, `WaitingToMerge`, `SlowingForCurve`.

### `Mobil` (Simulation)
MOBIL (Minimizing Overall Braking Induced by Lane changes) decides whether a change to the lane on the left or right is worth it. Using IDM accelerations before (`a`) and after (`ã`) the change for the car `c`, its new follower `n` and its old follower `o`:

```
safety:     ã_n ≥ −SafeBraking
incentive:  ã_c − a_c + Politeness · (ã_n − a_n + ã_o − a_o)  >  Threshold + KeepRightBias (moving left)
                                                                  Threshold − KeepRightBias (moving right)
                                                                  minus StrategicBias · urgency (toward a target lane)
                                                                  plus  StrategicBias · urgency (away from one)
```

Every driver uses the same values until milestone 5:

| Parameter | Value |
|---|---|
| `Politeness` | 0.3 |
| `Threshold` | 0.2 m/s² |
| `KeepRightBias` | 0.3 m/s²: moving left must gain this much more; moving right is taken even at a small loss |
| `SafeBraking` | 4 m/s², rising to 6 m/s² as urgency reaches 1 (accepting smaller gaps near a turn) |
| `StrategicBias` | 3 m/s² at urgency 1, more than any normal gain, so it overrides everything close to a turn |
| `LaneChangeSeconds` | 3 s (sideways movement, drawing only) |
| `MinSecondsBetweenChanges` | 4 s, so cars don't flip back and forth |

### `Simulation.Step()` (changes)
1. **Network changed**: as before, keyed by the new `LaneId`. Survivors re-route on links from their current link.
2. **Spawn**: the destination is picked first, then the entry lane: the rightmost lane with room that serves the route, else the rightmost lane with room. A road end with no lane leading out (the end of a one-way road) never generates; one with no lane leading in is never a destination.
3. **Decide** acceleration as today, with curve caps added to the caps ahead (`SlowingForCurve`).
4. **Lane changes**, after accelerations are decided and before anyone moves, in car order so two cars can't take the same gap in one tick:
   - **Urgency**: if the car's lane doesn't serve its next link, `urgency = clamp(1 − (distance to the lane's end ÷ lane changes needed) ÷ UrgencyDistance, 0, 1)` with `UrgencyDistance = 300 m` (about 1,000 ft). Otherwise 0.
   - Each neighbor lane that exists at the car's position is tested with `Mobil`, using the leader and follower found at the matching centerline distance on that lane. The best one that passes is taken: the car moves to that lane at the matching distance, its `Route` is rebuilt, and `LateralOffset` starts at the lane spacing.
   - A car doesn't change lanes on a connector, within 2 s of the end of its lane, or less than `MinSecondsBetweenChanges` after its last change.
5. **Missed turn**: a car that reaches its junction decision point (MILESTONE_3's stopping distance + 5 m) still in a lane that doesn't serve its next link gives up: it re-routes from the links its lane does reach (shortest total), and carries on. It only **stops** at the end of a lane that goes nowhere (a lane drop), where it waits for a gap (`WaitingToMerge`).
6. **Zipper**: when a car is waiting to merge, the nearest car behind it in the lane it wants treats it as its leader (it holds back and lets it in), unless that car let someone in within the last 4 s. So a slow lane drop alternates one from each lane.
7. **No passing on the right**, as far as MOBIL is concerned: a move to the right is never taken *to get ahead* (only the keep-right bias and target lanes count for it). A car already in a faster right lane can still drive past a slower car on its left; stopping that waits for the rule-breaking trait in milestone 5.
8. Moving, signs, sinks: as before. A sign applies to every lane of its direction. A sink accepts a car from any lane; the rate is for the whole road end.

### `MarkingLayout` (changes)
`For(network)` draws per type (section 6). New:
- `Areas(network)`: pavement polygons for bulbs, pocket widening and tapers.
- `Arrows(network)`: painted arrows `(point, direction, kind)`: `Left`/`Right` near the stop line in each pocket, `OneWay` every 200 ft on one-way roads.

The view still draws each road's main pavement as a line of the road's width, plus these.

### `MapFile`: format 3
```json
"roads": [ { "id": 3, "a": 1, "b": 2, "curveX": 30.48, "curveY": 0.0, "type": "OneWay", "width": 7.92,
             "oneWayLanes": 2, "pocketsAtA": "None", "pocketsAtB": "Left, Right", "pocketLength": 45.72 },
           { "id": 4, "a": 2, "b": 5, "curveX": 50.0, "curveY": 10.0, "type": "CulDeSac", "width": 7.92, "bulbDiameter": 24.38 } ]
```
- Types and pockets are written as names, not numbers, so reordering the enum can't break files. Format 2 files (numbers) still load.
- Fields a type doesn't use are left out and get defaults on load.
- Load checks (trust boundary): known type, lanes 1–4, bulb and pocket length in range, pockets only where allowed (dropped, not refused, if the end isn't an intersection).

---

## 6. Markings and drawing

| Type | Center | Between same-direction lanes | Edges |
|---|---|---|---|
| Single lane, cul-de-sac | Dashed yellow (as today) | — | Solid white |
| Two lane | Double solid yellow (two 4 in lines, 4 in apart) | Dashed white | Solid white |
| One-way | — | Dashed white | Solid yellow on the left, solid white on the right; white direction arrows |

- **Pockets**: a solid white line between the pocket and the next lane, an arrow near the stop line, and the widened pavement from `Areas`.
- **Bulb**: an asphalt disc of the bulb diameter centered on the road's end, with a white edge line around it.
- **Lane drops and adds** at joints: no special paint in this milestone; the lane just ends at the joint's pavement disc.
- Lines still stop short of intersections; at flow nodes they run up to the Node.

---

## 7. Traffic.Godot

### `EditorState.cs`
`EditorTool.DrawRoad` gets a companion `RoadType? DrawType`, where null means the divided pair. The toolbar's type buttons set both.

### `DrawRoadTool.cs`
Ghost at `RoadTypes.DefaultWidth(DrawType)`; for a cul-de-sac, a ghost bulb at the last point. One-way ghosts show a direction arrow. Calls `NetworkEditor.AddRoad` with the type.

For the divided pair: two one-way ghosts 16 ft apart from `DividedRoad.Offsets`, each snapped on its own (red if either is refused), then `NetworkEditor.AddDividedRoad`. The chain continues from the two end Nodes.

### `SignTool.cs`
On a one-way road the ghost and the sign are always on the right side of its direction, wherever the click is.

### `RoadsView.cs`
Draws `Areas` first, then roads, joins, markings and `Arrows`. Signs sit beside the rightmost lane of their direction. Car drawing is unchanged: `LateralOffset` is already in the pose.

### `LeftToolbar.cs`
- Road types section: **Select, Single lane, Two lane, Two lane divided, One-way, Cul-de-sac, Speed limit**, then Snap.
- **Road Properties**:

```
┌ Road Properties ──────────────┐
│ ← Road types                  │
│ Type    [One-way        ▾]    │   Single lane, Two lane, One-way, Cul-de-sac
│ Width   [  26 ] ft            │
│ Lanes   [   2 ]               │   one-way only
│ [ Reverse direction ]         │   one-way only
│ Bulb    [  80 ] ft            │   cul-de-sac only
│ Turn pockets                  │   only ends that are intersections
│  Into node 7  [ ] Left [x] Right
│  Into node 9  [ ] Left [ ] Right
│ Pocket length [ 150 ] ft      │
│ [ Split road ] [ Delete road ]│
└───────────────────────────────┘
```

- **Node Properties** for a road end: the generator rate is greyed with a note "One-way road leads in" where no lane leaves, and likewise the sink rate where none arrives.
- The selected road's Nodes are labelled with their ids while it is selected, so "Into node 7" can be matched to the map.

---

## 8. Task order

1. `RoadType` values, `RoadTypes` defaults, `Road` fields, `NetworkEditor` edits (type, lanes, reverse, bulb, pockets) and split/merge rules, with tests. Toolbar buttons and Road Properties fields.
2. `MarkingLayout` per type, `Areas`, `Arrows`; `RoadsView` and the ghost. Draw every type and look at it.
3. `DividedRoad.Offsets`, `AddDividedRoad` and the pair ghost, with tests (pair crossing a street, bend corners).
4. `MapFile` format 3, with tests.
5. `LaneGraph`: several lanes per direction, `LaneId.Index`, lane movements at intersections (section 4.4), with tests. Cars still stay in the lane they spawned in.
6. Links and `Router` on links; `Car.Links` and rebuilding `Route`. Scenario tests from milestone 3 must still pass.
7. Flow nodes and lane matching (joints, merges, diverges), with tests.
8. `Mobil` with tests; lane changes in `Step` (keep right, overtaking). Watch a 2-lane road with a 25 mph sign in the middle.
9. Strategic layer: urgency, target lanes, missed turns, waiting at lane drops, zipper. Scenario tests.
10. Pockets in `LaneGraph` and the turn rules that go with them.
11. Curve caps.
12. One-way road ends, cul-de-sac defaults and bulb, Node Properties notes.
13. Walk through section 1's checklist, including a highway with on- and off-ramps. Commit and tag `milestone-4`.

### Tests
`RoadTypeTests` / `NetworkEditorTests`: defaults per type; `AddDividedRoad` makes two one-way roads 16 ft apart driving opposite ways, and a pair drawn across a street makes two intersections; switching type resets width and drops signs and pockets it can't keep; reverse keeps signs at the same world spot; split and merge carry lanes, bulb and pockets to the right piece; a merged one-way road runs the way its traffic did.

`LaneGraphTests` / `LaneMatchingTests`: lane offsets per type; turn movements per lane for 1, 2 and 3 lanes and with pockets; a joint 2 → 1 lane has no connector from the right lane; 1 → 2 feeds both; a merge with a 3-lane outgoing road gives the ramp its own lane; with a 2-lane outgoing road the ramp connector yields to the main road; a diverge sends the right lane to the ramp; a joint to a one-way road only connects the matching direction; `CenterDistance` round-trips; curve caps appear only on bends.

`MobilTests`: a car behind a much slower car with a clear left lane moves left; it won't move left if the new follower would brake harder than `SafeBraking`; with nothing around, a car in the left lane moves right; urgency 1 overrides a small loss.

`TrafficScenarioTests` (additions): a 2-lane road where most cars turn left at the far intersection: they're all in lane 0 before the stop line, and none waits in a through lane; a lane drop at 20 cars/min: cars keep being absorbed, nobody stays waiting longer than a minute; on-ramp into a 65 mph one-way road: no overlaps, ramp cars all merge; diverge: only cars routed to the ramp take it; a tight bend: speed through it stays within 1 mph of its cap; same seed gives the same positions after 2,000 ticks; gaps to leaders stay ≥ 0 every tick in every scenario.

`MapFileTests` (additions): every new road field survives save and load; a format 2 file loads with numeric types; an unknown type or 5 lanes throws `InvalidDataException`.

---

## 9. Not in this milestone

- Personalities, car specs, courtesy that varies by driver, passing on the right as a rule breaker's choice (milestone 5).
- Left pockets on two-way roads and the center two-way left turn lane (section 4.3).
- Anything that keeps a divided pair together after it's drawn (moving, editing or deleting both at once).
- U-turns, and cars driving around a cul-de-sac bulb to turn back.
- Stop and yield signs, lights (milestones 6–7); roundabouts and highway tuning (milestone 8).
- Lane-drop paint (merge arrows, "lane ends" signs) and lane-use arrows on normal through lanes.
- A per-road lane count for types other than one-way, per-lane widths, a gap other than 16 ft for divided pairs.
- Re-routing around jams.
- Spatial grid for neighbors: cars are still grouped by lane each tick.

---

## 10. Assumptions (all confirmed)

1. ✅ **Decided by Richard: Two lane divided is not a road type.** Its toolbar button draws two 2-lane one-way roads, one each way, 16 ft apart, and placing them creates two separate roads. Confirmed: the 16 ft is the ground between the two pavements; each road snaps, splits and crosses on its own; nothing links the pair afterwards.
2. ✅ **Confirmed: One-way roads** default to 2 lanes, 1–4 allowed, drive the way they were drawn, and have a **Reverse direction** button. Changing the lane count resets the width to 12 ft per lane + 2 ft.
3. ✅ **Confirmed: Switching road type** resets the width to the new type's default, and deletes signs for a direction the road no longer has.
4. ✅ **Confirmed: Turn pockets**: right pockets on any road (the road widens), left pockets only on one-way roads (widening to the left, into the gap on a divided pair). Left pockets on two-way roads and the center two-way left turn lane wait for a later milestone. Pocket length is one value per road, default 150 ft, 50–500 ft.
5. ✅ **Confirmed: Lane use at intersections**: left turns from lane 0 (or the left pocket only), right turns from the rightmost lane (or the right pocket only), straight on from every through lane. Turns land in the exit road's nearest lane; straight on keeps the lane position.
6. ✅ **Confirmed: Lane drops and adds at joints happen on the right**: a road continuing with fewer lanes loses its rightmost lanes; with more, the new lanes start on the right.
7. ✅ **Confirmed: Merges and diverges of one-way roads** are "flow nodes": no 15 mph cap, no intersection rules; the straightest road is the main road; ramps get their own lanes if the outgoing road has room, and yield to the main road if not. All other 3+ road Nodes stay uncontrolled intersections. `NodeKind.Joint` becomes part of `Flow`.
8. ✅ **Confirmed: MOBIL values** for the average driver: politeness 0.3, threshold 0.2 m/s², keep-right bias 0.3 m/s², safe braking 4 m/s² (6 when urgent), 3 s per lane change, at least 4 s between changes.
9. ✅ **Confirmed: Strategic layer**: urgency builds over the last 1,000 ft per lane change needed. A car that hasn't reached a lane for its turn by the decision point re-routes instead of stopping; cars only stop and wait at a lane that ends.
10. ✅ **Confirmed: Zipper courtesy** for everyone: at a lane drop, the first car behind a waiting merger lets it in (once every 4 s). Milestone 5 makes this depend on inconsideration.
11. ✅ **Confirmed: Passing on the right**: MOBIL never moves right to get ahead, but a car already in a faster right lane isn't stopped from driving past. Real undertaking rules come with rule breaking in milestone 5.
12. ✅ **Confirmed: Lane changes move the car to the new lane at once** for traffic purposes (leaders, gaps), and slide it across over 3 s only in how it's drawn. With accidents off this is safe; milestone 9 may need the car to occupy both lanes while it crosses.
13. ✅ **Confirmed: Spawning** picks the destination first, then the rightmost lane with room that serves the route.
14. ✅ **Confirmed: One-way road ends**: the start of a one-way road only generates and its end only absorbs; the panel greys the rate that can't apply rather than refusing it.
15. ✅ **Confirmed: Cul-de-sacs**: the bulb sits at Node B (where you finished drawing), 80 ft default, 40–150 ft. Cars are absorbed at the bulb; driving around it to turn back waits for U-turns. A cul-de-sac **can't be reversed** (Richard); the bulb stays where you finished drawing.
16. ✅ **Confirmed: Curves along a road** use the same 0.25 g sideways comfort as turns at Nodes.
17. ✅ **Confirmed: No paint for lane drops** yet; the lane simply ends at the joint.
18. ✅ **Confirmed: Map format 3** writes road types and pockets as names, and still reads format 2's numbers.

---

## 11. As built

Where the code differs from the plan above, or settles something it left open.

1. **`NetworkEditor.AddRoad`** takes the type as its last, optional parameter (`AddRoad(network, from, to, out endNode, type = SingleLane)`), so Milestone 2 and 3 callers are unchanged.
2. **`MarkingLayout.Areas`** became two lists: `PocketPavement` (strips beside the road) and `Bulbs` (discs). Pockets start square: the 50 ft taper isn't drawn.
3. **Map format 3**: format 2 files already wrote types as names (since Milestone 2), so there are no numbers to convert. Format 3 adds optional `oneWayLanes`, `bulbDiameter`, `pocketsAtA`, `pocketsAtB` and `pocketLength`, written only where they apply. Numbers for types or pockets are refused.
4. **Ghosts**: no direction arrow on a one-way ghost; the arrows appear on the placed road. The cul-de-sac ghost shows its bulb.
5. **Drawing a divided road**: the line you draw (the median) snaps to grid and angle as usual; each of the two roads' ends then snaps to a Node or road on its own. At a bend, the last pair's end Nodes move to the corner where the offset lines meet, so the gap stays 16 ft around the bend (only if those ends were placed free, not snapped to something).
6. **Merges**: only the side road's connector yields (`Merging`). The main road never waits or reserves the merge. Flagging both let main road traffic hold the merge forever, so ramp cars never got in.
7. **Merges**: a car on another connector into the same lane, nearer the end, counts as the car ahead, so cars don't drive into each other as they join.
8. **Bends and turns**: a car above its desired speed now brakes as hard as it needs to meet each speed cap in time (up to 8 m/s²). IDM alone braked too gently and took bends about 3 m/s too fast. A car that starts on a bend starts at the bend's speed.
9. **Zipper**: a merger may change lanes right up to the end of its lane (that is where it waits), and in front of the car letting it in at any gap, without the safe-braking check, since that car is already holding back for it.
10. **Road Properties**: Width now has its label above the box, like the other fields. A refused edit (for example a left pocket on a two-way road) shows its reason in orange under the fields.
11. **Node Properties**: a Flow Node shows "Joint" (2 roads) or "Merge / diverge". At a one-way road's end the generator (or sink) box is greyed with "One-way road leads in" (or "leads out").
12. **New cars start at speed** (Richard, after the first build): a generator lets a car in only once there's a safe following gap (1.5 s plus 7 ft) for the end's speed limit, or for the speed of a slower car ahead. It enters at the limit, or no slower than that car. Until then it counts as Waiting, which stops at 100. A car arriving close behind the last one can start a little under the limit, since the one ahead is still easing off.
13. **Merges and lane changes**: a car still on a connector into a lane counts as the car behind when another car changes into that lane.
14. **Tests**: 106 Core tests pass, including the new `RoadTypeTests`, `LaneMatchingTests`, `MobilTests`, `LaneScenarioTests` and map format 3 round-trip tests.
