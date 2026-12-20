# Milestone 6B: Revisit personality (placeholder)

**Status: built 2026-12-20 (see "As built" at the end); all proposals and options decided by Richard the same day.** Richard asked for this on 2026-12-19 to keep the context.

## Where it fits
- After Milestone 6 (sign-only junction control), before Milestone 7 (traffic lights).
- It is **not** part of Milestone 6, and must **not** overlap Milestone 7: no lights, yellow decisions or anything else that milestone covers.

## What it is
Revisit all ten personality scores (aggression, inconsideration, rule breaking, distraction, intoxication, inexperience, impatience, indecision, unfamiliarity, slow reaction) and check how each one is reflected in:
- the **code**, at every configured value and every decision point, so personality is taken into account wherever a driver chooses something;
- the **assumptions** in PLAN.md and MILESTONE_5.md / MILESTONE_6.md;
- **hard-coded values** that should perhaps depend on the driver instead.

It also takes over this item, moved here from MILESTONE_6.md (was section 9, item 16):

> **To revisit (Richard, 2026-12-19): aggression, impatience and rule breaking in yielding right of way** at intersections. Today they only shape it indirectly (smaller gaps, the deadlock breaker, rolling stops); whether bold drivers should also take right of way they don't have (barging, forcing a turn) is to be decided, here or with accidents (milestone 9).

## Next step
Build out the plan: list every place to check, then propose the changes for Richard to confirm one by one, as for earlier milestones.

---

## Review (2026-12-20)

Every constant and fixed rule in `Traffic.Core` that a driver acts on was checked (Simulation, Mobil, Idm, Personality, LaneGraph, Router, Car), along with the "average driver" defaults of MILESTONE_3 and MILESTONE_4. All of those defaults were replaced by per-driver values in milestone 5 (IDM, MOBIL, desired speed, zipper courtesy, passing on the right). What remains fixed is listed below.

### How each trait is used today

