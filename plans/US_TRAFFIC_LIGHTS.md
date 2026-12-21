# How US traffic lights work (research for Milestone 7)

Written 2026-12-21 for discussion before Milestone 7 is planned. Sources are listed at the end. Numbers are typical US practice (MUTCD, FHWA Signal Timing Manual, ITE); each state and city tunes its own.

## 1. What drivers see: signal heads

- **Head layout**: vertical, red on top, yellow in the middle, green at the bottom (arrows below the circles on a five-section head).
- **Mounting**: modern intersections hang one head over each lane on a mast arm or span wire, facing the stop line across the intersection (the far side). The MUTCD requires at least two faces for the main through movement, so one can fail and the other still shows.
- **Indications**:
  - Circular green: go; left and right turns allowed but must yield (left yields to oncoming cars).
  - Green arrow: protected movement, nobody conflicts.
  - Steady yellow (circle or arrow): the green is ending, red is next.
  - Red circle or red arrow: stop.
  - **Flashing yellow arrow (FYA)**: left turn allowed, yield to oncoming traffic. This is the modern US standard for permissive lefts.
- **The FYA head** for a left-turn lane has four sections: red arrow, steady yellow arrow, flashing yellow arrow, green arrow. A typical cycle for that lane: green arrow (protected) → steady yellow arrow → flashing yellow arrow (permissive, while the through lanes have green) → steady yellow arrow → red arrow. The FYA can even show while the adjacent through lanes show red. Older intersections use the five-section "doghouse" head instead.
- **Protected-only left**: a three-section head of red, yellow and green arrows.

## 2. Rules drivers follow

- **Yellow law**: most US states use the "permissive" yellow rule: entering the intersection any time during yellow is legal; only entering on red is a violation. That is why engineers add an all-red interval after yellow.
- **Right on red**: legal in every state after a full stop and yielding, unless a NO TURN ON RED sign is posted (New York City is the big exception, where it is banned by default).
- **Left on red** from a one-way street onto a one-way street: legal in most states, after a full stop.
- **Flashing red**: treat as a stop sign. **Flashing yellow**: proceed with caution. Common late-night pattern: flashing yellow for the main road, flashing red for the side road.
- **Dark signal** (power cut): most states say treat it as an all-way stop.
- **Don't block the box**: drivers should not enter unless there is room on the far side (already in PLAN section 5).

## 3. Phases: the "ring and barrier" (NEMA) standard

Almost every US controller numbers movements the same way, and this is what a phase editor in any US traffic tool looks like:

- **Eight phases**. Odd numbers are left turns, even numbers are throughs (right turns usually ride with their through).
  - Main road: 2 and 6 are the two through directions, 1 and 5 are their left turns.
  - Side road: 4 and 8 are the throughs, 3 and 7 the lefts.
- **Two rings** run side by side: ring 1 = phases 1, 2, 3, 4; ring 2 = phases 5, 6, 7, 8. One phase from each ring is green at a time, so e.g. 1+5 (both main lefts), then 2+6 (both main throughs).
- **A barrier** separates the main road (1, 2, 5, 6) from the side road (3, 4, 7, 8). Both rings must cross the barrier together, so main and side road never get green at once.
- A simple intersection with no protected lefts collapses to **two phases**: main road (2+6) then side road (4+8). That is exactly the 7A plan.
- **Lead or lag lefts**: "lead-lead" (both lefts go before the throughs) is the most common. "Lead-lag" can create the **yellow trap**: one direction's green ends while the opposite through keeps going, and a permissive left-turner sees yellow and wrongly assumes oncoming traffic is stopping. FYA heads avoid it.
- **Left-turn modes** (FHWA): permissive only (light traffic, good sight lines), protected only (safest, more delay), protected-permissive (the usual compromise), split phasing (each approach gets its own turn), or prohibited.

## 4. Timing

| Item | Typical value |
|---|---|
| Yellow | 3 to 6 s, computed per approach from speed (below) |
| All-red (red clearance) | 0.5 to 2 s, from intersection width |
| Minimum green, main road over 40 mph | 10 to 15 s |
| Minimum green, side street | 2 to 10 s |
| Minimum green, left turn | 2 to 5 s |
| Maximum green, main road | 40 to 70 s |
| Maximum green, side street | 20 to 40 s |
| Maximum green, left turn | 15 to 30 s |
| Cycle length (whole loop) | usually about 60 to 120 s; longer at big suburban intersections |

**Yellow formula** (ITE kinematic, used by most agencies):

    Yellow = t + v / (2a + 2·g·G)

- t = perception-reaction time, 1.0 s
- v = approach speed in ft/s (usually the speed limit, or the 85th percentile speed)
- a = comfortable deceleration, 10 ft/s²
- G = grade (uphill positive), g = 32.2 ft/s²
- Example: 30 mph (44 ft/s) → 1 + 44/20 = 3.2 s. 45 mph → 4.3 s. 55 mph → 5.0 s.

