# Milestone 7A: Working traffic lights

From [PLAN.md](PLAN.md), section 10, milestone 7, steps 1 to 4:

> 1. **Signal model in Core**: a light controller per intersection Node, a state machine of phases (green, yellow, all-red), driven by the fixed simulation tick.
> 2. **Placing and drawing**: traffic light tool, turning a Node into a signalized intersection, signal heads drawn at each stop line showing the state per lane.
> 3. **Fixed-time, simple phases**: auto-generated two-phase plan (one road, then the other), all movements permissive. Cars stop on red, go on green.
> 4. **Yellow decision**: each driver decides "stop or go" at the onset of yellow from distance, speed, car braking and personality; red-light running by rule breakers. Yellow time from approach speed.

Milestone 7 is split in three, each runnable on its own: **7A** working lights (this file), **7B** turns and the phase editor ([MILESTONE_7B.md](MILESTONE_7B.md)), **7C** actuated and flashing modes plus hardening ([MILESTONE_7C.md](MILESTONE_7C.md)). Real-world background, sources and numbers are in [US_TRAFFIC_LIGHTS.md](US_TRAFFIC_LIGHTS.md).

After 7A you can put a light on any intersection and watch it: one road green, then yellow, all-red, then the other road. Cars stop on red and queue, the queue drains on green about one car every 2 s per lane like a real one, left turners wait for gaps in oncoming traffic (and sneak through at the end of the green), and at yellow each driver decides to stop or go. Rule breakers run fresh reds.

> Assumptions are collected in section 9. All were confirmed by Richard on 2026-12-21, some with his changes, and the plan text matches them. Global light settings (configurable default greens) are in [MILESTONE_7D.md](MILESTONE_7D.md).

---

## 1. Done when

- [ ] `dotnet build` builds all three projects with no errors or warnings, and `dotnet test` passes.
- [ ] The left toolbar has a **Traffic light** tool after Yield sign. Clicking an intersection Node turns it into a signalized intersection (its stop and yield signs go away); clicking a signalized one removes the light (section 6.1).
- [ ] Every approach of a signalized intersection shows a small signal head per lane at its stop line, lit red, yellow or green, plus a stop bar (section 6.3).
- [ ] A new light gets an automatic plan: one phase per pair of opposite approaches (one road, then the other), every movement permissive (section 4.2).
- [ ] Yellow and all-red times are computed per phase from the approach speed limit and the width of the intersection (section 4.3); green times are editable in Node Properties.
- [ ] Cars stop at the line on red and go on green; the first car starts after its reaction time; a queue drains at about 1,700 to 1,900 cars per hour per lane with default drivers (section 4.5).
- [ ] Left turns on green wait for a gap in oncoming traffic; the first left turner waits in the box and finishes its turn when oncoming traffic stops at the end of the green (section 4.6).
- [ ] At the onset of yellow each driver decides once to stop or go from distance, speed, braking and personality; aggressive drivers and rule breakers go more often; strong rule breakers sometimes enter on a fresh red (section 4.4).
- [ ] Cars already in the intersection when the light changes always finish; nobody on the new green drives into them.
- [ ] Node Properties shows the plan, the live state (phase, interval, seconds left) and the cycle length (section 6.2); Car Properties shows the new Doing states and the driver's yellow behaviour (section 6.4).
- [ ] Save and load keep lights and green times; maps saved before 7A still load.
- [ ] Same seed, same map: same traffic every time. With accidents off, cars never overlap.

---

## 2. Tools

Nothing new.

---

## 3. Folder layout

New and changed files only.