| Trait | What it changes now |
|---|---|
| Aggression | desired speed (up to +15%), following gap, minimum gap, acceleration (35–85% of the car's best), comfortable braking, lane-change threshold, keep-right bias, safe braking for lane changes, time between changes, how late it plans lane changes, letting mergers in, gap needed at signs, rolling stops, stop pause, the deadlock breaker's order |
| Inconsideration | following gap, MOBIL politeness, the "same time" arrival window, letting mergers in, pulling into the box to turn left |
| Rule breaking | desired speed (up to +25%), keep-right bias, passing on the right, rolling stops |
| Distraction | reaction time, missing speed signs, blanks (not looking), weaving, late lane planning |
| Intoxication | reaction time, speed swings, safe braking, missing signs, weaving, misjudging gaps, rolling stops |
| Inexperience | desired speed (down to −15%), comfortable braking, politeness, safe braking, early lane planning, gap needed, stop pause, drifting over lines |
| Impatience | frustration raises aggression while stuck (up to half the impatience score) |
| Indecision | lane-change hold, hesitation, late lane planning, sudden braking before turns, stop pause |
| Unfamiliarity | wrong turns, **nothing else** |
| Slow reaction | reaction time, safe braking, weaving, gap needed |

### Fixed values and rules to keep as they are

| Value | Why it stays fixed |
|---|---|
| Base critical gaps 4.1 / 6.2 / 6.5 / 7.1 s (HCM) | Already scaled per driver by "gap needed ×" and misjudgment. Impatience already shrinks it while stuck (frustration → aggression → gap factor). |
| Stop zone 10 ft, rolling-stop line 3 mph | Each driver's stop speed and pause already vary; these only define what counts as a stop. |
| Stop line margin 0.5 m, box-wait margin 2.5 m | Overshooting the line or the box is a crash topic (milestone 9). |
| Look-ahead 200 m, decision margin 5 m, minimum decision distance 10 m | Decision distance already grows with each driver's speed and braking. Late noticing is already covered by reaction time and blanks. |
| Let-in interval 4 s, merge-wait speed 3 m/s, no lane change below 4 mph or within 2 s of a lane end | The let-in chance is per driver; the rest are mechanics that stop cars getting stuck. |
| Frustration: below 60% of desired speed, full in 60 s, gone in 30 s | Impatience already scales how much it matters; scaling the timing too would count impatience twice. |
| Blank, wrong-turn, sudden-brake and drift chances; swing and weave periods | Already scaled by their trait. |
| Lane-change duration 3 s, strategic bias 3 m/s² | Drawing and route-keeping mechanics. |
| Score spread (k = 10), either-or mean 70, car spec ranges | Settings, not driver choices (Settings… dialog later). |
| Shortest-distance routing | Routing by time or by preference is a bigger change; see "Ideas for later". |

### Proposed changes

Each formula is tuned so a driver at the default Driver… weights behaves as today. Scores are read as 0–1.

**P1. Speed through bends and turns.** Today every driver takes bends and turns at 0.25 g, and every car crosses an uncontrolled intersection at 15 mph at most (MILESTONE_5 section 8 listed this as left out). Proposed: a per-driver **corner factor** = 0.8 + 0.6·aggression + 0.3·rule breaking + 0.3·intoxication − 0.2·inexperience, kept between 0.6 and 1.6. The driver's cap for a bend, turn or uncontrolled crossing is today's cap × √(corner factor). The default driver gets 1.0 (no change); a timid novice takes bends about 20% slower, and a bold rule breaker about 25% faster (about 0.4 g, 19 mph through an uncontrolled crossing).

**P2. Deadlock breaker wait.** Today a car waits 5 s before the deadlock breaker lets the boldest go. Proposed: **1.5 to 8 s** = 8 − 6·impatience − 4·aggression (with aggression raised by frustration), at least 1.5 s (Richard, 2026-12-20). The default driver gets 5 s.

**P3. Clearance margin at junctions.** Today a car drives past a car already in the junction only if that car will be clear 0.5 s before it arrives. Proposed: 0.5 + 0.6·inexperience + 0.3·indecision − 0.5·aggression − 0.3·inconsideration seconds, kept between 0.1 and 1.25 s (Richard, 2026-12-20). The default driver gets about 0.5 s. Bold drivers cut closer behind a crossing car; novices leave more room. (This is the rule behind the "Yielding" in the main-road case of 2026-12-20.)

**P4. Room needed to change lanes.** Today a lane change never leaves less than 1 m to the car ahead or behind. Proposed (revised with Richard, 2026-12-20): 1.35 + 0.6·inexperience + 0.4·indecision − 1.2·aggression − 0.8·inconsideration m, kept between 0.3 and 2.0 m. The default driver gets about 1.0 m; aggressive, inconsiderate drivers cut in tighter, nervous novices want up to 2 m.

**P5. Braking forced on others by an urgent lane change.** Today a driver who must change lanes (to make its turn) may force the car behind to brake up to 2 m/s² harder than usual. Proposed: 2 × (0.4 + aggression + inconsideration) m/s², still capped by that car's maximum braking. The default driver gets 2.0.

**P6. Unfamiliar drivers act unsure, not just turn wrong.** Today unfamiliarity only causes wrong turns. Proposed, for the drivers who have it (10% by default, scoring about 70):
- desired speed × (1 − 0.1·unfamiliarity): about 7% slower;
- plans lane changes later: urgency distance × (1 − 0.3·unfamiliarity), since they find out late which lane they need;
- hesitation + 1 s × unfamiliarity at junctions.
Drivers without the trait are unchanged.

### Options for Richard to decide

**O1. Barging (the item moved here from MILESTONE_6).** Proposed: frustrated rule breakers take right of way they don't have, by accepting smaller gaps at stop and yield signs: gap needed × (1 − 0.5·rule breaking·frustration). The main-road car then brakes for it, because of the existing "never drive into a car already in the junction" rule, so there are no crashes (those are milestone 9). A default driver who has been stuck for a minute accepts gaps about 12% smaller; a full rule breaker about 50% smaller. **Decided: yes** (Richard, 2026-12-20).

**O2. Waving a side car out.** A polite main-road driver who is stopped or crawling in a queue at the junction lets one waiting side-road car go (chance = its existing let-in chance). This is realistic but adds a new rule. **Decided: yes, in 6B** (Richard, 2026-12-20).

**O3. The expected bug of 2026-12-20** (yield and stop cars ignore a main-road car marked as waiting; see `Simulation.SoonestArrival`). A personality version would be: considerate drivers (inconsideration below 0.5) still count a waiting main-road car while it is moving faster than 5 mph. **Decided: leave it as decided** (Richard, 2026-12-20). Later the same day the bug itself was fixed (roundabout lock-up; see MILESTONE_6.md section 10), so this option is moot.

### Ideas for later (not proposed)

- Routing by travel time, with aggressive drivers preferring fast roads and unfamiliar drivers sticking to main roads.
- Reaction time added to the decision distance (slow drivers deciding earlier).
- Anything about traffic lights or the yellow decision (milestone 7) and crashes (milestone 9).

### Decisions (Richard, 2026-12-20)

1. P1 corner factor: yes, as written, including the 15 mph uncontrolled-crossing cap.
2. P2 deadlock wait: yes, minimum 1.5 s (not 2 s), so 1.5–8 s.
3. P3 clearance margin: yes, capped at 1.25 s (not 1.5 s), so 0.1–1.25 s.
4. P4 lane-change room: yes, revised to add inexperience and indecision, 0.3–2.0 m.
5. P5 urgent braking forced on others: yes, as written.
6. P6 unfamiliarity: yes, as written.
7. O1 barging: yes. O2 waving a side car out: yes, in 6B. O3: leave as is.
8. All other constants stay fixed as listed above.

---

## As built (2026-12-20)

Built as decided, with these differences. 169 Core tests pass (167 before), no build warnings; the game runs.

**Where things live.** P1–P5 are five new per-driver values in `DriverParams` (`CornerSpeed`, `DeadlockWait`, `ClearMargin`, `ChangeGap`, `UrgentExtraBraking`), computed in `Personality.Params` next to the rest of the table. They replace the constants `DeadlockAfterSeconds`, `ClearMarginSeconds`, `MinChangeGap` (Simulation) and `UrgentExtraBraking` (Mobil). P6 changes `SpeedFactor`, `UrgencyDistance` and `Hesitation`. Barging is one factor in `Simulation.GapNeeded`; waving out is `Simulation.WavedOut` plus a hold at the top of `MustWait`.

**Differences from the plan**
- **P1** stores the square root of the corner factor (`CornerSpeed`), since it multiplies speed caps: every turn and bend cap (the 15 mph uncontrolled cap is one of them), and the speed a crossing car is expected to reach when working out when it will be clear of the junction.
- **P6**: the extra hesitation applies where `Hesitation` is used (yield signs, uncontrolled junctions, after waiting). At a stop sign the stop pause is used instead, and unfamiliarity doesn't change it.
- **Barging** applies at stop and yield signs only, not to left turns across oncoming traffic at uncontrolled junctions.
- **Waving out needed three limits to avoid jams.** The first version (any slow main-road car, asked every 4 s) made the divided-road crossing test jam: a main-road car holding for a wave counted as "waiting", so by the expected bug the other side cars ignored it, and it starved for over 3 minutes. As built:
  - the waving car must be the front car of its lane, within 10 m of the line, crawling (2 m/s, about 4.5 mph, or slower) and not yet committed;
  - it waves only a side car that has waited at least **10 s**, and is asked **once per junction** (chance = its let-in chance);
  - while it holds for the side car it shows "Waving out" and does **not** count as waiting, so the other side cars still see it; the wave lapses after 6 s if the side car hasn't gone.
  These are named constants in Simulation (`WaveSpeed`, `WaveDistance`, `WaveSeconds`, `WaveAfterSeconds`). New `CarActivity.WavingOut`, shown as "Waving out" in Car Properties.

**Tests**
- New: `TheDefaultDriverKeepsTheOldFixedValues` (default driver gets about 1.0 / 5 s / 0.5 s / 1.0 m / 2.0; end values at 100), `AQueuedMainRoadCarWavesAWaitingSideCarOut` (considerate drivers wave, inconsiderate ones never do, no clashes).
- Changed: the end-value test (unfamiliarity lowers the worst driver's speed by 10% more); the bend test compares each car with its own cap; the two-way stop test allows up to 2 main-road cars to wait in 10 minutes, since a side driver who turns slowly now and then makes one wait for it (with traits off, every driver is a calm one with corner factor 0.8).
- Barging has no test of its own (one factor in the gap formula).
