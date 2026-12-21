# Milestone 7B: Turns and the phase editor

From [PLAN.md](PLAN.md), section 10, milestone 7, steps 5 and 6:

> 5. **Turn handling**: permissive left turns yielding to oncoming traffic, protected left arrows, protected-permissive, right on red after a full stop.
> 6. **Phase editor UI**: view and edit phases, movements per phase, timings.

Builds on [MILESTONE_7A.md](MILESTONE_7A.md) (working two-phase lights). [MILESTONE_7C.md](MILESTONE_7C.md) follows. Background in [US_TRAFFIC_LIGHTS.md](US_TRAFFIC_LIGHTS.md), sections 1 to 4.

After 7B an intersection can look and work like a real US one: protected left arrows that switch to a **flashing yellow arrow**, right on red after a full stop, and a **phase editor** to choose which movements go in which phase, in what order and for how long. 7A's automatic plan becomes the starting point you can edit.

> Assumptions are collected in section 9 and await Richard, one at a time.

---

## 1. Done when

- [ ] `dotnet build` builds all three projects with no errors or warnings, and `dotnet test` passes.
- [ ] Each movement (an approach plus a turn: left, straight or right) is **Protected**, **Permissive** or **Off** in each phase (section 4.1).
- [ ] A new light's automatic plan gives each left from a left-only lane a protected arrow first, then a flashing yellow arrow during its road's through phase ("lead-lead protected-permissive"); lefts from shared lanes stay permissive (section 4.2).
- [ ] Protected movements go without yielding; permissive lefts yield to oncoming traffic; nobody waits for a movement that's Off.
- [ ] **Right on red**: on red, right-turning cars come to a full stop at the line, then go when there's a gap, like at a stop sign. **Left on red** from a one-way road onto a one-way road works the same way. A per-light **No turn on red** setting forbids both (section 4.4).
- [ ] Signal heads show what drivers see in the US: circular lamps for shared lanes, a four-section flashing yellow arrow head for left-only lanes, a three-section arrow head for protected-only lefts (section 6.3).
- [ ] Moving between phases, only the movements that lose their green get yellow and all-red; a movement green in both phases stays green; a protected left that turns permissive shows a yellow arrow and then the flashing yellow arrow (section 4.3).
- [ ] The **phase editor** opens from Node Properties, edits phases, movements and all three times, refuses a plan where two conflicting movements are both allowed without one yielding, and has **Reset to automatic** (section 6.2).
- [ ] A road added to or removed from a signalized intersection resets its plan to automatic and says so in Node Properties (section 4.5).
- [ ] Save and load keep edited plans; maps saved in 7A still load.
- [ ] Same seed, same map: same traffic every time. With accidents off, cars never overlap.

---

## 2. Tools

Nothing new.

---

## 3. Folder layout

New and changed files only.

```
E:\Projects\Traffic\
├── plans\MILESTONE_7B.md
├── Traffic.Core\
│   ├── Network\
│   │   ├── Signal.cs                   SignalSettings now holds the plan: phases × movements (Protected / Permissive / Off) and times;
│   │   │                               Movement = (approach road id, Turn); automatic plan with protected-permissive lefts;
│   │   │                               Validate() against the lane graph's conflicts; NoTurnOnRed
│   │   └── LaneGraph.cs                Connector.Movement; LeftOnly(lane) (the lane's only connector turns left)
│   ├── Editing\NetworkEditor.cs        SetSignalPlan(node, settings) (validated); reset to automatic when the Node's roads change
│   ├── Simulation\
│   │   ├── SignalController.cs         per-movement indications; clearance only for movements losing green
│   │   └── Simulation.cs               protected vs permissive in MustWait; turn on red as a stop sign
│   └── Persistence\MapFile.cs          "signal" holds the full plan (format stays 1; a 7A "greens" list still loads)
├── Traffic.Core.Tests\
│   ├── SignalTests.cs, TrafficLightTests.cs, NetworkEditorTests.cs, MapFileTests.cs   grow
└── Traffic.Godot\
    ├── UI\PhaseEditor.cs               new: the phase editor window
    ├── UI\LeftToolbar.cs               Node Properties: Edit phases…, No turn on red
    └── Views2D\RoadsView.cs            arrow heads, flashing yellow arrow
```