```
E:\Projects\Traffic\
├── plans\MILESTONE_7A.md
├── Traffic.Core\
│   ├── Network\
│   │   ├── Node.cs                     + Signal (SignalSettings?: green seconds per phase); null unless signalized
│   │   ├── Signal.cs                   new: SignalSettings, the automatic plan (phases from approach pairs), yellow / all-red formulas
│   │   ├── RoadNetwork.cs              Normalize drops a light when its Node stops being an intersection, and signs on a signalized Node
│   │   └── LaneGraph.cs                Connector.Phase (index into the plan, or null when unsignalized); phase width for all-red
│   ├── Editing\NetworkEditor.cs        SetSignal(node, on), SetGreen(node, phase, seconds); sign edits refused on a signalized Node
│   ├── Geometry\MarkingLayout.cs       stop bars at signalized approaches, signal head positions per lane
│   ├── Simulation\
│   │   ├── SignalController.cs         new: runtime state of one light (phase, interval, time left), stepped each tick
│   │   ├── Personality.cs              + YellowBrake, RedRunSeconds
│   │   ├── Car.cs                      + YellowChoice; CarActivity + StoppedAtRed, StoppingForYellow, GoingOnYellow, RunningRed
│   │   └── Simulation.cs               controllers kept in step with the network; StopLine / MustWait read the light
│   └── Persistence\MapFile.cs          optional "signal" on nodes (format stays 1)
├── Traffic.Core.Tests\
│   ├── SignalTests.cs                  new: plans, formulas, controller timing
│   ├── TrafficLightTests.cs            new: scenarios
│   └── NetworkEditorTests.cs, LaneGraphTests.cs, PersonalityTests.cs, MapFileTests.cs, TestMaps.cs   grow
└── Traffic.Godot\
    ├── EditorState.cs                  + EditorTool.PlaceLight
    ├── Tools\TrafficLightTool.cs       new
    ├── Tools\Picker.cs                 a click on a signal head picks its Node
    ├── UI\LeftToolbar.cs               tool button, light section in Node Properties, Car Properties lines
    └── Views2D\RoadsView.cs            signal heads (state read from the Simulation each frame)
```

---

## 4. How the lights work

### 4.1 A light belongs to the intersection
> Changed by Richard 2026-12-23: joints and merges take lights too. See section 11.

Unlike signs (one per approach), a traffic light is one controller for the whole Node. Only **intersections** take lights (3 or more roads that aren't a flow Node). Joints, merges, diverges and road ends don't (no ramp meters or mid-block lights in v1). Placing a light removes the Node's stop and yield signs, and the sign tools refuse a signalized Node. When the Node stops being an intersection (roads deleted), the light goes away.

### 4.2 The automatic plan
- **Phases** are built from geometry every time the lane graph is rebuilt, so 7A stores no phase list, only green times.
- Approaches are **paired** when they come from roughly opposite directions (their leaving directions within 30° of a straight line, the same test the lane graph uses for "straight"). Each pair is one phase; an approach with no partner gets its own phase.
  - A plain crossroads: 2 phases (north-south, then east-west). That's NEMA's 2+6 then 4+8 (US_TRAFFIC_LIGHTS section 3).
  - A T: 2 phases (the through road, then the stem).
  - A 5-way: 3 phases.
- **Order**: the "main" phase first (the one with the most approach lanes, ties to the lower road id), then clockwise.
- In a phase, every movement of its approaches is green: straight, right and left. Lefts are **permissive**: they yield to oncoming traffic by the milestone 6 gap rule. Protected arrows come in 7B.

### 4.3 Timing
Each phase runs **green → yellow → all-red**, then the next phase starts.

| Interval | Default |
|---|---|
| Green | 30 s for the main phase, 20 s for the others; editable, 5 to 120 s |
| Yellow | ITE formula: 1 s + v / (2 × 10 ft/s²), v = approach speed (ft/s); rounded up to 0.1 s; 3 to 6 s |
| All-red | (width across + 20 ft) / v; 1 to 2.5 s |

- **v** is the posted limit on the phase's fastest approach: the last speed sign on the approach road before the line, else 35 mph (the road-end default until Settings… exists). 30 mph gives 3.2 s yellow, 45 mph 4.3 s, 55 mph 5.0 s.
- **Width across** is the length of the phase's longest straight connector through the box.
- A plain 4-way at 35 mph: 30 + 3.6 + 1.5 + 20 + 3.6 + 1.5 ≈ 60 s cycle, in the usual US range.
- Each light starts at a **random point in its cycle** (Richard, 2026-12-21), so neighbouring lights don't all change together. The start is drawn from the map seed and the Node id, so it's the same every run and adding one light doesn't shift the others. No coordination (that's v2). When a light's plan changes (a road added or removed), it restarts with 2 s of all-red and then phase 1.

### 4.4 Yellow: stop or go
US yellow law is "permissive" in most states: entering on yellow is legal, only entering on red is a violation.