**All-red formula**: (intersection width W + car length L, 20 ft) / v. Example: 80 ft wide at 30 mph → 100/44 ≈ 2.3 s; many agencies cap it at about 2 s.

**How fast a queue empties** (good for checking the simulation looks right): the first car moves about 2 s after green ("start-up lost time"), then about one car every 2 s per lane (1,800 to 1,900 cars per hour per lane).

**Dilemma zone**: the stretch about 2.5 to 5.5 s of travel from the stop line where some drivers stop at yellow and others go. Outside it almost everyone does the same thing. This is the band where personality should matter in step 4.

## 5. Fixed-time vs actuated

- **Fixed (pre-timed)**: every phase gets the same green every cycle. Mostly downtown grids with steady traffic.
- **Actuated**: the most common kind in the US. Detectors (in-pavement loops, cameras or radar) watch each approach.
  - A phase starts with its **minimum green**.
  - Each arriving car extends it by the **passage time** (about 2 to 4 s).
  - **Gap out**: no car arrives within the passage time and another approach is waiting, so the phase ends early.
  - **Max out**: it reaches **maximum green**, so it ends even if cars keep coming.
  - A phase with nobody waiting is **skipped** (e.g. no left-turn arrow if no one is in the pocket).
  - **Recall**: a phase can be set to come up every cycle even with no car (main road usually on minimum recall, so it rests in green).
- **Semi-actuated** is the classic suburban setup: the main road rests on green and only gives way when a car shows up on the side street or in a left pocket.
- **Coordinated**: neighbouring lights share a cycle with offsets for a green wave (PLAN puts this in v2). See section 5a.

## 5a. Coordination: green waves and interconnects

- **The idea**: every light along a street runs the same **cycle length** (e.g. 90 s). Each light has an **offset**: the seconds after a shared "time zero" at which its main-road green starts. Offset difference = distance ÷ progression speed. Example: lights 1,320 ft apart timed for 30 mph (44 ft/s) → the next green starts 30 s later, so a car leaving on green at 30 mph arrives just as it turns green.
- **How lights stay in step**:
  - **Hardwired interconnect** (older): a copper cable along the street carries a sync pulse from a master controller.
  - **Time-based coordination** (common now): each controller keeps accurate time from GPS or a network time server, and all count the same cycle from the same reference. No wire between lights is needed.
  - **Central system** (larger cities): fiber, radio or cellular links to a traffic management computer, which also switches timing plans by time of day (AM peak, PM peak, night).
  - **Adaptive systems** retune cycle lengths, splits and offsets every few minutes from detector counts.
- **Limits**: a perfect wave usually works in one direction only. Both directions line up only when spacing fits the cycle, so engineers favour the heavier direction (e.g. inbound in the morning).
- **Actuated-coordinated**: on a coordinated street the side streets are often still actuated. They get green only on demand and give unused time back to the main road, which keeps the wave intact.
- **In the simulator**: all lights already share the simulation clock, so coordination needs no "interconnect" at all: a group of lights with one cycle length and an offset per light (PLAN section 6.1, v2).

## 5b. Central "master" computers and adaptive control

Cities such as Las Vegas run a traffic management center whose central system talks to most of the signals. What it does, from simplest to smartest:

1. **Time-of-day plans**: switches every light to a stored plan (AM peak, midday, PM peak, night), each with its own cycle length, splits and offsets.
2. **Traffic-responsive**: picks whichever stored plan best fits the detector counts right now.
3. **Adaptive** (e.g. SCATS, SCOOT): every cycle or every few minutes, nudges cycle lengths, splits and offsets from measured demand; no fixed plans.
4. **Operators**: people in the center watch cameras and override timing for crashes, events and road work.

**How the simulator would do it**: the "master" is one more object in the simulation tick that runs every N seconds, reads each light's queues and detector counts, and writes new timings back. Communication, clock drift and broken detectors don't exist for us, because the simulation knows everything. A simple adaptive rule is Webster's formula: cycle length from how saturated the intersection is (C = (1.5·L + 5) / (1 − Y), L = lost time per cycle, Y = sum of the critical flow ratios), with green split in proportion to each approach's demand.

**Is it worth it?**

| Feature | Verdict |
|---|---|
| Coordination (shared cycle + offsets, section 5a) | Yes, v2 (already in PLAN). Cheap, and you can watch a green wave. |
| "Optimize offsets" button for a street | Yes, in the same v2 step as coordination. |
| Adaptive master | v2 idea, after actuated lights work. Run the same map with it on and off and compare average speed and throughput in the bottom-bar stats. |
| Time-of-day plans | Skip. The simulation has no time of day; traffic changes only when generator rates change. |

## 5c. The roadside cabinet

The controller itself is small (modern ATC controllers run Linux on an embedded ARM board). The cabinet is big because of everything around it:

- **Controller**: runs phases and timing.
- **Load switches**: solid-state relays switching 120 V AC to the lamps, one per signal group (red, yellow, green circuits); 12 to 16 at a big intersection.
- **Conflict monitor / Malfunction Management Unit (MMU)**: an independent safety box that watches the actual lamp voltages. It knows which greens must never show together. On a conflict, a missing red or a too-short yellow, it overrides the controller and forces flashing red.
- **Flasher and flash-transfer relays**: let the intersection flash without the controller.
- **Detector cards**: one channel per loop or zone, turning a loop's inductance change into "car present". Cameras and radar have their own processors.
- **Field terminals**: terminal blocks where every head, loop and push-button cable lands; most of the space.
- **Power**: breaker, surge protection, power supplies, often battery backup for a few hours.
- **Communications**: fiber switch, radio or cellular modem, GPS for clock sync (section 5a).
- **Extras**: emergency and railroad preemption, a "police panel" (flash switch, manual advance), fan, thermostat and filter.

**Idea for the simulator: a conflict monitor in Core.** A separate check, independent of the phase logic, that runs every tick, compares the greens actually shown against the junction's conflict table (which movements' paths cross), and forces the light into flashing red if two conflicting movements are ever green together. It is the run-time version of step 9's "no overlapping conflicting greens" test, so phase-editor bugs show up while playing, not only in tests.

## 6. What real intersections have that v1 can skip

- Pedestrian phases (walk / flashing don't walk); in reality they often set the side street's minimum green. v1 has no pedestrians.
- Emergency vehicle and railroad preemption; bus priority.
- Time-of-day plans (different timing at rush hour, flash at night).
- Hardware details of detectors (loop size, sensitivity).

## 7. How this maps onto the 7A / 7B / 7C split

- **7A** (model, placing, two-phase fixed time, yellow decision) matches real two-phase NEMA (2+6, then 4+8). Yellow and all-red can be computed by the formulas above instead of one Settings value. The dilemma zone gives the yellow decision a real basis.
- **7B** (turns and editor): lefts as NEMA phases 1, 3, 5, 7 with FYA heads; right on red already allowed; the editor can use the standard numbering and ring-barrier picture so it looks like real controller software.
- **7C** (actuated and flashing): detectors as simple presence zones; min green, passage time, max green, gap out, max out, skip, recall. Flashing red / flashing yellow per approach.

## 8. Questions for Richard

> 2026-12-21: these questions are now answered as proposals in the assumptions of [MILESTONE_7A.md](MILESTONE_7A.md) (5, 9, signal heads in 13), [MILESTONE_7B.md](MILESTONE_7B.md) (1 to 3, 7) and [MILESTONE_7C.md](MILESTONE_7C.md) (6). Question 8 (dark signals) is left out of milestone 7.

1. **Phase model**: use the US standard 8-phase ring and barrier (with the two-phase plan as the simplest case), or a free list of phases as PLAN section 6.1 has now?
2. **Left-turn display**: show flashing yellow arrows (modern US), or circular green with "yield" only?
3. **Default left-turn mode** when an approach has a left pocket: permissive, or protected-permissive?
4. **Yellow and all-red**: compute them per approach from the speed limit and intersection width with the ITE formulas (still editable), instead of one default in Settings?
5. **Yellow law**: permissive (entering on yellow is legal; only entering on red counts as running it)?
6. **Default mode** for a new light: fixed time (simple to watch), or semi-actuated (most realistic)?
7. **Left on red** one-way to one-way: include, or leave out?
8. **Dark signal** behaviour (all-way stop): needed for v1, or only together with accidents/outages later?
9. **Signal head drawing**: one head per lane, drawn on the far side of the intersection as on a mast arm, or a small head at each stop line as PLAN says now?

## Sources

- [FHWA Signal Timing Manual, chapter 4 (phasing, ring-barrier, left-turn modes)](https://ops.fhwa.dot.gov/publications/fhwahop08024/chapter4.htm)
- [FHWA Signal Timing Manual, chapter 5 (min/max green, yellow, red clearance, actuation)](https://ops.fhwa.dot.gov/publications/fhwahop08024/chapter5.htm)
- [TxDOT, Flashing Yellow Arrow display for left-turn operations](https://www.txdot.gov/manuals/trf/tff/traffic_signal_projects/flashing_yellow-gjfldobj.html)
- [MUTCD Interim Approval 10, flashing yellow arrow](https://mutcd.fhwa.dot.gov/resources/interim_approval/ia_10_flashyellarrow.htm)
- [Indiana MUTCD Part 4, 11th edition (signal heads and indications)](https://www.in.gov/dA/50996effc7/IMUTCD-Part-4-11th-ed.pdf?language_id=1)
- [Univ. of Idaho, intergreen time (yellow and all-red)](https://www.webpages.uidaho.edu/niatt_labmanual/Chapters/signaltimingdesign/professionalpractice/IntergreenTime.htm)
- [NCHRP 03-95, Guidelines for yellow change and red clearance intervals](https://onlinepubs.trb.org/onlinepubs/nchrp/docs/NCHRP03-95_FR.pdf)
- [FHWA Traffic Analysis Toolbox, Appendix F: actuated signal control](https://ops.fhwa.dot.gov/trafficanalysistools/tat_vol4/app_f.htm)
