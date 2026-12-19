# Milestone 5: Personalities

From [PLAN.md](PLAN.md), section 10:

> **Personalities**: trait model, car specs, parameter mapping (traits now tune the MOBIL and lane-targeting behavior from milestone 4), Car Properties panel.

Until now every car was the same "average" car with the same "average" driver. This milestone gives each car its own **specs** (size, acceleration, braking, top speed) and each driver their own **ten trait scores** (PLAN section 5.1), drawn at spawn from the weights in a new **Driver…** dialog. The scores turn into the numbers the milestone 3 and 4 models already use (IDM, MOBIL, the strategic layer, the junction rules), plus reaction time, missed signs, weaving, impatience and a few rare mistakes. Clicking a car shows all of it.

Stop signs, lights, roundabouts and accidents come later (milestones 6 to 9). The traits that matter mostly there (rule breaking at stops and reds, gap acceptance at stop signs, crashes) are rolled and shown now, and used by those milestones.

> Assumptions (all confirmed by Richard, 2026-12-17) are collected in section 9, including the UI in section 6.

---

## 1. Done when

- [x] `dotnet build` builds all three projects with no errors or warnings, and `dotnet test` passes.
- [x] Every new car gets its own **specs** (length, width, 0–60 time, stopping distance from 60, top speed) and its own **ten trait scores**, 0 to 100.
- [x] The top bar has a **Driver…** button. Its dialog has one row per trait: an enable checkbox, a weight slider (0–100) and its value, plus **Re-roll drivers on the road**. New cars use the new values at once; re-roll applies them to cars already driving.
- [x] A disabled trait is 0 for every driver. Over many cars, each enabled trait's average score is its weight (within 2 points), with a realistic spread; for the either-or traits (intoxication, unfamiliarity), the share of affected drivers is the weight and everyone else scores 0 (section 4.1).
- [x] Traits visibly change driving (section 4.4): aggressive drivers follow closer, accelerate harder, change lanes more and cut over late; rule breakers drive over the limit and, when far over 50, pass on the right; inexperienced drivers drive below the limit and need big gaps; distracted and intoxicated drivers miss signs and weave; slow drivers start late when the queue ahead moves off.
- [x] **Reaction time**: each car acts on the gap and speed of the car ahead as it saw them one reaction time ago (section 4.5). A queue at a junction leaves one car at a time, each a moment after the one ahead.
- [x] **Impatience**: a driver stuck well under their desired speed grows more aggressive, and calms down again once moving freely (section 4.6).
- [x] The rare **mistakes** of section 4.7 happen at their rates: missed signs, drifting over a lane line, a wrong turn, braking suddenly before a turn, hesitating at a clear junction.
- [x] **Courtesy** depends on the driver: at a lane drop, a considerate driver lets the merger in; an inconsiderate one may not (the merger then waits for the next car).
- [x] Cars are drawn at their own length and width; picking, gaps and spawn room use each car's own length.
- [x] **Car Properties** shows the Car, Driver and Now sections of PLAN section 5.3 (without the ETA), with a **Follow** toggle and **Remove car**.
- [x] Save and load keep the Driver… settings (map format 4). Milestone 2 to 4 map files still open, with the default settings.
- [x] The same map played from the start still gives the same traffic every time, and the same cars with the same drivers.
- [x] With accidents off (still the only mode), cars never overlap, however aggressive, distracted or slow.

---

## 2. Tools

Nothing new.

---

## 3. Folder layout

New and changed files only.