- A car **decides once**, when it first sees the yellow (its perception already lags by its reaction time, milestone 5), if it is still short of the line. Cars behind it decide when they become the first car in the lane.
- It **stops** if the braking needed, v² / (2 × distance to the line), is at most its **YellowBrake**; otherwise it **goes**. A car that can't stop even with full braking always goes.
- **YellowBrake** (m/s², new personality column) = 3.0 × (1 − 0.3·aggression − 0.4·rule breaking + 0.3·inexperience + 0.2·indecision), kept within 1.5 and the car's maximum braking. The ITE yellow formula assumes 3.0 m/s² (10 ft/s²), so an average driver stops whenever the yellow was long enough to stop.
- **Intoxication** misjudges the distance by up to ±30% (rolled at the decision), like milestone 6's gap misjudgment.
- A driver who decided to go keeps going even if the light turns red before the line: committed is committed.
- **Red running**: a driver facing a red it could only just stop for may still go during the first **RedRunSeconds** of red = 4 × max(0, rule breaking − 0.5) seconds (0 for most drivers, 1 s at 75, 2 s at 100). Real red runners mostly enter within 1 to 2 s of the change, inside the all-red.
- Accidents are off, so the "nobody drives into a car already in the junction" rule keeps cars apart: a late runner makes the new green wait.

### 4.5 Red and green
- On **red** the first car in the lane stops at the stop line (same 0.5 m margin as signs); others queue behind it.
- On **green** the connector counts as unsigned (rank None) and goes by the usual rules: never into a car in the box, never without room on the far side, left turns yield to oncoming traffic.
- A car stopped at red goes after its **StopPause**, the same delay as at a stop sign (milestone 6, Richard 2026-12-21): reaction time + 2 s·indecision + 1 s·inexperience − 0.5 s·aggression, at least 0.3 s. That gives the real-world 1 to 3 s start-up delay, and aggressive drivers jump the green. Distracted drivers are slow to go on green through their distraction blanks.
- **Gap acceptance ignores cars facing red**: a left turner doesn't wait for an oncoming car that's stopped at its red.
- **Don't block the box**: a car doesn't enter on green without room on the far side (the existing WaitingForRoom rule). An inconsiderate driver may enter anyway: chance = inconsideration / 100, rolled once per wait; it then stops in the box when its exit is full, blocking cross traffic until it clears.

### 4.6 Left turns at a light
In the US the first left turner normally pulls into the intersection on green and waits there, then completes the turn when oncoming traffic stops ("sneakers"), even after its light turns red. So at a light:
- The **first** left turner in the lane always pulls into the box to wait (where milestone 6 makes this a chance for inconsiderate drivers only at signs and uncontrolled junctions, which stays as it is). The cars behind wait at the line.
- A car waiting in the box turns when there's a gap, or once its oncoming traffic faces yellow or red and no oncoming car has decided to go.

---

## 5. Traffic.Core

### `Node`, `RoadNetwork`, `NetworkEditor`
- `Node.Signal`: `SignalSettings?` holding the green time per phase (seconds). Null unless signalized.
- `Normalize` drops a light when the Node isn't an intersection, and clears signs into a signalized Node.
- `NetworkEditor.SetSignal(nodeId, bool)`: places or removes a light; placing clears signs. `SetGreen(nodeId, phase, seconds)` with validation (5 to 120 s).
- When the number of phases changes (road added or removed), green times reset to the defaults.

### `Signal.cs` (new)
- `SignalPlan.Automatic(network, graph, nodeId)` → list of phases, each a list of approach road ids plus its yellow and all-red. Pure functions, unit-tested.

### `LaneGraph`
- `Connector.Phase`: which phase serves it (null when the Node has no light). Connectors at a signalized Node don't get the 15 mph uncontrolled cap.

### `SignalController` (new, in Simulation)
- State: phase, interval (Green, Yellow, AllRed), seconds left. `Step()` once per tick, so lights are deterministic and follow the 1×–8× speed.
- `Indication(connector)` → Green, Yellow or Red.
- `Simulation` keeps one per signalized Node, rebuilt when the network changes (section 4.3 restart rule).

### `Simulation`
- `StopLine`: red → stop at the line; yellow → the decision of section 4.4 (stored on the car as `YellowChoice`, cleared on commit); green → existing rules, rank None.
- `MustWait` / `SoonestArrival`: skip cars whose connector shows red (unless they chose to go).
- `BoxWait`: section 4.6.

