# Milestone 7C: Actuated and flashing lights, hardening

From [PLAN.md](PLAN.md), section 10, milestone 7, steps 7 to 9:

> 7. **Actuated mode**: detectors on approaches; extend green up to max, skip phases with no demand.
> 8. **Flashing modes**: flashing red (behaves as all-way stop) and flashing yellow (caution).
> 9. **Edge cases and tests**: lights on roads of different widths and lane counts, editing roads while a light runs (the plan regenerates safely), deleting a light back to signs, and scenario tests checking no conflicting greens ever overlap.

Builds on [MILESTONE_7A.md](MILESTONE_7A.md) and [MILESTONE_7B.md](MILESTONE_7B.md). Background in [US_TRAFFIC_LIGHTS.md](US_TRAFFIC_LIGHTS.md), sections 2, 4, 5 and 5c.

After 7C a light can run like most US lights do: **actuated**, with detectors at the stop lines that stretch a green while cars keep coming, end it when they stop, and skip a left arrow nobody needs. A light can also **flash** (red for an all-way stop, yellow for caution). A **conflict monitor** watches every light like the safety box in a real cabinet, and removing a light gives the intersection its old signs back.

> Assumptions are collected in section 9 and await Richard, one at a time.

---

## 1. Done when

- [ ] `dotnet build` builds all three projects with no errors or warnings, and `dotnet test` passes.
- [ ] Each light has a **mode**: Fixed time, Actuated or Flashing (section 4.1).
- [ ] **Actuated**: every approach lane has a presence detector at its stop line (drawn at near zoom). A phase runs at least its minimum green, extends while cars keep arriving, **gaps out** when they stop, **maxes out** at its maximum, and is **skipped** when nobody is waiting for it (section 4.2).
- [ ] The main phase is on **recall** by default, so with no side traffic it rests in green ("semi-actuated"); a side car is served within the main phase's maximum green plus clearance (section 4.2).
- [ ] **Flashing**: each approach flashes red (stop, then go by the all-way stop rules) or yellow (go with no stop); the default is yellow for the main road, red for the others (section 4.3).
- [ ] The **conflict monitor** checks every tick that no two conflicting movements are allowed together (a permissive left with its oncoming traffic is fine); on a conflict the light switches to all-red flash and Node Properties shows the fault (section 4.4).
- [ ] Removing a light restores the signs the approaches had before it was placed (section 4.5).
- [ ] Editing roads while a light runs never leaves it in a bad state: it goes to 2 s all-red and restarts from the first phase (sections 4.5, 7A section 4.3).
- [ ] New lights are created **Actuated** (section 4.1).
- [ ] Save and load keep mode, actuated times, recalls and flash colors; maps saved in 7A and 7B still load.
- [ ] Same seed, same map: same traffic every time. With accidents off, cars never overlap.

---

## 2. Tools

Nothing new.

---

## 3. Folder layout

New and changed files only.

```
E:\Projects\Traffic\
├── plans\MILESTONE_7C.md
├── Traffic.Core\
│   ├── Network\Signal.cs               + SignalMode, per-phase MinGreen / MaxGreen / Passage / Recall, per-approach FlashColor,
│   │                                     signs saved when the light was placed
│   ├── Editing\NetworkEditor.cs        SetSignalMode, removing a light restores signs
│   ├── Geometry\MarkingLayout.cs       detector outlines
│   ├── Simulation\
│   │   ├── SignalController.cs         actuated logic, flashing, conflict monitor
│   │   ├── Detectors.cs                new: presence per approach lane, read from car positions each tick
│   │   └── Simulation.cs               flashing red = stop-sign rank, flashing yellow = no sign
│   └── Persistence\MapFile.cs          mode, actuated settings, flash colors, saved signs (format stays 1)
├── Traffic.Core.Tests\
│   ├── ActuatedTests.cs                new
│   ├── ConflictMonitorTests.cs         new: monitor, random-edit fuzz
│   └── SignalTests.cs, TrafficLightTests.cs, NetworkEditorTests.cs, MapFileTests.cs   grow
└── Traffic.Godot\
    ├── UI\LeftToolbar.cs               mode choice, fault notice
    ├── UI\PhaseEditor.cs               min / max / passage / recall rows; flash colors
    └── Views2D\RoadsView.cs            detectors, flashing heads
```

---

## 4. Rules

### 4.1 Modes
- **Fixed time**: 7A and 7B as they are.
- **Actuated**: section 4.2.
- **Flashing**: section 4.3.
- New lights start **Actuated**, the most common kind in the US. Fixed time stays for anyone who wants a light that's predictable to watch.

