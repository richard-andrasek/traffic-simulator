# Milestone 6: Junction control (signs only)

From [PLAN.md](PLAN.md), section 10:

> **Junction control (signs only)**: stop signs, yield signs, all-way stop (with the car-on-the-right tie rule), unprotected left turns yielding to oncoming traffic. No traffic lights yet.

Until now every intersection was uncontrolled: first come, first served, with yield-to-the-right only for cars arriving within about 2 s of each other (MILESTONE_3 section 5, Richard's rule of 2026-12-15). This milestone lets you put a **stop sign** or a **yield sign** on any approach to an intersection. That gives the three everyday US junctions: the **two-way stop** (side roads stop, the main road drives through at speed), the **yield** (side road slows and gives way) and the **all-way stop** (everyone stops, first stopped goes first, ties to the car on the right). Drivers on the minor roads wait for a **gap** in the main-road traffic, and the size of gap they accept, whether they really stop, and how long they hesitate come from the personality scores rolled in milestone 5 (rule breaking, aggression, inexperience, slow reaction, intoxication, indecision, inconsideration). Left turns yield to oncoming traffic by the same gap rule.

Traffic lights come next (milestone 7), roundabouts in milestone 8, accidents in milestone 9.

> Assumptions are collected in section 9. All were confirmed by Richard on 2026-12-19, several with his changes, and the plan text matches them. The personality revisit is in [MILESTONE_6_B.md](MILESTONE_6_B.md).

---

## 1. Done when

- [ ] `dotnet build` builds all three projects with no errors or warnings, and `dotnet test` passes.
- [ ] The left toolbar has **Stop sign** and **Yield sign** tools. Clicking a road near an intersection puts that sign on the approach into the intersection; clicking the intersection Node puts it on every approach (section 6.1).
- [ ] Signs are drawn: a red octagon and a white stop bar for a stop, a red-and-white triangle and a dashed white line for a yield, on the right of each approach (section 6.3).
- [ ] An intersection's **Node Properties** lists its approaches, each with a None / Yield / Stop choice, and has **All-way stop** and **Clear signs** buttons (section 6.2).
- [ ] **Stop**: every car on a stop approach comes to a full stop at the line before going, even when the junction is empty; strong rule breakers roll through slowly instead (section 4.4).
- [ ] **Two-way stop**: main-road cars drive through without slowing for the junction (only for the curve of their turn); side-road cars wait for a gap long enough for their movement and their personality (section 4.3).
- [ ] **Yield**: cars slow to the junction speed and go without stopping when there's a gap; otherwise they stop and wait like at a stop sign.
- [ ] **All-way stop**: cars go in the order they stopped; cars that stopped at about the same time go car-on-the-right first, and of two opposite cars the left turner waits (section 4.2).
- [ ] **Unprotected left turns** wait at the line for a gap in oncoming traffic, on main roads and at uncontrolled intersections (section 4.5).
- [ ] Drivers differ visibly: aggressive drivers take smaller gaps, novices and slow drivers wait for bigger ones, indecisive drivers let good gaps go by, drunk drivers sometimes misjudge one (the main-road car then brakes; accidents are still off).
- [ ] Car Properties shows the new "Doing:" states (stopping at a stop sign, waiting for a gap) and the driver's **gap needed** (section 6.4).
- [ ] Signs follow their road when it's split, merged, reversed or retyped, and disappear only when their Node becomes a road end or a diverge (section 5).
- [ ] Save and load keep the signs. The map format is reset to **format 1**, the only format read; all older-format loading code is gone (section 5).
- [ ] Same seed, same map: same traffic every time. With accidents off, cars never overlap.

---

## 2. Tools

Nothing new.

---

## 3. Folder layout

New and changed files only.

```
E:\Projects\Traffic\
├── plans\MILESTONE_6.md
├── Traffic.Core\
│   ├── Network\
│   │   ├── Road.cs                      + enum JunctionSign { None, Yield, Stop }, SignAtA / SignAtB, SignInto(node)
│   │   ├── RoadNetwork.cs               Normalize drops signs at road ends and diverges
│   │   └── LaneGraph.cs                 Connector.Sign, priority approaches skip the 15 mph cap, Into(lane), left-across-oncoming pairs
│   ├── Editing\NetworkEditor.cs         SetJunctionSign, SetAllApproaches; split / merge / reverse carry signs; new road joins an all-way stop
│   ├── Geometry\MarkingLayout.cs        stop bars and yield lines
│   ├── Simulation\
│   │   ├── Personality.cs               + GapFactor, GapError, StopSpeed, StopPause
│   │   ├── Car.cs                       + StopDone, GapJudgement; CarActivity + StoppingAtSign, WaitingForGap
│   │   └── Simulation.cs                StopLine / MustWait: sign ranks, full stops, gap acceptance
│   └── Persistence\MapFile.cs           back to format 1 (signAtA / signAtB on roads); old-format code removed
├── Traffic.Core.Tests\
│   ├── JunctionControlTests.cs                                               new
│   └── NetworkEditorTests.cs, LaneGraphTests.cs, PersonalityTests.cs,
│       MapFileTests.cs, TestMaps.cs                                          grow
└── Traffic.Godot\
    ├── EditorState.cs                   + EditorTool.PlaceStop, PlaceYield
    ├── Tools\JunctionSignTool.cs         new: the two sign tools (one class, the tool says which sign)
    ├── Tools\Picker.cs                  a click on a stop/yield sign picks its Node
    ├── UI\LeftToolbar.cs                tool buttons, approaches in Node Properties, gap needed in Car Properties
    └── Views2D\RoadsView.cs             draws octagons and triangles
```

---

## 4. Junction rules

### 4.1 Signs belong to approaches
A sign controls one **approach**: the traffic on one road driving into one intersection Node. It is stored on the road end, like turn pockets (`Road.SignAtA` / `SignAtB`), so a sign covers every lane of that approach, pockets included. A Node's control is just the set of its approaches' signs; there is no separate "control type" to keep in step:

| Approaches | Shown as |
|---|---|
| No signs | Uncontrolled (milestone 3 rules, unchanged apart from section 4.5) |
| Every approach Stop | All-way stop |
| Anything else | Signs on *n* of *m* approaches (a two-way stop is the common case) |

Signs go on approaches into **intersections, joints and merges** (confirmed by Richard, 2026-12-19), not into **diverges** or the middle of a road (a road end has no approach). So deleting one road of a 3-way stop leaves a joint that keeps its two stop signs, and a stop at a joint is where a mid-block crosswalk can go later. A one-way road leaving a Node has no approach there, so it gets no sign.

- **At a joint** nothing conflicts, so a stop sign means stop, hesitate and go; a yield sign does nothing until something conflicts (a crosswalk, later).
- **At a merge** the ranks of section 4.2 replace the merge's built-in priority when any approach into it has a sign: a ramp with a yield or stop gives way to the unsigned main road by gap acceptance (base gap as for a right turn, 6.2 s); a sign on the main road's approach makes the main road give way to the ramp. With no signs, merges work as in milestone 4 (the main road never yields).

### 4.2 Who gives way to whom
Each connector through an intersection takes the **rank** of its approach: **no sign** (priority) above **yield** above **stop**. For two conflicting connectors (they cross, or end in the same lane; MILESTONE_3's conflicts):

| Ranks | Rule |
|---|---|
| Other car's rank is **higher** | **Gap acceptance** (section 4.3): wait until no higher-rank car will reach the junction within the gap this driver needs. |
| Other car's rank is **lower** | Don't wait for it. |
| **Same rank, no sign or yield** | Milestone 3's uncontrolled rules: first come, first served, priority (yield to the right, left turns yield) only within the driver's "same time" window. Except a left turn against oncoming traffic, section 4.5. |
| **Same rank, stop** (all-way stop) | The same rules, but a car's arrival is **when it completed its stop**, not when it reached the line. Two cars that stopped within the driver's "same time" window (2 s × (1 − inconsideration), from milestone 5) go **car on the right first**; for two opposite cars, the **left turner waits**. Otherwise first stopped, first to go. |

Unchanged from milestone 3 and still applying to everyone, the main road included:
- Nobody drives into a car **already in** the junction (on or committed to a conflicting connector). With accidents off this is the backstop: if a side-road driver misjudges a gap, the main-road car brakes for it.
- **Don't block the box**: wait if the whole car won't fit on the exit lane.
- **Deadlock breaker**: after 5 s of waiting, one car goes. It is the boldest: the highest **aggression + impatience** (effective aggression, so frustration counts), ties to the longest waiter, then the lower car id (Richard, 2026-12-19). This replaces milestone 3's longest-waiter rule everywhere, uncontrolled intersections included.

### 4.3 Gap acceptance
A car that must give way looks at each higher-rank conflicting lane and finds the **nearest car heading for that conflicting connector**, including cars further back: it walks back through the connectors into that lane, across joints and nearby intersections alike, until it has covered the gap at the road's speed, and counts every car whose route passes through the conflicting connector (confirmed by Richard, 2026-12-19). A car turning onto the road at a nearby intersection counts at its real speed; a car stopped at that intersection's stop sign estimates as far away (milestone 3's minimum estimate speed), so it doesn't block, and if it pulls out later the "car already in the junction" rule protects the crossing car. Its **arrival** is distance to its line ÷ its speed (milestone 3's estimate). The waiting driver goes only when every such arrival is later than its **gap needed**:

**gap needed = base gap for the movement × GapFactor × (1 + GapJudgement)**

| Movement | Base gap | |
|---|---|---|
| Left turn from a priority road across oncoming traffic | 4.1 s | |
| Right turn from a stop or yield | 6.2 s | About the US Highway Capacity Manual's base critical gaps for cars at two-way stops |
| Straight across from a stop or yield | 6.5 s | |
| Left turn from a stop or yield | 7.1 s | |

- **GapFactor** (personality, section 4.6): aggressive drivers take smaller gaps, novices and slow drivers bigger ones.
- **GapJudgement**: a random misjudgment, rolled **once per junction** (so the driver doesn't flicker between go and wait) from ±GapError; only intoxication gives an error. A drunk driver may pull out in front of a car that is too close; with accidents off, that car brakes for them (section 4.2).
- **Hesitation eats into the gap**: the gap is judged when the way first looks clear; the driver then hesitates (milestone 5: reaction time + 2 s × indecision) and needs `gap needed − time already hesitated` to still be there when they go. A slow or indecisive driver who hesitates past the end of a gap has missed it and waits for the next one. That is PLAN 5.1's "may let several acceptable gaps pass" without a new rule.

### 4.4 Stop and yield approaches
**Stop sign**
- The front car on a stop approach always treats the line as a stop line until it has **completed its stop**: speed under its own **stop speed** within 10 ft of the line (section 4.6; 0.5 mph for a perfect driver, 1.4 mph for a typical one, more for aggressive, drunk or rule-breaking drivers). It then counts as waiting (`WaitingSince`) and sits for its **stop pause** (section 4.6), which replaces milestone 5's hesitation at stop signs; there's no fixed "stop for 1 s" rule (confirmed by Richard, 2026-12-19).
- Then the ranks of section 4.2 decide when it goes.
- **Rolling stops**: a driver whose stop speed is **3 mph or more** is rolling the stop: no pause, they go as soon as the gap is there (still by gap acceptance). That's mostly strong rule breakers (10.9 mph at rule breaking 100), and drivers who are aggressive, impatient and a little drunk at once. Nobody runs a stop sign outright in this milestone (that's a crash cause; milestone 9).
- Each car behind stops again when it reaches the line (only the front car decides, as today).

**Yield sign**
- Cars slow to the junction speed (the 15 mph cap uncontrolled intersections already use) and go without stopping if the gap is there; if not, they stop at the line and wait like at a stop, without needing to have stopped first.

**Priority approaches** (no sign, at an intersection where some other approach has a sign) drive through at their road's speed, slowed only by the curve of their turn (0.25 g), not by milestone 3's 15 mph cap. Uncontrolled intersections (no signs at all) keep the 15 mph cap.

### 4.5 Unprotected left turns
A left turn whose conflicting car comes from the **opposite** approach (milestone 3's "within 30° of opposite") and goes straight or right uses **gap acceptance** (4.1 s base) instead of first come, first served. It applies on priority roads at signed intersections and also at **uncontrolled** intersections (PLAN 4.0 says left turns yield to oncoming traffic there; confirmed by Richard, 2026-12-19). That changes milestone 3's rule for this one pair: today a left turner that arrived more than 2 s before an oncoming car goes first. At an all-way stop the left turner instead follows the all-way rules (first stopped goes first; it only waits on a tie).

**Where the left turner waits** depends on inconsideration (Richard, 2026-12-19). When a left turn has to wait for an oncoming gap, the driver rolls once: if `random() < inconsideration / 100` (and there is room on its exit lane), it **pulls into the intersection** and waits there; otherwise it waits at the stop line. At the default weights about 30% of left turners pull in.

- The car stops on its connector just before the first point where it would cross an oncoming connector, and keeps checking the oncoming gap from there.
- While it waits there it is "in the junction" for the connectors whose paths it already blocks (cross traffic, which then waits for it: that's the inconsiderate part), but **not** for the oncoming connectors it hasn't reached, which keep flowing. This needs the distance along each connector to each conflict point, stored with the conflicts.
- The car behind it becomes the front car of the lane and can move up to the line (and turn right or go straight, if its lane allows).
- Clearing on yellow comes with lights in milestone 7.

### 4.6 Personality
Five new columns in `Personality.Params` (MILESTONE_5 section 4.4), read as 0 to 1. Values for a driver at the default weights in the last column:

| Parameter | Formula | Default driver |
|---|---|---|
| GapFactor | 1 − 0.4·Aggression + 0.3·Inexperience + 0.2·Slow reaction, at least 0.6 (aggression weight 0.4: Richard, 2026-12-19) | 1.00 |
| GapError | 0.4·Intoxication (judgment off by up to ±40% at 100) | 0 |
| StopSpeed (counts as stopped below it) | 0.5 mph + 3 mph·Aggression + 3 mph·Intoxication + 20 mph·(Rule breaking − 0.5, only above 50), at most 12 mph (Richard) | 1.4 mph |
| StopPause (after a stop, unless rolling) | reaction time + 2 s·Indecision + 1 s·Inexperience − 0.5 s·Aggression, at least 0.3 s (Richard) | 1.7 s |
| Pull-in chance (left turn waiting for a gap) | Inconsideration (Richard) | 30% |

"Aggression" is the effective aggression, so a frustrated, impatient driver at a busy stop sign takes smaller gaps the longer they wait, as PLAN 5.1 intends. Inconsideration already sets the "same time" window and so how readily a driver waves others on at an all-way stop; indecision and slow reaction already set hesitation. Distraction and unfamiliarity have no new effect here.

---

## 5. Traffic.Core

### `Road` and `RoadNetwork`
- `enum JunctionSign { None, Yield, Stop }` next to `Pockets`.
- `Road.SignAtA`, `SignAtB`, and `SignInto(nodeId)`, like the pockets.
- `RoadNetwork.Normalize` sets a sign to `None` on any road end whose Node is a road end or a diverge, in the same place pockets are dropped. A one-way road keeps a sign only at the Node it drives into.

### `NetworkEditor`
| Command | Does |
|---|---|
| `SetJunctionSign(network, roadId, nodeId, sign)` | One approach. Refused if the Node is a road end or a diverge, or the road doesn't drive into it. |
| `SetAllApproaches(network, nodeId, sign)` | Every approach into the Node (All-way stop, Clear signs, a tool click on the Node). |

Existing commands carry signs the way they carry pockets: a split keeps each sign at its end; merging two roads at a joint keeps each far end's sign; reversing a one-way road moves its sign to the end it now drives into (it would otherwise sit on the end traffic leaves by; reversing drops it if that end is a diverge); retyping keeps signs. **A road added to an all-way stop** gets a stop sign too, so the junction stays all-way.

### `LaneGraph`
- `Connector.Sign`: its approach's sign (None for joints and merges).
- At an intersection with at least one sign, connectors from **no-sign** approaches keep only their curve speed limit, not the 15 mph cap.
- `Into(LaneId)`: connectors that lead into a lane, for looking upstream (section 4.3).
- `OppositeLeft(a, b)`: true when `a` is a left turn and `b` comes from the opposite approach and isn't one; precomputed with the conflicts (section 4.5).
- With each conflict, the distance along each connector to where they meet, so a car waiting in the box only blocks the connectors it has reached (section 4.5).

### `Car`
| Member | Meaning |
|---|---|
| `bool StopDone` | Completed the stop at this junction's stop sign; cleared on committing. |
| `float? GapJudgement` | This junction's misjudgment, rolled from the drivers' random stream on the first check; cleared on committing. |
| `float? WaitInBoxAt` | Distance along its left-turn connector where it waits for the oncoming gap, if it rolled to pull in; null otherwise. |

`CarActivity` gains `StoppingAtSign` and `WaitingForGap` (gap acceptance; `Yielding` stays for the first-come rules and the "car already in the junction" rule).

### `Simulation`
- `StopLine`: on a stop approach, if not `StopDone`, return the distance to the line (Doing: Stopping at stop sign); set `StopDone` and `WaitingSince` when the stop condition of section 4.4 is met. Then call `MustWait` as today.
- `MustWait`, per conflicting connector, in this order: "car already in the junction" (as now); then by rank: lower rank → skip; higher rank, or `OppositeLeft` at a non-stop approach → gap acceptance over the cars heading for it (section 4.3); same rank → the existing first-come rules, with arrival = stop time when both are stop approaches. The deadlock breaker and "no room" stay where they are.
- The gap needed shrinks with time already hesitated (`ClearSince`).
- `Personality.Params` gains the three values of section 4.6.

### `MapFile`: reset to format 1 (Richard, 2026-12-19)
There are no saved maps yet, so the format history is dropped: the current layout (milestone 5's format 4 plus the signs) becomes **format 1**, and every piece of code that reads older formats goes (defaults for missing driver settings, missing signs, older road fields and so on). A file with any other format number is refused with the existing "Unsupported map format" error.
```json
"roads": [ { "id": 3, "a": 1, "b": 2, …, "signAtB": "Stop" } ]
```
- Written by name, left out when `None`.
- Load checks: known sign names. A sign at a road end or a diverge is dropped by `Normalize`.

---

## 6. Traffic.Godot (UI confirmed by Richard, 2026-12-19)

### 6.1 Sign tools
Two new buttons in the left toolbar after **Speed limit**: **Stop sign** and **Yield sign** (PLAN 8.3 lists "stop/yield sign" tools there).

- **Click a road** near one of its ends: that sign goes on the approach into that end's Node, if it is an intersection, joint or merge (section 4.1). A ghost sign shows where it will go; where no sign is allowed (a diverge, a road end) the ghost is red and nothing happens.
- **Click a Node** (intersection, joint or merge): that sign on **every** approach. With the Stop tool that's an all-way stop.
- **Click an approach that already has this sign**: removes it (the tool toggles).
- Unlike the Speed limit tool, the tool **stays active** after a click, since a two-way stop needs two clicks; Esc or Select leaves it.

### 6.2 Node Properties for an intersection, joint or merge
```
┌ Node Properties ───────────┐
│ ← Road types               │
│ Intersection               │
│ Roads: 4                   │
│ Control: Signs on 2 of 4   │
│ APPROACHES                 │
│ From north (road 3) [Stop▾]│
│ From east  (road 5) [None▾]│
│ From south (road 8) [Stop▾]│
│ From west  (road 2) [None▾]│
│ [All-way stop] [Clear signs]│
│ [ Delete node ]            │
└────────────────────────────┘
```
- One row per road that drives into the Node, named by the compass direction it comes from, rounded to the nearest of 8 points (N, NE, E, SE, S, SW, W, NW; up on screen is north; measured where the road leaves the Node), and its road id, which tells apart two approaches in the same direction. The choice is None / Yield / Stop.
- **Hovering a row highlights that approach on the map** (Richard).
- **Control** reads Uncontrolled, All-way stop, or Signs on *n* of *m*.
- Clicking a stop or yield sign on the map with Select opens this panel for its Node (signs themselves have no panel).

### 6.3 Drawing
- **Stop**: a red octagon with a white border beside the right edge of the approach, just before the line (larger than life, like speed signs, hidden at far zoom like them), and a solid white **stop bar** across the approach's lanes.
- **Yield**: a white triangle with a red border, point down, in the same place, and a **dashed** white line across the lanes.
- Stop bars and yield lines come from `MarkingLayout` in Core, like every other marking; the signs' positions are computed the way speed signs' are.

### 6.4 Car Properties
- **Doing:** gains "Stopping at stop sign" and "Waiting for a gap".
- The driver section gains one line, **Gap needed ×1.00** (the GapFactor), and **Stops at 1.4 mph, pauses 1.7 s** (or **Rolls stops at 11 mph** for a roller).

---

## 7. Task order

1. `JunctionSign`, `Road.SignAtA/B`, `Normalize`, `SetJunctionSign`, `SetAllApproaches`, carrying signs through split / merge / reverse / retype, the all-way rule for new roads. Tests.
2. `MapFile`: reset to format 1, remove the old-format code and its tests, add signs, with tests.
3. `LaneGraph`: `Connector.Sign`, no 15 mph cap for priority approaches, `Into`, `OppositeLeft`. Tests.
4. Stop signs: stop speed, `StopDone`, stop pause, rolling stops; all-way stop ordering by stop time.
5. Ranks and gap acceptance (with upstream look-back and hesitation eating the gap); yield signs.
6. Unprotected left turns by gap acceptance.
7. `Personality` columns; `GapJudgement`.
8. Godot: sign tools, ghost, toggling; sign and marking drawing; picking a sign opens its Node.
9. Node Properties approaches, All-way stop and Clear signs; Car Properties lines.
10. Walk through section 1 on a test map (a busy main road with two-way stops, an all-way stop grid, a T with a yield), watching a few extreme drivers. Leave committing to Richard.

### Tests
`NetworkEditorTests`: a sign goes on an approach into an intersection, a joint or a merge, never a diverge; deleting a road of a 3-way stop keeps the two signs at the joint left behind; deleting down to a road end drops them; split and merge keep the signs at their ends; reversing a one-way road moves its sign; a road added to an all-way stop gets a stop sign, one added to a two-way stop doesn't.

`LaneGraphTests`: connectors take their approach's sign; at a two-way stop the main road's straight connector has no 15 mph cap while at an uncontrolled junction it does; `OppositeLeft` is set for left vs oncoming straight and not for left vs left.

`MapFileTests`: signs round-trip; the tests for loading older formats are removed; a file with format 2 throws `InvalidDataException`; an unknown sign name throws `InvalidDataException`.

`PersonalityTests`: the new columns at all 0 and all 100; stop speed is 0.5 mph for a perfect driver and capped at 12 mph; the stop pause never drops below 0.3 s.

`JunctionControlTests` (scenarios, all traits off unless said):
- A lone car at a stop sign on an empty map reaches speed 0 at the line before crossing; with rule breaking 100 it doesn't stop on an empty map, but still waits when a main-road car is close.
- Two-way stop: main-road cars never slow below their curve speed for the junction; a side-road car never commits when a main-road car will arrive within its gap; with steady main-road traffic at short spacing, side-road cars wait and the main road isn't delayed.
- A short approach road feeding the main road at a joint: the side-road car still sees a fast car on the road before it.
- All-way stop: cars leave in the order they stopped; two cars stopping together, the one on the right goes first; four at once, the deadlock breaker lets them all through.
- Yield: a car with no traffic around crosses without stopping; with traffic, it stops and waits.
- Left turn vs oncoming: the left turner waits for a 4.1 s gap, then goes. With inconsideration 100 it waits in the box: oncoming cars keep flowing past it, cross traffic waits for it, and the car behind it moves up to the line; with inconsideration 0 it always waits at the line.
- With default drivers on all three test maps for 5,000 ticks: no overlaps, every car that should leave does, and aggressive drivers' average wait at a stop is shorter than inexperienced drivers'.
- Same seed gives the same positions after 2,000 ticks.

---

## 8. Not in this milestone

- Traffic lights, right on red, clearing the box on yellow, blocking the box by inconsiderate drivers (milestone 7).
- Roundabouts (milestone 8).
- Running a stop sign outright, and distracted drivers missing a stop sign (crash causes; milestone 9).
- Undo for sign edits (milestone 10, with all other undo).
- Signs in the middle of a road or at a diverge; crosswalks (a stop at a joint is where one will go).
- Default control for new intersections in Settings… (PLAN keeps new intersections uncontrolled).

---

## 9. Assumptions (all confirmed, 2026-12-19)

1. ✅ **Confirmed (2026-12-19): Signs belong to approaches** (the end of a road driving into an intersection), stored on the road like turn pockets. An all-way stop is just every approach having a stop sign; there's no separate per-Node control setting (section 4.1).
2. ✅ **Confirmed (2026-12-19), changed by Richard: Signs at intersections, joints and merges**, not at diverges or mid-road. They stay when a 3-way stop loses a road (the joint keeps its signs) and only disappear when the Node becomes a road end or a diverge. At a merge, signs override the built-in "main road first" priority. Signs at joints also prepare for crosswalks later.
3. ✅ **Confirmed (2026-12-19): Ranks**: no sign above yield above stop. A yield-sign car gives way to unsigned traffic; a stop-sign car gives way to both (section 4.2).
4. ✅ **Confirmed (2026-12-19), changed by Richard: All-way stop**: first to complete their stop goes first; cars that stopped within the driver's "same time" window go car-on-the-right first, and of two opposite cars the left turner waits. When all four stop at once (deadlock), the car with the highest aggression + impatience goes first, instead of the longest waiter. Richard: the same rule replaces the longest waiter at uncontrolled intersections too.
5. ✅ **Confirmed (2026-12-19): Main roads at a signed junction drive at road speed** (only the turn's curve slows them); uncontrolled junctions keep the 15 mph cap (section 4.4).
6. ✅ **Confirmed (2026-12-19): Gap acceptance**: base gaps 4.1 s (left from the main road), 6.2 s (right from a stop/yield), 6.5 s (straight across), 7.1 s (left from a stop/yield), times the driver's GapFactor; the gap is judged once and hesitation eats into it, so slow and indecisive drivers miss gaps (section 4.3).
7. ✅ **Confirmed (2026-12-19): Looking upstream**: a waiting driver sees every car within the gap distance whose route goes through the conflicting connector, across joints and nearby intersections, including cars turning onto the main road there.
8. ✅ **Confirmed (2026-12-19): Unprotected left turns use gap acceptance at uncontrolled intersections too**, replacing milestone 3's first come, first served for the left-vs-oncoming pair only (PLAN 4.0 says left turns yield to oncoming traffic there).
9. ✅ **Confirmed (2026-12-19), changed by Richard: Where left turners wait** depends on inconsideration: `random() < inconsideration / 100`, rolled once per wait, pulls the car into the intersection to wait (blocking cross traffic but not oncoming); otherwise it waits at the stop line (section 4.5).
10. ✅ **Confirmed (2026-12-19), changed by Richard: Stops depend on personality.** Stop speed = 0.5 mph + 3·aggression + 3·intoxication + 20·(rule breaking − 0.5, above 50), at most 12 mph, within 10 ft of the line; stop pause = reaction time + 2 s·indecision + 1 s·inexperience − 0.5 s·aggression, at least 0.3 s, replacing the plain hesitation at stop signs (section 4.6). Stopping short or past the line is left for crosswalks and accidents.
11. ✅ **Confirmed (2026-12-19), merged into item 10: Rolling stops**: a stop speed of 3 mph or more means rolling: no pause, still yielding by gap acceptance. Nobody runs a stop sign outright until accidents (milestone 9).
12. ✅ **Confirmed (2026-12-19): Personality columns** as in section 4.6: GapFactor 1 − 0.4·aggression (Richard: 0.4, was 0.3) + 0.3·inexperience + 0.2·slow reaction (at least 0.6), intoxication misjudges gaps by up to ±40% (rolled once per junction). Distraction and unfamiliarity have no new effect here. A first guess to tune by watching, like milestone 5's table.
13. ✅ **Confirmed (2026-12-19): UI** (section 6): Stop sign and Yield sign tools after Speed limit (click a road end to sign that approach, click a Node for every approach, click again to remove, tool stays active); Node Properties for intersections, joints and merges with Control, one row per approach named by 8-point compass direction and road id, a hover highlight on the map (Richard), All-way stop and Clear signs; red octagon plus stop bar, yield triangle plus dashed line; Car Properties gains the new Doing states, gap needed and stop speed / pause.
14. ✅ **Confirmed (2026-12-19): A road added to an all-way stop gets a stop sign**, so it stays all-way; added to any other junction, the new approach has no sign.
15. ✅ **Confirmed (2026-12-19), changed by Richard: Map format reset to 1.** Signs are stored on the roads (`signAtA` / `signAtB`, left out when none). No maps have been saved yet, so all formats merge into the current one as format 1 and all backward-compatibility code is dropped.

---

## 10. As built (2026-12-19)

Built as planned, with these differences. 163 Core tests pass (137 before), no build warnings; checked in the running game (sign tools, ghosts, stop bars and yield lines, Node Properties approaches, Car Properties lines).

**Junction rules (Simulation)**
- **"Nobody drives into a car already in the junction" now looks at time.** A car committed to (or on) a conflicting connector is driven past only if it will be clear of it (rear out, speeding up as hard as it can, to the connector's speed) 0.5 s before this car reaches the line, or this car will be through before it arrives. Without this, main-road cars at road speed decide about 80 m out (5 s) and braked for every side car that had taken a proper gap.
- **Don't block the box** counts how far the last car on the exit lane will have moved by the time this car reaches the line, and no longer counts a car that is already on the exit lane twice. Before, a fast main-road car "waited for room" behind the car just ahead of it.
- **Gap acceptance ignores cars waiting at a line** upstream. They reserve before they go, and the junction rule protects the crossing car. Between equal ranks (a left turn and oncoming traffic) it also ignores a waiting front car of the conflicting lane and everything behind it; without this a left turner could wait forever on an oncoming car that was itself waiting.
- **Fixed 2026-12-20 (was the "known, expected bug")**: a car at a stop or yield sign now counts a waiting main-road car at the front of the conflicting lane (it goes the moment its way clears), unless that car waits for room in a different lane. Before, the whole yield queue poured in behind the first car that forced its way in, and Richard's manual roundabout locked its outer ring lane within ~3 minutes. Also: no lane change into the gap in front of a car committed to the junction, and a committed car lets no merger in (either left the junction held by a car stuck behind another). Test: `JunctionControlTests.RoundaboutQueuesAtYieldSignsDoNotLockTheRing`.
- A stop approach's front car brakes for the line from any distance (not only from its decision distance), so it slows smoothly.
- The **stop pause is the hesitation** at stop approaches (one mechanism): it runs once the way is clear, so a driver who stopped and then had to wait for a gap pauses again before going. Rollers (stop speed 3 mph or more) don't pause.
- **Pull into the box**: a box waiter blocks every conflicting path except the oncoming ones it waits for. It stops 2.5 m short of the first oncoming path and doesn't hesitate again in the box.
- `Connector.Sign` is set at joints and merges too (section 5 said None there); that is how merges' signs override "main road first" and how a stop at a joint stops cars.

**Map file**: format 1 requires the `signs` and `drivers` lists, and `drivers` must list every trait once. Road ends saved without values still get defaults (that is `Normalize`, not old-format code).

**UI**
- Node Properties now says **Merge** or **Diverge** instead of "Merge / diverge".
- "Doing:" turns every state into words ("Stopping at sign", "Waiting for gap", "Waiting to merge", …), not only the two new ones.
- Clicking a stop or yield sign with Select picks its Node, so pressing a sign and dragging moves the Node, as pressing the Node does.
- New `RoadCurve.TAt(distance)` in Core, so Godot can place junction signs without reaching into `Polyline`.

**Tests**
- New `JunctionControlTests` (12). The all-way stop test allows up to 4% of cars to be passed over: a car that is yielding to a third car can be passed by a later one (`shortcut:` comment in the test).
- Test traffic is lighter than first planned (main road 8 cars/min each way). With traits off drivers accelerate gently (35% of the car's best), so a busier main road leaves side roads almost no gaps; that is realistic, not a fault.
- Existing tests changed by the new rules: the busy four-way test allows a box waiter beside the oncoming traffic it waits for; the unfamiliar-drivers test expects 700 arrivals instead of 800, since left turns now yield to oncoming traffic at uncontrolled intersections; the old-format map tests are replaced by format-1 tests.
- Not written as their own tests: the exact tie-to-the-right case at an all-way stop, and "the car behind a box waiter moves up". The plan's "main road isn't delayed" is tested as "main-road cars never wait at the junction and stay above 15 mph".