### `Personality`
- `YellowBrake` and `RedRunSeconds` (section 4.4). Distance misjudgment reuses `GapError` (0.4 × intoxication would be ±40%; this uses 0.75 × GapError = ±30%).

### `MapFile`
- Nodes gain an optional `signal` object: `{ "greens": [30, 20] }`. Older files have none and load unchanged, so the format stays 1.

---

## 6. Traffic.Godot

### 6.1 Traffic light tool
- A **Traffic light** button in the left toolbar after **Yield sign**.
- Hovering an intersection Node shows a ghost light; over anything else the ghost is red and a click does nothing.
- Click an intersection: it becomes signalized. Click a signalized one: the light is removed (the intersection is uncontrolled). The tool stays active, like the sign tools; Esc or Select leaves it.

### 6.2 Node Properties for a signalized intersection
```
┌ Node Properties ─────────────────┐
│ ← Road types                     │
│ Intersection                     │
│ Roads: 4                         │
│ Control: Traffic light (fixed)   │
│ Cycle: 60 s                      │
│ PHASES                           │
│ ▶ 1  N + S   Green [30] s   Y 3.6  AR 1.5 │
│   2  E + W   Green [20] s   Y 3.6  AR 1.5 │
│ Now: phase 1 green, 12 s left    │
│ [Remove light]                   │
│ [ Delete node ]                  │
└──────────────────────────────────┘
```
- One row per phase: its approaches by 8-point compass name (as in milestone 6), editable green, read-only yellow and all-red. The current phase is marked ▶. Hovering a row highlights its approaches on the map.
- The approach rows with None / Yield / Stop are hidden while the Node has a light.

### 6.3 Drawing
- At each approach's stop line: a solid white **stop bar**, and a small **signal head per lane** (a dark rounded box with three lamps; the lit one is red, yellow or green, the others dim), placed over the lane just behind the bar. Larger than life, like signs.
- At far zoom, where signs are hidden, each approach shows a single colored dot instead, so you can watch lights across the whole map.
- Clicking a signal head with Select opens Node Properties for its Node.

### 6.4 Car Properties
- **Doing:** gains "Stopped at red", "Stopping for yellow", "Going on yellow" and "Running a red".
- The driver section gains **Stops for yellow up to 0.31 g** (YellowBrake) and, for rule breakers, **Runs reds up to 1.2 s old**.

---

## 7. Task order

1. `Node.Signal`, `Normalize`, `SetSignal`, `SetGreen`; sign edits refused on signalized Nodes. Tests.
2. `Signal.cs`: automatic plan, yellow and all-red formulas. Tests.
3. `MapFile`: optional `signal`. Tests.
4. `LaneGraph`: `Connector.Phase`, no 15 mph cap at lights. Tests.
5. `SignalController` and its upkeep in `Simulation`. Tests.
6. Red and green in `StopLine` / `MustWait`; gap acceptance ignores cars at red; first-car start-up.
7. Yellow decision and red running; `Personality` columns.
8. Left turners waiting in the box at lights; don't-block-the-box rule.
9. Godot: tool, ghost, signal heads, far-zoom dots, picking.
10. Node Properties light section; Car Properties lines.
11. Walk through section 1 on a test map (a 4-way and a T on a two-lane grid, one arterial at 45 mph), watching a few extreme drivers. Leave committing to Richard.

### Tests
`SignalTests`: a 4-way gets 2 phases, a T 2, a 5-way 3; the main phase is the one with most lanes; yellow is 3.2 s at 30 mph and 5.0 s at 55 mph and never outside 3 to 6 s; all-red grows with width and stays within 1 to 2.5 s; a controller steps through green, yellow, all-red, next phase with the right durations and wraps around; two conflicting phases are never green at the same time over 10 cycles; a light's random start is the same on every run and doesn't change when another light is added.

`NetworkEditorTests`: a light only goes on an intersection; placing clears signs; sign tools are refused on a signalized Node; deleting roads down to a joint removes the light; adding a road resets the greens.

`MapFileTests`: lights and greens round-trip; a file without lights loads.

`PersonalityTests`: YellowBrake at all 0 and all 100 stays within its limits; RedRunSeconds is 0 at rule breaking 50 and 2 at 100.