### 4.2 Actuated
- **Detectors**: one presence zone per approach lane, from the stop line back 40 ft. A detector is "occupied" when any part of a car is on it. No advance detectors and no detector placing: zones are generated with the lanes. Pocket lanes get their own, so a left arrow is called only by cars in the pocket.
- A phase is **called** when a detector of one of its allowed movements' lanes is occupied while the movement is red.
- Per phase: **min green**, **passage time**, **max green**, **recall**.

| Phase | Min green | Max green | Passage |
|---|---|---|---|
| Main through | 10 s | 50 s | 2 s |
| Other through | 5 s | 30 s | 2 s |
| Protected left | 4 s | 20 s | 2 s |

- A running phase:
  - holds at least its min green;
  - after that, **gaps out** when all its detectors have been empty for the passage time **and** another phase is called;
  - **maxes out** at max green if another phase is called (the max timer starts when a conflicting call arrives, as in real controllers);
  - otherwise **rests** in green.
- Next phase: the next one in order that is called or on recall; phases with neither are **skipped**.
- **Recall**: None, Min (comes up every cycle for at least its min green) or Max (always runs to max green, so it behaves fixed-time). Default: Min for the main phase, None for the others: semi-actuated.
- A permissive left inside a through phase doesn't call or hold anything by itself; its protected arrow phase is called by its pocket detector.
- Yellow and all-red are the same as in fixed time.

### 4.3 Flashing
- Each approach flashes **red** or **yellow** (one lamp blinking once a second, the others dark).
- **Flashing red**: every movement of that approach follows the stop-sign rules (milestone 6): full stop, then gap acceptance; all-red flash is an all-way stop, including its ordering and deadlock breaker.
- **Flashing yellow**: the approach drives as if unsigned (rank None) at road speed, with left turns yielding to oncoming traffic. Its drivers don't stop.
- Default flash colors: yellow on the main pair, red on the others, the common late-night pattern. Editable per approach.
- Switching a running light to Flashing happens at once; switching from Flashing to Fixed or Actuated starts with 2 s all-red, then the first phase.

### 4.4 Conflict monitor
- Independent of the controller: every tick it reads the indications the controller actually shows and checks them against the lane graph's conflict table, with one allowed exception: a permissive left and its oncoming straight or right.
- On a conflict: the light goes to **all-red flash** (an all-way stop) and stays there. Node Properties shows "Fault: From N left and From E through green together", and any edit to the plan or the mode clears it.
- In a correct build it never trips; it's a safety net for bugs in the controller or the editor, and a check that the fuzz tests use.