---

## 4. Rules

### 4.1 Movements and phases
- A **movement** is an approach road plus a turn (left, straight or right). Every connector of a signalized Node belongs to one movement; all lanes of an approach that make the same turn share it.
- A plan is an **ordered list of phases**. Each phase gives every movement one of:
  - **Protected**: green arrow or green ball; no yielding at all (every conflicting movement is Off).
  - **Permissive**: green ball or flashing yellow arrow; yield by gap acceptance to the movements it conflicts with.
  - **Off**: red.
- Straight and right movements are only ever Protected or Off. Only lefts can be Permissive (right turns never cross oncoming traffic, and milestone 6 already makes an oncoming left yield to them).
- Each phase has its own green, yellow and all-red. The editor shows NEMA numbers (section 6.2) as labels for 4-way intersections, but the plan itself is the phase list, which also works for Ts and 5-ways.

### 4.2 The automatic plan
- Start from 7A's pairs of opposite approaches.
- For each pair whose approaches have a **left-only lane** (a left pocket, or a lane whose only connector turns left) the plan gets a **protected left phase** before the through phase: both lefts protected, then the through phase with the throughs and rights protected and the lefts permissive (flashing yellow arrow). This is "lead-lead protected-permissive", the most common US setup.
- Lefts from a **shared lane** stay permissive (a protected arrow there would hold up the throughs behind).
- Default protected left green: 10 s. Through phases keep 7A's 30 s / 20 s.
- A crossroads of one-way roads, or two-lane roads (no left pockets, milestone 4), keeps 7A's two phases.