`TrafficLightTests` (scenarios, traits off unless said):
- A lone car approaching a red stops at the line and goes on green.
- A car far enough to stop at yellow stops; one too close goes; nobody enters on red with rule breaking under 50.
- With rule breaking 100, some cars enter within 2 s of red and none later.
- Queue discharge: 20 cars queued on red drain at 1,400 to 2,100 cars per hour per lane.
- A left turner waits in the box while oncoming traffic flows and completes the turn at the end of the green; it never waits for an oncoming car stopped at red.
- With default drivers on the test map for 5,000 ticks: no overlaps, every car that should leave does, and no car enters a red more than RedRunSeconds after it started.
- Same seed gives the same positions after 2,000 ticks.

---

## 8. Not in this milestone

- Protected left arrows, flashing yellow arrows, right and left on red, the phase editor, editable yellow and all-red (7B).
- Actuated lights, detectors, flashing red / yellow modes, the conflict monitor, removing a light back to its old signs (7C).
- Coordination and green waves, adaptive control (v2, US_TRAFFIC_LIGHTS sections 5a and 5b).
- Pedestrian signals, preemption, time-of-day plans, dark (power-out) signals.
- Crashes from red running (milestone 9).

---

## 9. Assumptions (all confirmed, 2026-12-21)

1. ✅ **Confirmed (2026-12-21): A light belongs to the intersection Node**, not to approaches like signs. Only intersections (3+ roads, not flow Nodes) take one; placing it removes the Node's signs, and signs can't be added while it has a light (section 4.1).
2. ✅ **Confirmed (2026-12-21): Automatic plan**: one phase per pair of opposite approaches (within 30° of straight), leftovers on their own; main phase (most lanes) first, then clockwise. Phases are rebuilt from geometry, only green times are stored (section 4.2).
3. ✅ **Confirmed (2026-12-21): All movements permissive in 7A**: lefts yield to oncoming traffic by milestone 6 gap acceptance (section 4.2).
4. ✅ **Confirmed (2026-12-21), with Richard's addition: Default greens 30 s main, 20 s others**, editable per light 5 to 120 s; reset to defaults when the number of phases changes (section 4.3). In 7A the defaults are constants; making them configurable, with an **Apply to all lights** button, goes in [MILESTONE_7D.md](MILESTONE_7D.md) (global light settings, Richard).
5. ✅ **Confirmed (2026-12-21): Yellow and all-red computed** by the ITE formulas (yellow 3 to 6 s, all-red 1 to 2.5 s), from the posted limit on the phase's fastest approach, else 35 mph, and the width across the box; read-only in 7A, editable in 7B (section 4.3).
6. ✅ **Confirmed (2026-12-21), changed by Richard: Random start per light**: each light starts at a random point in its cycle, drawn from the seed and the Node id (repeatable); a light whose plan changes restarts with 2 s all-red, then phase 1 (section 4.3).
7. ✅ **Confirmed (2026-12-21): Permissive yellow law**: entering on yellow is legal; only entering on red is a violation (section 4.4).
8. ✅ **Confirmed (2026-12-21): Yellow decision** once per car: stop if the braking needed is at most YellowBrake = 3.0 m/s² × (1 − 0.3·aggression − 0.4·rule breaking + 0.3·inexperience + 0.2·indecision), within 1.5 m/s² and the car's maximum; intoxication misjudges distance by up to ±30% (section 4.4).
9. ✅ **Confirmed (2026-12-21): Red running**: rule breakers above 50 may enter during the first 4 × (rule breaking − 0.5) seconds of red (2 s at 100) when stopping would take more than their YellowBrake; nobody else enters on red (section 4.4).
10. ✅ **Confirmed (2026-12-21), changed by Richard: Start-up on green** uses the stop-sign StopPause (reaction + 2 s·indecision + 1 s·inexperience − 0.5 s·aggression, at least 0.3 s), so aggression shortens it; target 1,700 to 1,900 cars per hour per lane with default drivers (section 4.5).
11. ✅ **Confirmed (2026-12-21): Don't block the box**: cars wait for room on the far side; inconsiderate drivers enter anyway with chance inconsideration / 100 (section 4.5).
12. ✅ **Confirmed (2026-12-21): Left turners at lights**: the first one always pulls into the box on green and finishes when oncoming traffic stops ("sneakers"); milestone 6's inconsideration chance stays for signs and uncontrolled junctions (section 4.6).
13. ✅ **Confirmed (2026-12-21): UI** (section 6): Traffic light tool after Yield sign (click to add or remove, stays active); Node Properties shows phases with editable green, live state and cycle, and hides the sign rows; a signal head per lane at the stop line plus a stop bar, one dot per approach at far zoom; new Car Properties states and lines.
14. ✅ **Confirmed (2026-12-21): Map file** keeps format 1: nodes gain an optional `signal` with green times; older files load unchanged (section 5).