### 4.5 Removing a light and editing roads
- Placing a light saves the signs its approaches had; **removing the light restores them** (approaches that didn't exist then get none). A light placed on a Node that had no signs leaves it uncontrolled.
- Any road edit at a signalized Node: the plan is reset to automatic when its movements change (7B section 4.5), actuated settings and flash colors reset with it, and the light goes to 2 s all-red, then restarts from the first phase.
- Roads of different widths and lane counts: nothing new to build. All-red already uses the width across (7A), detectors are per lane, and lane matching is milestone 4's. Covered by tests.

---

## 5. Traffic.Core

### `Signal.cs`
- `SignalMode { Fixed, Actuated, Flashing }`; per phase `MinGreen`, `MaxGreen`, `Passage`, `Recall { None, Min, Max }`; per approach `FlashColor { Red, Yellow }`; `SavedSigns`.
- Automatic plan fills actuated values (section 4.2) and flash colors (section 4.3).

### `Detectors` (new)
- For each signalized Node: presence per approach lane, computed each tick from cars on the last 40 ft of the lane. Read-only for the controller.

### `SignalController`
- Actuated state: phase timers, last-occupied time per detector, calls, max timer.
- Flashing: every movement reports FlashingRed or FlashingYellow.
- `Monitor()` after each step: section 4.4.

### `Simulation`
- Flashing red: connector treated as `JunctionSign.Stop`; flashing yellow: as `JunctionSign.None`. Everything else from milestone 6 applies unchanged.

### `NetworkEditor`
- `SetSignalMode`, `SetFlashColor`; removing a light restores `SavedSigns`.

### `MapFile`
- `signal` gains `mode`, per phase `minGreen`, `maxGreen`, `passage`, `recall`, per approach `flash`, and `savedSigns`. Missing values take the automatic defaults, so 7A and 7B files load. Format stays 1.

---

## 6. Traffic.Godot

### 6.1 Node Properties
- **Control: Traffic light** now has a **Mode** drop-down: Fixed time / Actuated / Flashing.
- The live line shows actuated state: "Phase 2 green, 14 s (gap out in 1.2 s), called: 3".
- A fault from the monitor shows in red, with the two movements.

### 6.2 Phase editor
- In Actuated mode the times rows are **Min green**, **Max green**, **Passage** and **Recall** (None / Min / Max) instead of Green.
- In Flashing mode the grid is replaced by one row per approach with **Red / Yellow**.

### 6.3 Drawing
- Detectors: thin outlined rectangles on the last 40 ft of each approach lane at near zoom, filled while occupied.
- Flashing: the lit lamp blinks once a second; far-zoom dots blink too.

---

## 7. Task order

1. `SignalMode`, actuated settings, flash colors, `SavedSigns`; automatic defaults. Tests.
2. `MapFile` additions; older files still load. Tests.
3. Removing a light restores signs. Tests.
4. `Detectors`. Tests.
5. Actuated controller: min, passage, gap out, max out, skip, recall, rest. Tests.
6. Flashing modes in the controller and `Simulation`. Tests.
7. Conflict monitor. Tests.
8. Random-edit fuzz test.
9. Godot: mode drop-down, editor rows, detectors, blinking, fault notice.
10. Walk through section 1 on a test map (a main road with quiet side streets, a 4-way with left pockets and uneven demand, a flashing light at night pattern). Leave committing to Richard.

### Tests
`ActuatedTests`:
- With no side traffic the main phase rests in green indefinitely.
- A single side car is served within main max green + yellow + all-red, and the side phase gaps out after its min green.
- Steady side traffic keeps the side phase green until max green, then it maxes out.
- An empty left pocket's arrow phase is skipped; one car in the pocket calls it.
- Recall Max makes a phase run its full max every cycle.

`TrafficLightTests`: flashing red on every approach orders cars like an all-way stop; flashing yellow main / red side behaves like a two-way stop.

`ConflictMonitorTests`:
- A hand-built controller state with two conflicting greens trips the monitor and the light flashes red.
- A permissive left with its oncoming through doesn't trip it.
- Fuzz: on a small grid of lights, 300 random edits (add or remove roads, change lanes and pockets, edit plans, switch modes) while simulating 200 ticks after each; the monitor never trips and the simulation never throws.

`NetworkEditorTests`: removing a light restores the old signs; a new approach added while signalized gets none on removal.

`MapFileTests`: mode, actuated values, flash colors and saved signs round-trip; 7A and 7B files load with defaults.

Plus the usual: default drivers on the test maps for 5,000 ticks, no overlaps; same seed, same positions after 2,000 ticks.

---

## 8. Not in this milestone

- Advance detectors, detector placing, detector faults, dilemma-zone protection by detectors.
- Dual-ring timing (7B assumption 1).
- Coordination, green waves, "optimize offsets" and adaptive control (v2, US_TRAFFIC_LIGHTS sections 5a and 5b).
- Time-of-day plans and a night flash schedule (the simulation has no time of day).
- Dark signals after a power cut, preemption, pedestrian phases.
- Crashes (milestone 9).

---

## 9. Assumptions (awaiting Richard)

1. **Three modes per light**: Fixed time, Actuated, Flashing; **new lights start Actuated** (section 4.1).
2. **Detectors** are generated, one 40 ft presence zone per approach lane at the stop line, pocket lanes included; no advance detectors and no placing by hand (section 4.2).
3. **Actuated logic** and default times as in section 4.2 (min 10 / 5 / 4 s, max 50 / 30 / 20 s, passage 2 s), max timer starting at a conflicting call.
4. **Semi-actuated by default**: main phase on Min recall, others None; phases with no call are skipped; the light rests in green when nobody else is waiting (section 4.2).
5. **Flashing**: red = stop-sign rules (all red = all-way stop), yellow = unsigned at road speed; default yellow main, red others; editable per approach (section 4.3).
6. **Conflict monitor** runs every tick, independent of the controller; a fault puts the light in all-red flash until the plan or mode is edited (section 4.4).
7. **Removing a light restores the signs** saved when it was placed (section 4.5).
8. **Road edits at a light**: plan, actuated settings and flash colors reset to automatic; the light restarts after 2 s all-red (section 4.5).
9. **Fuzz test** of 300 random edits as the main check that conflicting greens never overlap (section 7).
10. **UI** as in section 6: Mode drop-down, actuated rows and flash colors in the phase editor, detectors drawn at near zoom and filled while occupied, blinking lamps, fault notice.
11. **Map file** keeps format 1; new values are optional with automatic defaults (section 5).