```
E:\Projects\Traffic\
├── plans\MILESTONE_5.md
├── Traffic.Core\
│   ├── Simulation\
│   │   ├── Personality.cs               new: Trait, Traits, TraitSettings, DriverParams, the score → parameter mapping, Beta draws
│   │   ├── CarSpecs.cs                  new: car specs and how they're rolled
│   │   ├── Car.cs                       + Specs, Traits, Params, Length/Width per car, perception buffer, frustration, mistakes
│   │   ├── Idm.cs                       takes a driver's parameters instead of constants
│   │   ├── Mobil.cs                     takes a driver's parameters instead of constants
│   │   └── Simulation.cs                rolls cars and drivers, reaction delay, impatience, mistakes, courtesy, hesitation
│   └── Persistence\MapFile.cs           format 4: Driver… settings
├── Traffic.Core.Tests\
│   ├── PersonalityTests.cs                                                   new
│   └── IdmTests.cs, MobilTests.cs, MapFileTests.cs, TrafficScenarioTests.cs,
│       LaneScenarioTests.cs, TestMaps.cs                                     grow (and use per-car length)
└── Traffic.Godot\
    ├── UI\TopBar.cs                     + Driver… button
    ├── UI\DriverDialog.cs               new: the Driver… dialog
    ├── UI\LeftToolbar.cs                Car Properties panel
    ├── Camera\CameraController.cs       + Follow
    ├── Views2D\CarsView.cs              per-car size, weaving
    └── Tools\Picker.cs                  per-car size
```

---

## 4. Personalities

### 4.1 Scores and how they're drawn
Each driver has ten scores, 0 (perfect) to 100 (worst), as in PLAN section 5.1: **Aggression, Inconsideration, Rule breaking, Distraction, Intoxication, Inexperience, Impatience, Indecision, Unfamiliarity, Slow reaction**.

For an enabled trait with weight *w*, a new driver's score is drawn from a **Beta distribution** with mean *w* and one global spread, then scaled to 0–100. **Intoxication** and **Unfamiliarity** work differently (below). This settles PLAN section 11, item 14 (confirmed by Richard, 2026-12-17):

- The **average is exactly the weight**, also near 0 and 100, because Beta never needs clamping (clamping a bell curve shifts its average).
- **One spread for every trait**, chosen so that at weight 50 one standard deviation is **±15 points** (about 68% of drivers within 15 of the weight). Away from the middle the spread narrows and leans away from the edge on its own:

| Weight | Spread (1 SD) | Shape |
|---|---|---|
| 50 | ±15 | Bell |
| 20 | ±12 | Most drivers 5–30, a tail up to 60+ |
| 5 | ±7 | Most drivers at or near 0, a few high outliers |

- Weight 0 gives everyone 0 (same as off); weight 100 gives everyone 100.
- No spread setting in the Driver… dialog in this milestone.

**Either-or traits: Intoxication and Unfamiliarity.** Some traits aren't a scale everyone sits on: a driver is drunk or sober, and knows the area (or has GPS) or really doesn't. A plain Beta draw would make most drivers a little of both (at weight 3, about half would score above 1). So for these two traits (one rule over the set `Personality.EitherOr`), the weight is the **percentage of drivers who have the trait**:

```
if random() * 100 < weight:  score = 100 × Beta(mean 0.70)   // affected: mostly 55–85
else:                        score = 0                       // not at all
```

At the defaults, 3 drivers in 100 are clearly drunk and 10 in 100 clearly unfamiliar; everyone else scores exactly 0. Same Beta draw and spread as the other traits; in the Driver… dialog these two sliders' tooltips say "% of drivers".

`Beta(α, β)` with `α = m·k`, `β = (1 − m)·k`, `m = w / 100`, `k = 10` (the concentration that gives ±15 at 50). It is drawn as `X / (X + Y)` from two Gamma draws (Marsaglia–Tsang, with the usual `U^(1/α)` boost for α < 1), about 20 lines with Box–Muller for the normal draws. .NET has no Beta or Gamma sampler.

### 4.2 Driver settings and their defaults
The Driver… dialog's values (section 6.2). Saved with the map. New maps and older map files start with these (confirmed):

| Trait | On | Weight |
|---|---|---|
| Aggression | ✓ | 30 |
| Inconsideration | ✓ | 30 |
| Rule breaking | ✓ | 25 |
| Distraction | ✓ | 20 |
| Intoxication | ✓ | 3 |
| Inexperience | ✓ | 25 |
| Impatience | ✓ | 30 |
| Indecision | ✓ | 20 |
| Unfamiliarity | ✓ | 10 |
| Slow reaction | ✓ | 25 |

