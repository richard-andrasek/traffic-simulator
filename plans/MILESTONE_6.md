# Milestone 6: Junction control (signs only)

From [PLAN.md](PLAN.md), section 10:

> **Junction control (signs only)**: stop signs, yield signs, all-way stop (with the car-on-the-right tie rule), unprotected left turns yielding to oncoming traffic. No traffic lights yet.

Until now every intersection was uncontrolled: first come, first served, with yield-to-the-right only for cars arriving within about 2 s of each other (MILESTONE_3 section 5, Richard's rule of 2026-12-15). This milestone lets you put a **stop sign** or a **yield sign** on any approach to an intersection. That gives the three everyday US junctions: the **two-way stop** (side roads stop, the main road drives through at speed), the **yield** (side road slows and gives way) and the **all-way stop** (everyone stops, first stopped goes first, ties to the car on the right). Drivers on the minor roads wait for a **gap** in the main-road traffic, and the size of gap they accept, whether they really stop, and how long they hesitate come from the personality scores rolled in milestone 5 (rule breaking, aggression, inexperience, slow reaction, intoxication, indecision, inconsideration). Left turns yield to oncoming traffic by the same gap rule.

Traffic lights come next (milestone 7), roundabouts in milestone 8, accidents in milestone 9.

> **Assumptions to confirm** are marked **[A]** and collected in section 9, one per item, for Richard to confirm one by one. The UI of section 6 is a proposal: it is described back to Richard there and is not settled until he confirms it (section 9, item 13).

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
- [ ] **Unprotected left turns** wait at the line for a gap in oncoming traffic, on main roads and at uncontrolled intersections **[A]** (section 4.5).
- [ ] Drivers differ visibly: aggressive drivers take smaller gaps, novices and slow drivers wait for bigger ones, indecisive drivers let good gaps go by, drunk drivers sometimes misjudge one (the main-road car then brakes; accidents are still off).
- [ ] Car Properties shows the new "Doing:" states (stopping at a stop sign, waiting for a gap) and the driver's **gap needed** (section 6.4).
- [ ] Signs follow their road when it's split, merged, reversed or retyped, and disappear when their Node stops being an intersection (section 5).
- [ ] Save and load keep the signs (map format 5). Milestone 2 to 5 map files still open, with every intersection uncontrolled.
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
│   │   ├── RoadNetwork.cs               Normalize drops signs at Nodes that aren't intersections
│   │   └── LaneGraph.cs                 Connector.Sign, priority approaches skip the 15 mph cap, Into(lane), left-across-oncoming pairs
│   ├── Editing\NetworkEditor.cs         SetJunctionSign, SetAllApproaches; split / merge / reverse carry signs; new road joins an all-way stop
│   ├── Geometry\MarkingLayout.cs        stop bars and yield lines
│   ├── Simulation\
│   │   ├── Personality.cs               + GapFactor, GapError, RollingStopSpeed
│   │   ├── Car.cs                       + StopDone, GapJudgement; CarActivity + StoppingAtSign, WaitingForGap
│   │   └── Simulation.cs                StopLine / MustWait: sign ranks, full stops, gap acceptance
│   └── Persistence\MapFile.cs           format 5: signAtA / signAtB on roads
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

### 4.1 Signs belong to approaches **[A]**
A sign controls one **approach**: the traffic on one road driving into one intersection Node. It is stored on the road end, like turn pockets (`Road.SignAtA` / `SignAtB`), so a sign covers every lane of that approach, pockets included. A Node's control is just the set of its approaches' signs; there is no separate "control type" to keep in step:

| Approaches | Shown as |
|---|---|
| No signs | Uncontrolled (milestone 3 rules, unchanged apart from section 4.5) |
| Every approach Stop | All-way stop |
| Anything else | Signs on *n* of *m* approaches (a two-way stop is the common case) |

Signs only go on approaches into **intersections** (3+ roads that aren't a merge or diverge, `NodeKind.Intersection`) **[A]**. Joints and merges already have their own rules. A one-way road leaving a Node has no approach there, so it gets no sign.

### 4.2 Who gives way to whom
Each connector through an intersection takes the **rank** of its approach: **no sign** (priority) above **yield** above **stop** **[A]**. For two conflicting connectors (they cross, or end in the same lane; MILESTONE_3's conflicts):

| Ranks | Rule |
|---|---|
| Other car's rank is **higher** | **Gap acceptance** (section 4.3): wait until no higher-rank car will reach the junction within the gap this driver needs. |
| Other car's rank is **lower** | Don't wait for it. |
| **Same rank, no sign or yield** | Milestone 3's uncontrolled rules: first come, first served, priority (yield to the right, left turns yield) only within the driver's "same time" window. Except a left turn against oncoming traffic, section 4.5. |
| **Same rank, stop** (all-way stop) | The same rules, but a car's arrival is **when it completed its stop**, not when it reached the line. Two cars that stopped within the driver's "same time" window (2 s × (1 − inconsideration), from milestone 5) go **car on the right first**; for two opposite cars, the **left turner waits**. Otherwise first stopped, first to go. |

Unchanged from milestone 3 and still applying to everyone, the main road included:
- Nobody drives into a car **already in** the junction (on or committed to a conflicting connector). With accidents off this is the backstop: if a side-road driver misjudges a gap, the main-road car brakes for it.
- **Don't block the box**: wait if the whole car won't fit on the exit lane.
- **Deadlock breaker**: after 5 s, the longest waiter goes. Needed at all-way stops where four cars stop together.

### 4.3 Gap acceptance
A car that must give way looks at each higher-rank conflicting lane and finds the **nearest car heading for that conflicting connector**, including cars further back on the roads feeding that lane when the lane itself is short (it walks back through the connectors into the lane until it has covered the gap at the road's speed) **[A]**. Its **arrival** is distance to its line ÷ its speed (milestone 3's estimate). The waiting driver goes only when every such arrival is later than its **gap needed**:

**gap needed = base gap for the movement × GapFactor × (1 + GapJudgement)**

| Movement | Base gap | |
|---|---|---|
| Left turn from a priority road across oncoming traffic | 4.1 s | |
| Right turn from a stop or yield | 6.2 s | About the US Highway Capacity Manual's base critical gaps for cars at two-way stops **[A]** |
| Straight across from a stop or yield | 6.5 s | |
| Left turn from a stop or yield | 7.1 s | |

- **GapFactor** (personality, section 4.6): aggressive drivers take smaller gaps, novices and slow drivers bigger ones.
- **GapJudgement**: a random misjudgment, rolled **once per junction** (so the driver doesn't flicker between go and wait) from ±GapError; only intoxication gives an error. A drunk driver may pull out in front of a car that is too close; with accidents off, that car brakes for them (section 4.2).
- **Hesitation eats into the gap**: the gap is judged when the way first looks clear; the driver then hesitates (milestone 5: reaction time + 2 s × indecision) and needs `gap needed − time already hesitated` to still be there when they go. A slow or indecisive driver who hesitates past the end of a gap has missed it and waits for the next one. That is PLAN 5.1's "may let several acceptable gaps pass" without a new rule.

### 4.4 Stop and yield approaches
**Stop sign**
- The front car on a stop approach always treats the line as a stop line until it has **completed its stop**: speed under 0.5 mph within 10 ft of the line **[A]**. It then counts as waiting (`WaitingSince`), so milestone 5's **hesitation** gives the pause after the stop; there's no separate "stop for 1 s" rule.
- Then the ranks of section 4.2 decide when it goes.
- **Rolling stops** (rule breaking): a driver with rule breaking above 50 counts the stop as completed below their **rolling stop speed**, up to 10 mph at rule breaking 100 **[A]**. They still yield by gap acceptance; they just don't wait for zero. Nobody runs a stop sign outright in this milestone (that's a crash cause; milestone 9).
- Each car behind stops again when it reaches the line (only the front car decides, as today).

**Yield sign**
- Cars slow to the junction speed (the 15 mph cap uncontrolled intersections already use) and go without stopping if the gap is there; if not, they stop at the line and wait like at a stop, without needing to have stopped first.

**Priority approaches** (no sign, at an intersection where some other approach has a sign) drive through at their road's speed, slowed only by the curve of their turn (0.25 g), not by milestone 3's 15 mph cap **[A]**. Uncontrolled intersections (no signs at all) keep the 15 mph cap.

### 4.5 Unprotected left turns **[A]**
A left turn whose conflicting car comes from the **opposite** approach (milestone 3's "within 30° of opposite") and goes straight or right uses **gap acceptance** (4.1 s base) instead of first come, first served. It applies on priority roads at signed intersections and, if confirmed, also at **uncontrolled** intersections (PLAN 4.0 says left turns yield to oncoming traffic there). That changes milestone 3's rule for this one pair: today a left turner that arrived more than 2 s before an oncoming car goes first. At an all-way stop the left turner instead follows the all-way rules (first stopped goes first; it only waits on a tie).

The left turner waits **at the stop line**, not pulled forward into the intersection **[A]**. Waiting in the box (and clearing on yellow) comes with lights in milestone 7, where it matters most.

### 4.6 Personality
Three new columns in `Personality.Params` (MILESTONE_5 section 4.4), read as 0 to 1. Values for a driver at the default weights in the last column:

| Parameter | Formula | Default driver |
|---|---|---|
| GapFactor | 1 − 0.3·Aggression + 0.3·Inexperience + 0.2·Slow reaction, at least 0.6 | 1.04 |
| GapError | 0.4·Intoxication (judgment off by up to ±40% at 100) | 0 |
| RollingStopSpeed | 10 mph × 2·(Rule breaking − 0.5), only above 50 | 0 (full stop) |

"Aggression" is the effective aggression, so a frustrated, impatient driver at a busy stop sign takes smaller gaps the longer they wait, as PLAN 5.1 intends. Inconsideration already sets the "same time" window and so how readily a driver waves others on at an all-way stop; indecision and slow reaction already set hesitation. Distraction and unfamiliarity have no new effect here.

---

## 5. Traffic.Core

### `Road` and `RoadNetwork`
- `enum JunctionSign { None, Yield, Stop }` next to `Pockets`.
- `Road.SignAtA`, `SignAtB`, and `SignInto(nodeId)`, like the pockets.
- `RoadNetwork.Normalize` sets a sign to `None` on any road end whose Node isn't an intersection, the same place pockets are dropped. A one-way road keeps a sign only at the Node it drives into.

### `NetworkEditor`
| Command | Does |
|---|---|
| `SetJunctionSign(network, roadId, nodeId, sign)` | One approach. Refused if the Node isn't an intersection or the road doesn't drive into it. |
| `SetAllApproaches(network, nodeId, sign)` | Every approach into the Node (All-way stop, Clear signs, a tool click on the Node). |

Existing commands carry signs the way they carry pockets: a split keeps each sign at its end; merging two roads at a joint keeps each far end's sign; reversing a one-way road moves its sign to the end it now drives into (it would otherwise sit on the end traffic leaves by; reversing drops it if that end isn't an intersection); retyping keeps signs. **A road added to an all-way stop** gets a stop sign too, so the junction stays all-way **[A]**.

### `LaneGraph`
- `Connector.Sign`: its approach's sign (None for joints and merges).
- At an intersection with at least one sign, connectors from **no-sign** approaches keep only their curve speed limit, not the 15 mph cap.
- `Into(LaneId)`: connectors that lead into a lane, for looking upstream (section 4.3).
- `OppositeLeft(a, b)`: true when `a` is a left turn and `b` comes from the opposite approach and isn't one; precomputed with the conflicts (section 4.5).

### `Car`
| Member | Meaning |
|---|---|
| `bool StopDone` | Completed the stop at this junction's stop sign; cleared on committing. |
| `float? GapJudgement` | This junction's misjudgment, rolled from the drivers' random stream on the first check; cleared on committing. |

`CarActivity` gains `StoppingAtSign` and `WaitingForGap` (gap acceptance; `Yielding` stays for the first-come rules and the "car already in the junction" rule).

### `Simulation`
- `StopLine`: on a stop approach, if not `StopDone`, return the distance to the line (Doing: Stopping at stop sign); set `StopDone` and `WaitingSince` when the stop condition of section 4.4 is met. Then call `MustWait` as today.
- `MustWait`, per conflicting connector, in this order: "car already in the junction" (as now); then by rank: lower rank → skip; higher rank, or `OppositeLeft` at a non-stop approach → gap acceptance over the cars heading for it (section 4.3); same rank → the existing first-come rules, with arrival = stop time when both are stop approaches. The deadlock breaker and "no room" stay where they are.
- The gap needed shrinks with time already hesitated (`ClearSince`).
- `Personality.Params` gains the three values of section 4.6.

### `MapFile`: format 5
```json
"roads": [ { "id": 3, "a": 1, "b": 2, …, "signAtB": "Stop" } ]
```
- Written by name, left out when `None`.
- Formats 1 to 4 load with no signs (every intersection uncontrolled).
- Load checks: known sign names. A sign at a Node that isn't an intersection is dropped by `Normalize`, as pockets are.

---

## 6. Traffic.Godot (UI proposed, to confirm with Richard)

This is the UI as I'd build it, described back for Richard to confirm or change before it's treated as settled (section 9, item 13).

### 6.1 Sign tools
Two new buttons in the left toolbar after **Speed limit**: **Stop sign** and **Yield sign** (PLAN 8.3 lists "stop/yield sign" tools there).

- **Click a road** near an intersection: that sign goes on the approach into the nearer intersection end of the road (if only one end is an intersection, that one). A ghost sign shows where it will go; over a road with no intersection end the ghost is red and nothing happens.
- **Click an intersection Node**: that sign on **every** approach. With the Stop tool that's an all-way stop.
- **Click an approach that already has this sign**: removes it (the tool toggles).
- Unlike the Speed limit tool, the tool **stays active** after a click, since a two-way stop needs two clicks; Esc or Select leaves it.

### 6.2 Node Properties for an intersection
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
- One row per road that drives into the Node, named by the compass direction it comes from (up on screen is north) and its road id; the choice is None / Yield / Stop.
- **Control** reads Uncontrolled, All-way stop, or Signs on *n* of *m*.
- Clicking a stop or yield sign on the map with Select opens this panel for its Node (signs themselves have no panel).

### 6.3 Drawing
- **Stop**: a red octagon with a white border beside the right edge of the approach, just before the line (larger than life, like speed signs, hidden at far zoom like them), and a solid white **stop bar** across the approach's lanes.
- **Yield**: a white triangle with a red border, point down, in the same place, and a **dashed** white line across the lanes.
- Stop bars and yield lines come from `MarkingLayout` in Core, like every other marking; the signs' positions are computed the way speed signs' are.

### 6.4 Car Properties
- **Doing:** gains "Stopping at stop sign" and "Waiting for a gap".
- The driver section gains one line, **Gap needed ×1.04** (the GapFactor), and, only for rule breakers above 50, **Rolls stops at 6 mph**.

---

## 7. Task order

1. `JunctionSign`, `Road.SignAtA/B`, `Normalize`, `SetJunctionSign`, `SetAllApproaches`, carrying signs through split / merge / reverse / retype, the all-way rule for new roads. Tests.
2. `MapFile` format 5, with tests.
3. `LaneGraph`: `Connector.Sign`, no 15 mph cap for priority approaches, `Into`, `OppositeLeft`. Tests.
4. Stop signs: full stop, `StopDone`, rolling stops; all-way stop ordering by stop time.
5. Ranks and gap acceptance (with upstream look-back and hesitation eating the gap); yield signs.
6. Unprotected left turns by gap acceptance.
7. `Personality` columns; `GapJudgement`.
8. Godot: sign tools, ghost, toggling; sign and marking drawing; picking a sign opens its Node.
9. Node Properties approaches, All-way stop and Clear signs; Car Properties lines.
10. Walk through section 1 on a test map (a busy main road with two-way stops, an all-way stop grid, a T with a yield), watching a few extreme drivers. Leave committing to Richard.

### Tests
`NetworkEditorTests`: a sign only goes on an approach into an intersection; deleting a road so the Node becomes a joint drops its signs; split and merge keep the signs at their ends; reversing a one-way road moves its sign; a road added to an all-way stop gets a stop sign, one added to a two-way stop doesn't.

`LaneGraphTests`: connectors take their approach's sign; at a two-way stop the main road's straight connector has no 15 mph cap while at an uncontrolled junction it does; `OppositeLeft` is set for left vs oncoming straight and not for left vs left.

`MapFileTests`: signs round-trip; format 4 files load with none; an unknown sign name throws `InvalidDataException`.

`PersonalityTests`: the three new columns at all 0 and all 100; rolling stop speed is 0 up to rule breaking 50.

`JunctionControlTests` (scenarios, all traits off unless said):
- A lone car at a stop sign on an empty map reaches speed 0 at the line before crossing; with rule breaking 100 it doesn't stop on an empty map, but still waits when a main-road car is close.
- Two-way stop: main-road cars never slow below their curve speed for the junction; a side-road car never commits when a main-road car will arrive within its gap; with steady main-road traffic at short spacing, side-road cars wait and the main road isn't delayed.
- A short approach road feeding the main road at a joint: the side-road car still sees a fast car on the road before it.
- All-way stop: cars leave in the order they stopped; two cars stopping together, the one on the right goes first; four at once, the deadlock breaker lets them all through.
- Yield: a car with no traffic around crosses without stopping; with traffic, it stops and waits.
- Left turn vs oncoming: the left turner waits for a 4.1 s gap, then goes.
- With default drivers on all three test maps for 5,000 ticks: no overlaps, every car that should leave does, and aggressive drivers' average wait at a stop is shorter than inexperienced drivers'.
- Same seed gives the same positions after 2,000 ticks.

---

## 8. Not in this milestone

- Traffic lights, right on red, waiting in the box for a left turn, blocking the box by inconsiderate drivers (milestone 7).
- Roundabouts (milestone 8).
- Running a stop sign outright, and distracted drivers missing a stop sign (crash causes; milestone 9).
- Undo for sign edits (milestone 10, with all other undo).
- Signs on joints, merges and mid-road (e.g. a yield at a ramp merge: merges already make the ramp give way).
- Default control for new intersections in Settings… (PLAN keeps new intersections uncontrolled).

---

## 9. Assumptions to confirm

For Richard, one at a time.

1. **Signs belong to approaches** (the end of a road driving into an intersection), stored on the road like turn pockets. An all-way stop is just every approach having a stop sign; there's no separate per-Node control setting (section 4.1).
2. **Signs only at intersections** (3+ roads, not merges, diverges or joints). They disappear when a Node stops being an intersection.
3. **Ranks**: no sign above yield above stop. A yield-sign car gives way to unsigned traffic; a stop-sign car gives way to both (section 4.2).
4. **All-way stop**: first to complete their stop goes first; cars that stopped within the driver's "same time" window go car-on-the-right first, and of two opposite cars the left turner waits; milestone 3's deadlock breaker stays.
5. **Main roads at a signed junction drive at road speed** (only the turn's curve slows them); uncontrolled junctions keep the 15 mph cap (section 4.4).
6. **Gap acceptance**: base gaps 4.1 s (left from the main road), 6.2 s (right from a stop/yield), 6.5 s (straight across), 7.1 s (left from a stop/yield), times the driver's GapFactor; the gap is judged once and hesitation eats into it, so slow and indecisive drivers miss gaps (section 4.3).
7. **Looking upstream**: a waiting driver also sees main-road cars on the roads feeding a short approach, not only on the approach itself.
8. **Unprotected left turns use gap acceptance at uncontrolled intersections too**, replacing milestone 3's first come, first served for the left-vs-oncoming pair only (PLAN 4.0 says left turns yield to oncoming traffic there). The alternative is to keep milestone 3's rule at uncontrolled junctions and use gaps only at signed ones.
9. **Left turners wait at the stop line**, not in the intersection; waiting in the box comes with lights (section 4.5).
10. **Full stop** means under 0.5 mph within 10 ft of the line; the pause after it is milestone 5's hesitation, with no extra fixed wait (section 4.4).
11. **Rolling stops**: only drivers with rule breaking above 50, rolling at up to 10 mph at 100, still yielding by gap acceptance. Nobody runs a stop sign outright until accidents (milestone 9).
12. **Personality columns** as in section 4.6: GapFactor 1 − 0.3·aggression + 0.3·inexperience + 0.2·slow reaction (at least 0.6), intoxication misjudges gaps by up to ±40% (rolled once per junction). Distraction and unfamiliarity have no new effect here. A first guess to tune by watching, like milestone 5's table.
13. **UI** (section 6), to confirm or change:
    - Two new left-toolbar tools, **Stop sign** and **Yield sign**, after Speed limit.
    - Click a road near an intersection to sign that approach; click the Node to sign every approach; click a signed approach again to remove the sign. The tool stays active until Esc or Select.
    - Intersection Node Properties shows **Control** (Uncontrolled / All-way stop / Signs on n of m), one row per approach ("From north (road 3)") with a None / Yield / Stop dropdown, and **All-way stop** and **Clear signs** buttons. Clicking a sign on the map opens its Node's panel.
    - Drawing: red octagon plus solid white stop bar; red-and-white downward triangle plus dashed white line.
    - Car Properties: "Stopping at stop sign" and "Waiting for a gap" in Doing, plus a "Gap needed ×1.04" line and, for strong rule breakers, "Rolls stops at N mph".
14. **A road added to an all-way stop gets a stop sign**, so it stays all-way; added to any other junction, the new approach has no sign.
15. **Map format 5** stores the signs on the roads; older maps open with every intersection uncontrolled.