---

## 10. As built (2026-12-21)

Built as planned, with these differences. 190 Core tests pass (170 before), no build warnings; checked in the running game (tool, ghost, signal heads, far-zoom dots, Node Properties with a changed green, Remove light, Car Properties). Saving and loading a light is covered by tests, not tried through the game's File menu.

**Yellow and red (Simulation)**
- **Yellow also stops a driver who expects to reach the line too late**: later than RedRunSeconds into the red, unless the car can't stop. Without this, a slow car far from the line "went" by the braking rule and crossed on an old red, against assumption 9. The arrival estimate includes slowing down for a turn.
- A car that has already claimed the junction on green still decides at yellow, and gives up its claim if it stops. On green only the lane's first car may claim the junction.
- One extra state, "Stopping at red", besides "Stopped at red".

**Queues draining on green**
- With the plan's rules alone, a queue drained at about 1,370 cars per hour per lane with default drivers, because they follow at 1 to 2 s and pull away gently. The 1,700 to 1,900 target needed a queue rule: a car that stood at a light pulls away with at least 2 m/s² (within its maximum), 0.8 × its time gap and 0.5 × its reaction time, until it reaches 90% of its desired speed. That gives about 1,790 (about 1,530 with traits off). The three numbers are constants at the top of `Simulation.cs` (`QueueAcceleration`, `QueueTimeGap`, `QueueReaction`).

**Left turns**
- **Opposite left turns that pass within 2.2 m now conflict**, at every intersection, not only at lights. On two-lane roads their paths run about 1.3 m apart, so the cars used to overlap. So only one of two facing left turners goes, or waits in the box, at a time. 7B's protected lefts will need turn paths that clear each other.
- A car waiting in the box holds up its whole lane, including cars going straight. Left pockets (7B) are the cure.

**Timing**
- Yellow at 55 mph is 5.1 s, not 5.0 (5.03 rounded up). All-red is rounded up to 0.1 s too.
- A T's stem has no straight path, so its all-red uses its longest turn.
- Splitting or replacing an approach road counts as a changed plan, so the light restarts.

**Drawing and UI**
- `TrafficLightTool` draws the signal heads, not `RoadsView`, so they show above the cars waiting under them.
- Each phase takes three short lines in Node Properties, not one wide row.
- Edits now reach the simulation while paused, so a new light shows at once. Cars on a road you reshape while paused also disappear at once, not on resume.

**Known limits**
- Two lights around a link too short to hold a car (a divided road drawn as two roads): cars go by the first light and can cross the second on red. They still never drive into a car in the junction. Marked `shortcut:` in `Simulation.cs`; belongs with coordination (v2).
- Lights on a roundabout's entries make it worse. On the manual roundabout map, with lights on all 5 intersections, 59 to 74 cars got out per 3 minutes, against 76 to 111 with its yield signs.

**Tests**
- The "test map" is a lit grid in code, run for 900 s with default drivers: no overlaps, no red older than RedRunSeconds + 0.5 s entered, and over 85% of cars out. Richard's three saved maps were also run for 900 s with a light on every intersection; none locked up.

---

## 11. Lights on merges and joints (Richard, 2026-12-23)

Lights go wherever stop and yield signs do: intersections, joints and merges. Diverges and road ends still refuse them. This replaces the "only intersections" rule in section 4.1 and assumption 1.

- **Merge**: each road in gets its own phase, also when two of them face each other, since they all head for the same road.
- **Merge lanes**: with a light, a side road uses every lane out, from its own side. Without one its lanes still squeeze into the lane on their side. A ramp that already has a lane of its own keeps it.
- **Joint**: both directions go together, then a phase without roads ("Everyone waits") holds them. Its seconds are stored as the second green, default 20 s, and shown as **Red (s)**. The first phase's yellow and all-red come on top.
- Deleting roads until an intersection becomes a joint now keeps the light.