The mapping in section 4.4 is tuned so that a driver at these default weights drives about like milestone 4's average driver (1.5 s gap, 0.3 politeness and so on), so maps built so far keep behaving roughly the same on average, just with spread.

### 4.3 Car specs
Rolled when the car spawns. The ranges are those in PLAN section 5.3, **fixed in code for now** (confirmed); the Settings… dialog that makes them editable comes later.

- **Size**: length 13–17 ft and width 5.5–6.5 ft, each uniform.
- **Performance**: one **sportiness** roll *s* (Beta, mean 0.3, same spread as traits: mostly ordinary cars, a few sporty ones) sets all three together, so a sporty car is quick, brakes well and is fast:

| Spec | *s* = 0 | *s* = 1 | Used as |
|---|---|---|---|
| 0–60 mph | 14 s | 5 s | Max acceleration = 26.8 m/s ÷ time (1.9 to 5.4 m/s²) |
| Stopping distance from 60 mph | 200 ft | 120 ft | Max braking = (26.8 m/s)² ÷ (2 × distance) (5.9 to 9.8 m/s²) |
| Top speed | 95 mph | 155 mph | Desired speed never exceeds it |

- **Color**: random hue, as today.

### 4.4 From scores to driving parameters
Every parameter is a straight line in the scores, read as 0 to 1 (score ÷ 100). "Aggression" below always means **effective aggression**, which impatience can raise during a trip (section 4.6). Values in the last column are for a driver at the default weights.

**Speed and following (IDM)**

| Parameter | Formula | Default driver |
|---|---|---|
| Desired speed | remembered limit × (1 + 0.15·Aggression + 0.25·Rule breaking) × (1 − 0.15·Inexperience), never above the car's top speed | 1.07 × limit |
| Speed swings | desired speed × (1 ± 0.15·Intoxication), a slow wave (30 s period, own phase per car) | none |
| Following time gap *T* | 1.8 s − 0.9·Aggression − 0.3·Inconsideration, at least 0.6 s | 1.44 s |
| Minimum gap *s₀* | 2.5 m − 1.5·Aggression (8 ft down to 3 ft) | 2.05 m |
| Acceleration used *a* | car's max acceleration × (0.35 + 0.5·Aggression) | about 1.5 m/s² |
| Comfortable braking *b* | car's max braking × (0.2 + 0.3·Aggression + 0.15·Inexperience), at least 1 m/s²: novices brake harder | about 2.4 m/s² |
| Emergency braking | the car's max braking (replaces today's fixed 8 m/s²) | |

**Lane changes (MOBIL) and lane targeting**

| Parameter | Formula | Default driver |
|---|---|---|
| Politeness | 0.5 × (1 − Inconsideration) + 0.1·Inexperience | 0.375 |
| Threshold (lane-change eagerness) | 0.3 − 0.25·Aggression m/s², at least 0.05 | 0.225 |
| Keep-right bias | 0.4 − 0.2·Aggression − 0.2·Rule breaking m/s² | 0.29 |
| Passing on the right | share of the gain counted when moving right: 2·(Rule breaking − 0.5), only above 50 | 0 (never) |
| Safe braking (gap accepted) | 3.5 + 3·Aggression + 1·Intoxication − 1.5·Inexperience − 1·Slow reaction m/s², +2 at urgency 1, between 1 and the car's max braking | 3.8 |
| Urgency distance (per lane change needed) | 300 m × (1 + 0.5·Inexperience − 0.5·Aggression − 0.4·Distraction − 0.3·Indecision), at least 100 m | 250 m |
| Time between lane changes | 5 s − 3·Aggression | 4.1 s |
| Lane-change hold (section 4.5) | reaction time + 1.5 s·Indecision | 1.5 s |

**Junctions, courtesy, perception**