### 4.3 Changing phases
- Movements that are allowed in the old phase but Off in the next get **yellow** then **all-red** (the phase's times); the next phase starts after the longest of those.
- A movement allowed in both phases **stays green**, with no yellow.
- A left going from Protected to Permissive shows a **steady yellow arrow** for the yellow time, then the flashing yellow arrow, with no all-red (that's how the US four-section head works).
- A left going from Permissive to Off gets the usual yellow (steady yellow arrow) and red arrow.
- Permissive left turners waiting in the box finish their turn when their movement and the oncoming one both end (7A section 4.6 unchanged).

### 4.4 Turns on red
- On red, a **right turn** (any approach) and a **left turn from a one-way road onto a one-way road** may go after a **full stop**: they use the milestone 6 stop-sign rules (stop speed and pause from personality, then gap acceptance against everything green), and they give way to all conflicting movements.
- Rule breakers roll it, as at stop signs (StopSpeed).
- **No turn on red** is a per-light checkbox (default off, so turns on red are allowed). It forbids both kinds.
- No turn on red while a conflicting left of the same exit road is protected: a red right turner yields to it anyway by gap acceptance, so no extra rule.

### 4.5 Plans and road edits
- The plan is stored per Node, with movements named by approach road id and turn.
- When a road is added to or removed from a signalized Node, or an approach's lanes or pockets change so that movements appear or disappear, the plan is **reset to automatic** and Node Properties shows "Plan reset to automatic (roads changed)" until the next edit. Splitting or merging a road away from the Node keeps ids at the Node and keeps the plan.

### 4.6 Validation
A plan is refused (the editor shows why, the network never holds an invalid plan) when:
- two movements that conflict (the lane graph's conflict table) are allowed in the same phase, unless one is a Permissive left and the other is its oncoming straight or right (the left yields);
- a movement is never allowed in any phase;
- green is outside 2 to 120 s, yellow outside 3 to 6 s, or all-red outside 0 to 6 s.

---

## 5. Traffic.Core

### `Signal.cs`
- `Movement(int RoadId, Turn Turn)`, `MovementState { Off, Permissive, Protected }`.
- `SignalSettings`: phases (each a `Dictionary<Movement, MovementState>` plus green, yellow, all-red) and `NoTurnOnRed`.
- `SignalPlan.Automatic(...)`: section 4.2. `Validate(settings, graph)`: section 4.6, returns null or the problem.

### `LaneGraph`
- `Connector.Movement`; `LeftOnly(lane)`.

### `NetworkEditor`
- `SetSignalPlan(nodeId, settings)`: validates, stores. Road edits at a signalized Node reset the plan when its movements change (section 4.5).

### `SignalController`
- `Indication(connector)` → Red, Yellow, Green, YellowArrow, FlashingYellowArrow, GreenArrow, RedArrow (the view draws these; the simulation only needs allowed / permissive / clearing / red).
- Clearance per section 4.3.

### `Simulation`
- `MustWait`: a Protected connector yields to nobody (except cars already in the box); a Permissive one yields to conflicting allowed movements by gap acceptance; Off movements are ignored as traffic.
- `StopLine`: red right turns and one-way-to-one-way left turns take the stop-sign path unless the light has NoTurnOnRed.

### `MapFile`
- `signal` holds `{ "noTurnOnRed": false, "phases": [ { "green": 10, "yellow": 3.6, "allRed": 1.5, "movements": { "3L": "Protected", ... } } ] }`. A 7A file with only `greens` loads as the automatic plan with those greens. Format stays 1.

---

## 6. Traffic.Godot

### 6.1 Node Properties
The 7A light section gains:
- **Plan: Automatic** or **Plan: Edited**, and the reset notice (section 4.5).
- A **No turn on red** checkbox.
- An **Edit phases…** button.
- The phase rows list the movements in each phase, e.g. "1  N+S left (arrow)", "2  N+S through, right, left (yield)".

### 6.2 Phase editor
A window over the map, the intersection stays visible and keeps running behind it.

```
┌ Phases: intersection 12 ─────────────────────────────────────────┐
│ Movement        │ 1 (1+5) │ 2 (2+6) │ 3 (4+8)  │                  │
│ From N  left    │ Arrow   │ Yield   │  –       │                  │
│ From N  through │  –      │ Green   │  –       │                  │
│ From N  right   │  –      │ Green   │  –       │                  │
│ From S  left    │ Arrow   │ Yield   │  –       │                  │
│ …               │         │         │          │                  │
│ Green  (s)      │ [10]    │ [30]    │ [20]     │                  │
│ Yellow (s)      │ [3.6]   │ [3.6]   │ [3.6]    │                  │
│ All-red (s)     │ [1.5]   │ [1.5]   │ [1.5]    │                  │
│ [+ Phase] [Move ◀] [Move ▶] [Delete phase]   Cycle: 74 s          │
│ ⚠ From N left (arrow) conflicts with From S through in phase 1    │
│ [Reset to automatic]                         [Cancel] [Apply]     │
└───────────────────────────────────────────────────────────────────┘
```
- Rows: movements, named by 8-point compass and turn (road id added when two approaches share a direction). Columns: phases in order.
- Clicking a cell cycles its choices: lefts **Arrow → Yield → –**, straights and rights **Green → –**.
- Column headers show NEMA phase numbers when the intersection is a plain 4-way (US_TRAFFIC_LIGHTS section 3), otherwise just 1, 2, 3.
- Hovering a row or a column highlights those movements on the map as arrows.
- Problems from section 4.6 are listed live; **Apply** is disabled while there are any.
- **Reset to automatic** rebuilds the plan from section 4.2 (yellow and all-red recomputed).
- Apply takes effect at the end of the current cycle's all-red, so the light never jumps mid-phase.

### 6.3 Signal heads
Per lane at the stop line, as in 7A, now showing what a US driver sees:
- **Shared lane** (more than one turn, or straight/right only): three circular lamps: red, yellow, green.
- **Left-only lane** whose left is ever permissive: four-section head, red arrow, yellow arrow, flashing yellow arrow, green arrow. The flashing arrow blinks once a second.
- **Left-only lane, protected only**: three arrow lamps.
- **Right-only lane** (right pocket): circular lamps; a green right arrow only if a phase gives the right turn Protected while its through is Off (possible in the editor).
- The far-zoom dot per approach shows the through movement's color.

---

## 7. Task order

1. `Movement`, `MovementState`, `SignalSettings` with phases; `Validate`. Tests.
2. Automatic plan with protected-permissive lefts. Tests.
3. `MapFile`: full plan, 7A files still load. Tests.
4. `NetworkEditor.SetSignalPlan`, reset on road edits. Tests.
5. `SignalController`: per-movement indications and clearances. Tests.
6. `Simulation`: protected vs permissive; Off ignored; turn on red.
7. Godot: arrow and flashing yellow arrow heads.
8. Node Properties additions; phase editor window.
9. Walk through section 1 on a test map (a one-way grid with left pockets, an arterial of one-way pairs, a two-lane 4-way), editing a plan by hand. Leave committing to Richard.

### Tests
`SignalTests`: the automatic plan of a 4-way of one-way pairs with left pockets has 3 phases and protected-permissive lefts; a 4-way of two-lane roads keeps 2; `Validate` refuses a protected left with its oncoming through, accepts a permissive left with it, refuses a movement in no phase and times out of range; clearance only for movements losing green; a protected-to-permissive left gets a yellow arrow and no all-red.

`NetworkEditorTests`: adding or removing a road at a signalized Node resets its plan; splitting a road away from the Node doesn't.

`MapFileTests`: an edited plan round-trips; a 7A `greens` file loads.

`TrafficLightTests`:
- A protected left goes without waiting for oncoming cars, which are stopped; during the flashing yellow arrow it waits for gaps.
- Right on red: the car stops fully, then goes in a gap in the green cross traffic; with No turn on red it waits for green.
- Left on red from one-way to one-way works; from a two-lane road it doesn't.
- With default drivers on the test maps for 5,000 ticks: no overlaps, no car on a red movement except turns on red after a stop and RedRunSeconds runners.
- Same seed gives the same positions after 2,000 ticks.

---

## 8. Not in this milestone

- Actuated phases (skip the arrow when nobody's waiting), flashing modes, the conflict monitor, removing a light back to signs (7C).
- Lagging lefts are allowed in the editor but the **yellow trap** (a permissive left turner fooled by its own yellow) isn't modelled: drivers here only look at their own movement.
- Dual-ring timing (two halves of an intersection running independently), right-turn overlaps beyond the editor, U-turn rules.
- Coordination and adaptive control (v2).

---

## 9. Assumptions (awaiting Richard)

1. **Phase list, not NEMA dual ring**: a plan is an ordered list of phases, each giving every movement Protected / Permissive / Off; NEMA numbers appear only as labels on plain 4-ways. Dual ring only matters for actuated lights and adds a lot of editor complexity (section 4.1).
2. **Movement = approach + turn**, shared by all lanes making that turn; only lefts can be Permissive (section 4.1).
3. **Automatic plan**: lead-lead protected-permissive (10 s arrow) wherever a left-only lane exists; shared-lane lefts stay permissive (section 4.2).
4. **Two-lane roads have no left pockets** (milestone 4), so their lights stay two-phase permissive. Real US arterials usually have left-turn lanes; adding left pockets to two-lane roads (lanes shift over) would be its own change to roads, not part of 7B. Do you want it, and if so, before or after milestone 7?
5. **Phase changes**: only movements losing green get yellow and all-red; protected-to-permissive lefts get a steady yellow arrow, then the flashing yellow arrow, with no all-red (section 4.3).
6. **Right on red** after a full stop, by the stop-sign rules; **left on red** one-way to one-way the same way; one **No turn on red** checkbox per light forbids both (section 4.4).
7. **Road edits reset an edited plan to automatic**, with a notice in Node Properties (section 4.5).
8. **Validation** as in section 4.6; times: green 2 to 120 s, yellow 3 to 6 s, all-red 0 to 6 s.
9. **Phase editor UI** as in section 6.2: a movement × phase grid, click to cycle a cell, times per phase, live problems, Reset to automatic, changes applied at the end of the current cycle.
10. **Signal heads** as in section 6.3: circular for shared lanes, four-section flashing yellow arrow for left-only lanes, three arrows for protected-only lefts.
11. **No yellow trap model**: drivers judge only their own movement (section 8).
12. **Map file** keeps format 1; the `signal` object grows; 7A files load (section 5).