| Parameter | Formula | Default driver |
|---|---|---|
| Reaction time | 0.7 s + 1.3·Slow reaction + 0.5·Distraction + 0.8·Intoxication | 1.15 s |
| Chance of missing a sign | 0.4·Distraction + 0.3·Intoxication | 9% |
| "At the same time" window for yield-to-right (MILESTONE_3's 2 s) | 2 s × (1 − Inconsideration): inconsiderate drivers only yield to cars clearly there first | 1.4 s |
| Hesitation before going at a junction (after waiting) | reaction time + 2 s·Indecision | 1.55 s |
| Lets a merger in (zipper) | chance (1 − Inconsideration) × (1 − 0.5·Aggression), rolled once per request | 60% |
| Weaving (drawing only for now) | up to 4 ft·Intoxication + 0.8 ft·Distraction + 0.4 ft·Slow reaction, at most 4 ft (a fully drunk driver crosses the lane lines) | about 0.3 ft |

The table lives in one place (`Personality.Params`), so tuning is one file. Rule breaking at stop signs and red lights, and gap acceptance at stop and yield signs, use the same scores in milestones 6 and 7.

### 4.5 Reaction time and perception
PLAN section 5.1 says the car acts on what it perceived one reaction time ago. In this milestone that applies in three places (confirmed):

1. **Following**: each tick the car records what it sees ahead (gap to the leader and its speed). IDM uses the reading from one reaction time ago, carried forward to now as if both cars kept their speeds since (the "human driver model" estimate). So when the car ahead brakes, this driver only starts braking a reaction time later; when the queue moves off, they start late. The never-overlap rule from milestone 3 stays as the backstop.
2. **Lane changes**: MOBIL must want the same lane change for the whole **lane-change hold** (reaction time + indecision) before the car makes it. If it stops wanting it, the hold starts over. This is also how an indecisive driver "changes lanes late".
3. **Junctions**: a car that was waiting at a junction goes only after the way has been clear for its **hesitation** time; if a conflict reappears meanwhile, it keeps waiting.

Speed limit signs, bends and stop lines are seen in time (they don't move), so they're not delayed.

**Distraction blanks**: now and then a distracted driver stops looking for 1–2 s; during a blank they keep acting on their last reading. Chance: about once a minute at distraction 100, scaled by the score (confirmed).

### 4.6 Impatience (confirmed)
Each car has a **frustration** from 0 to 1. It builds up over 60 s while the car drives under 60% of its desired speed for any reason except waiting at its own destination, and drains over 30 s once it's faster than that. Then:

`effective aggression = min(1, Aggression + 0.5 · Impatience · frustration)`

and every parameter in section 4.4 uses the effective value. So an impatient driver stuck in a queue starts following closer, changing lanes more and cutting over later, and settles down once traffic clears. The Car panel shows both scores (section 6.3).

### 4.7 Mistakes
Rare random events, rolled from the driver's random stream (section 5) with the chance scaled by the score: full chance at 100, half at 50, never at 0.

| Mistake | Trait | Chance at 100 | What happens in this milestone |
|---|---|---|---|
| **Missed sign** | Distraction, Intoxication | table in 4.4, per sign | The remembered limit stays as it was (PLAN section 4.6). |
| **Drifting over a lane line** | Inexperience | 1% per road entered | The car drifts sideways up to half a lane over its left or right line for 3 s, then back. **Drawing only** (confirmed): for traffic it stays in its lane (real occupancy of the next lane, and other cars reacting to it, comes with accidents, milestone 9). |
| **Wrong turn** | Unfamiliarity | 1% per intersection (Richard) | When the car commits to an intersection, it takes another connector from its lane instead, then re-routes from there (as for a missed turn today). |
| **Sudden braking before a turn** | Indecision | 30% per intersection where its route turns | Once, 30–60 m before the stop line, the car brakes at 1.5 × its comfortable braking, never more than the car's max braking, for 1 s while "choosing". |
| **Hesitating at a clear junction** | Indecision | always (scaled) | The hesitation time of section 4.5. |

Left for later (section 8): driving on the **wrong side of the street** (inexperience) and **turning around** (unfamiliarity), which need head-on handling and U-turns.

---

## 5. Traffic.Core

### `Personality` (Simulation, new)
```csharp
public enum Trait { Aggression, Inconsideration, RuleBreaking, Distraction, Intoxication,
                    Inexperience, Impatience, Indecision, Unfamiliarity, SlowReaction }
```

| Type | Meaning |
|---|---|
| `Traits` | The ten scores (0–100), indexed by `Trait`. Immutable. |
| `TraitSettings` | Per trait: `Enabled`, `Weight` (0–100). `Default` (section 4.2) and `Off`. |
| `DriverParams` | The parameters of section 4.4, one record. |
| `Personality.Roll(TraitSettings, Random)` | New `Traits`: Beta draws, or the either-or rule for the traits in `EitherOr` (section 4.1). |
| `Personality.Params(Traits, CarSpecs, float frustration)` | The section 4.4 table. Computed each tick for each car (it's a few multiplications; no caching until a measurement asks for it). |
| `Personality.Beta(Random, float mean)` | The draw of section 4.1, also used by `CarSpecs`. |

### `CarSpecs` (Simulation, new)
`record CarSpecs(float Length, float Width, float MaxAcceleration, float MaxBraking, float TopSpeed)`, in SI, with `Roll(Random)` (section 4.3) and `ZeroToSixtySeconds` / `StoppingDistanceFromSixty` for the panel.

### `Car` (changes)
| Member | Meaning |
|---|---|
| `Length`, `Width` | Were constants; now from `Specs`. Every place that uses `Car.Length` for **another** car's rear uses that car's length (27 uses today: leaders, followers, spawn room, merges, room past a junction). |
| `CarSpecs Specs`, `Traits Traits` | Rolled at spawn; `Traits` is replaced by a re-roll. |
| `DriverParams Params` | This tick's parameters. |
| `float Frustration` | Section 4.6. |
| `float EffectiveAggression` | For the panel. |
| perception buffer | Ring of the last ~3.5 s of `(LeaderGap, LeaderSpeed)` readings (70 ticks at 20 Hz), section 4.5. |
| `double BlankUntil` | Distraction blank. |
| `float Wander` | Sideways weaving and lane-line drift, drawing only, added to the pose like `LateralOffset` (so a 3D view gets it for free). |
| `(int Side, double Since)? WantChange` | The lane-change hold. |
| `double? ClearSince` | The junction hesitation. |

`CarActivity` gains `Hesitating`.

### `Idm` and `Mobil` (changes)
Both take a `DriverParams` instead of their constants: `Idm.Acceleration(p, v, v0, gap, leaderSpeed)` and `Mobil.ShouldChange(p, …)`. Their constants move into section 4.4's table. Followers in MOBIL's sums are evaluated with **their own** parameters. Passing on the right uses `p.PassRightShare` instead of always 0.

### `Simulation` (changes)
- A second `Random`, `driverRandom`, seeded from `Seed`, for specs, traits and mistakes. Arrivals and destinations keep using today's stream, so a map's arrival pattern doesn't change when the Driver… settings do.
- `TraitSettings Drivers { get; set; }`, `RerollDrivers()`: new traits for every car on the road (specs stay).
- **Spawn**: specs and traits are rolled together with the waiting car's trip (`EndState.Next`), so the room check and entry speed use its own length and gap.
- **Step** order is unchanged. In `Decide`: update frustration and `Params`, record perception (unless blanked), follow with the delayed reading, apply speed swings and sudden braking.
- **Signs**: `PassSigns` rolls the miss chance per sign.
- **Lane changes**: per-driver MOBIL values, urgency distance and time between changes; the hold of section 4.5.
- **Zipper**: the car asked rolls its let-in chance once; if it refuses it isn't asked again for `LetInSeconds`, and the merger waits for the car after it.
- **Junctions**: the yield-to-right window per driver; hesitation; wrong turns when committing.
- `DesiredSpeed` uses the driver's factor and comfortable braking.

### `MapFile`: format 4
```json
"drivers": [ { "trait": "Aggression", "enabled": true, "weight": 30 }, … ]
```
- `Save(network, drivers, stream)`; `Load` returns the network and the settings. Traits written by name.
- Formats 1 to 3 load with `TraitSettings.Default`. A missing trait gets its default.
- Load checks: known trait names, weight 0–100.

---

## 6. Traffic.Godot (UI confirmed)

### 6.1 Top bar
A **Driver…** button after the File menu (PLAN section 8.3). There is no Settings… button yet; it arrives with its first setting.

Confirmed by Richard (2026-12-17).

### 6.2 Driver… dialog
```
┌ Drivers ─────────────────────────────────────┐
│ [x] Aggression       [====|---------]   30   │
│ [x] Inconsideration  [====|---------]   30   │
│ [x] Rule breaking    [===|----------]   25   │
│ [x] Distraction      [===|----------]   20   │
│ [x] Intoxication     [|-------------]    3   │
│ [x] Inexperience     [===|----------]   25   │
│ [x] Impatience       [====|---------]   30   │
│ [x] Indecision       [===|----------]   20   │
│ [x] Unfamiliarity    [=|------------]   10   │
│ [x] Slow reaction    [===|----------]   25   │
│ Weight = the average score of new drivers    │
│ (intoxication, unfamiliarity: % of drivers). │
│ [ Re-roll drivers on the road ]   [ Close ]  │
└──────────────────────────────────────────────┘
```
- A non-modal window: the simulation keeps running and the map stays usable while it's open.
- Changes apply at once to newly spawned cars, and mark the map as changed (saved with it).
- Unchecking a trait greys its slider and shows "–" for the value.
- Presets ("Rush hour", "Friday night") are left for later.

### 6.3 Car Properties panel
PLAN section 5.3's layout, without the ETA:

```
┌ Car Properties ───────────────┐
│ ← Road types      [Follow ◉]  │
│ CAR                           │
│ Size        15 × 6 ft         │
│ 0–60 mph    8.6 s             │
│ 60–0 mph    140 ft            │
│ Top speed   120 mph           │
│ DRIVER                        │
│ Aggression     ███████░░░ 72  │   (now 81: impatient) while frustration raises it
│ Inconsiderate  ███░░░░░░░ 31  │
│ …  all ten, disabled ones grey│
│ Reaction time  0.9 s          │
│ Following gap  1.1 s          │
│ Desired speed  +12% of limit  │
│ Accel / brake  62% / 35% used │
│ NOW                           │
│ Speed 34 mph   Accelerating   │
│ Thinks limit 35 (actual 25)   │
│ Doing: Changing lane          │
│ From: Node 3   To: Node 12    │
│ [ Remove car ]                │
└───────────────────────────────┘
```
- Bars are drawn with a `ProgressBar` per trait (no custom drawing).
- **Follow** keeps the camera centered on the car; dragging the map turns it off. Leaving the map ends it.
- Read-only, as PLAN says.

### 6.4 Drawing and picking
- `CarsView` draws each car at its own length and width, with `Wander` in the pose.
- `Picker` uses each car's own size.

---

## 7. Task order

1. `CarSpecs`, per-car `Length`/`Width` through Core, Godot views and picking. Scenario tests pass with specs varying.
2. `Personality`: `Trait`, `Traits`, `TraitSettings`, Beta draws, with tests.
3. `DriverParams` and `Personality.Params`; `Idm` and `Mobil` take parameters. With `TraitSettings.Default` the existing scenario tests still pass.
4. Speed, following and lane-change parameters per driver; passing on the right; zipper courtesy.
5. Reaction time: perception buffer, delayed following, lane-change hold, junction hesitation; distraction blanks.
6. Impatience (frustration, effective aggression).
7. Missed signs, weaving and lane-line drift, wrong turns, sudden braking.
8. `MapFile` format 4, with tests.
9. Driver… dialog and the re-roll button.
10. Car Properties panel and Follow.
11. Walk through section 1's checklist with a busy map: watch a few extreme drivers (set one weight to 100 at a time). Commit and tag `milestone-5`.

### Tests
`PersonalityTests`: a disabled trait is always 0; weight 0 and 100 give all 0 and all 100; 10,000 draws at weights 3, 20, 50 and 90 stay within 0–100 and average within 1 point of the weight; spread at 50 is 15 ± 1; the either-or traits at weight 3 and 10 give 3% ± 0.5% and 10% ± 1% affected drivers, all others exactly 0, and the affected ones average 70 ± 2; the parameter table at all 0 and all 100 gives the table's end values; effective aggression rises with frustration only when impatience is above 0; specs stay in their ranges.

`IdmTests` / `MobilTests` (updated): same checks as before, with an explicit `DriverParams`; a high rule breaker counts a gain on the right, a low one doesn't; a less polite driver changes in front of a follower a polite one wouldn't.

`TrafficScenarioTests` / `LaneScenarioTests` (additions): no overlaps (gaps ≥ 0 every tick) on every existing scenario with `Default` and with every trait at 100; a queue released at a junction leaves with growing gaps, slow drivers later; a 100% distraction driver eventually keeps an old limit past a sign, a 0% one never does; an all-aggression population passes more cars per minute through a lane drop than an all-inexperience one; with unfamiliarity 100 some cars take a turn their route didn't plan and still reach a destination; same seed gives the same cars, drivers and positions after 2,000 ticks; changing a trait weight doesn't change when cars arrive.

`MapFileTests` (additions): settings round-trip; format 3 files load with defaults; an unknown trait or weight 150 throws `InvalidDataException`.

---

## 8. Not in this milestone

- Driving on the wrong side of the street and turning around (need head-on handling and U-turns); lane-line drift and weaving that really move the car sideways for collisions (milestone 9).
- Rule breaking at stop signs and lights, gap acceptance at stop and yield signs, the yellow decision, don't-block-the-box by inconsiderate drivers (milestones 6 and 7).
- The Settings… dialog, editable car spec ranges, vehicle classes (trucks, buses, motorcycles).
- Driver presets, a spread setting per trait, editing a car's scores live.
- ETA in the Car panel; color modes by trait or speed (milestone 10).
- Faster lateral comfort in bends for aggressive drivers: every driver still takes bends and turns at 0.25 g.

---

## 9. Assumptions (all confirmed)

1. ✅ **Confirmed: Score distribution (PLAN item 14)**: Beta distribution, mean = weight, one global spread of ±15 points at weight 50 (k = 10), narrowing and leaning away from the edges near 0 and 100 (section 4.1). No per-trait spread setting yet. **Intoxication and Unfamiliarity** (Richard): either-or traits; the weight is the % of drivers who have the trait; they score 100 × Beta(mean 0.70), everyone else 0.
2. ✅ **Confirmed: Default weights** as in section 4.2, all ten traits on, tuned so the default driver is about milestone 4's average driver.
3. ✅ **Confirmed: Car specs**: ranges from PLAN section 5.3 fixed in code; one "sportiness" roll sets acceleration, braking and top speed together; size uniform (section 4.3). Settings… comes later.
4. ✅ **Confirmed: Parameter mapping**: the formulas of section 4.4, with Richard's changes: inexperience lowers desired speed by up to 15% (not 30%), adds up to 15% of the car's braking to comfortable braking (novices brake harder) and 0.1 to politeness; aggression also lowers the chance of letting a merger in; weaving up to 4 ft from intoxication. Weaving is drawing only for now; the car must really weave once accidents arrive (milestone 9, PLAN section 7). The numbers stay a first guess to tune by watching.
5. ✅ **Confirmed: Reaction time** applies to following (delayed, carried-forward readings), to lane changes (the hold) and to going at junctions (hesitation), not to signs, bends or stop lines (section 4.5).
6. ✅ **Confirmed: Distraction blanks**: 1–2 s, about once a minute at distraction 100.
7. ✅ **Confirmed: Impatience**: frustration builds over 60 s under 60% of desired speed, drains over 30 s, and adds up to half the impatience score to aggression (section 4.6).
8. ✅ **Confirmed: Mistakes**: lane-line drift is drawing only for now; wrong turns 1% per intersection (Richard) and sudden braking (1.5 × comfortable braking, capped at the car's max) as in section 4.7; wrong side of the street and turning around wait for later.
9. ✅ **Confirmed: Courtesy**: at a lane drop the car asked lets the merger in with chance (1 − inconsideration) × (1 − 0.5·aggression) (section 4.4); if it refuses, the merger waits for the next car.
10. ✅ **Confirmed: Driver settings are saved with the map** (format 4), like PLAN's Settings…; older maps open with the defaults.
11. ✅ **Confirmed: A separate random stream for drivers**, so changing the Driver… settings doesn't change when cars arrive or where they go.
12. ✅ **Confirmed: UI** (section 6): Driver… button in the top bar; a non-modal Driver… dialog with checkbox, slider and value per trait plus "Re-roll drivers on the road"; the Car Properties panel of PLAN 5.3 without ETA, with Follow (dragging the map turns it off); cars drawn at their own size with slight weaving.

---

## 10. As built (2026-12-17)

All of section 1 is in, built in the cloud and tested there: `dotnet build` has no warnings, **136 Core tests pass** (106 before), and a scripted Godot 4.8 run checked the Driver… dialog, the Car Properties panel with Follow, and cars drawn at their own size. Differences from the plan, all small:

- **Where the new tests live**: the scenario additions of section 7 are all in `LaneScenarioTests` (they reuse its maps and its overlap watcher), not split with `TrafficScenarioTests`. The lane-drop map became a helper, `LaneDrop(generator)`.
- **Older tests that assumed one average driver**: "drivers remember the last sign through a turn" and "both bumpers stay on the lane through a turn" now run with every trait off (nobody misses signs, speeds or weaves). "Ramps merge into a highway" keeps the default drivers and checks that nobody goes faster than **their own** desired speed (limit × their factor, with swings), instead of "never over 65.5 mph".
- **All traits off is not milestone 4's driver**: a perfect driver keeps a 1.8 s gap and uses 35% of the car's acceleration, so they are a bit more careful than M4's average. With the default weights the typical car accelerates at about 1.2 m/s² (the table's "about 1.5" assumed a sportier car).
- **Perception buffer**: 6 s (120 ticks), not 3.5 s, so the slowest reaction (3.3 s) plus a 2 s distraction blank still fit. During a blank the last reading is repeated, so the "carried forward" estimate keeps ageing.
- **After a lane change** the driver's older readings are forgotten (they just looked at the new lane); otherwise they would follow the old lane's leader for a reaction time.
- **When turn mistakes are rolled**: the wrong turn and the sudden braking are rolled once per intersection when the car gets within 60 m of the line (or its decision distance, if longer), before it commits. So a car is never committed to a connector it then abandons. A wrong turn picks another connector from the car's own lane, so no lane change is needed.
- **Lane-line drift**: the car's edge goes over the line by up to half a lane, along half a sine wave over 3 s. **Weaving** repeats every 4 s (the plan gave no period). Both are drawing only, as confirmed.
- **MOBIL safe braking** at urgency 1 is the driver's value + 2 m/s², capped at the car's max braking (`Mobil.UrgentExtraBraking`).
- **Drivers' random stream** is seeded with `Seed + 1`. Car colors still come from the arrivals stream, as before.
- **Car panel**: when impatience raises aggression, the value reads "32 → 41" (with a tooltip "Impatient: aggression is 41 right now") instead of "32 (now 41: impatient)", which made the panel twice as wide. The panel title, "Car Properties", sits under the ← Road types / Follow row.
- **A refusal at a zipper** uses the existing `LetInSeconds` (4 s) as the "don't ask again" time.
- A car that changes lane runs Decide twice that tick (as in milestone 4), so its frustration counts that tick twice; too small to matter.
- **Fixes after Richard's first look (2026-12-17)**: weaving and drift now shrink with speed and are zero when a car is stopped (full at 22 mph and above, `FullWanderSpeed`). Below 4 mph (`MinChangeSpeed`) a car changes lanes only when its lane doesn't lead where it's going (a lane drop, or the lane its turn needs); no more lane changes for a small gain while stopped in a queue. Test: `StoppedCarsNeitherSwerveNorChangeLanesForNothing`.
