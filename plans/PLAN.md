# Traffic Simulator: Plan

A top-down 2D traffic sandbox. You draw roads, they snap together into a network, and cars driven by individual "personalities" travel it, obeying (or not) signs, lights and each other.

> **Assumptions to confirm** are marked **[A]** throughout and collected in section 11.

---

## 1. Goals and non-goals

**Goals**
- Build a road network interactively and watch traffic flow on it in real time.
- Cars behave semi-realistically, and differently from each other, based on personality traits.
- Optional accidents.
- Configurable, realistic traffic lights.
- Smooth zoom and pan from a whole-city view down to a single intersection.

**Non-goals (v1)** (confirmed)
- 3D graphics, terrain, elevation, bridges/overpasses. (A 3D view is a likely later addition, so the architecture in section 3 keeps the door open.)
- Pedestrians, cyclists, buses, trucks (cars only; vehicle *types* can come later).
- Scientific-grade calibration against real traffic data.
- Multiplayer or online features.

---

## 2. Tech stack

| Concern | Choice | Why |
|---|---|---|
| Language | **C# / .NET 10** (confirmed) | Your pick; a good way to refresh on modern .NET. |
| Engine | **Godot 4.8, .NET edition** (confirmed) | Native desktop app, free/open source, good 2D *and* 3D, C# is first-class. Godot 4.8 requires .NET 10 for C# projects. |
| Rendering (v1) | Godot **2D**: `Node2D` + custom `_Draw()` for roads, `MultiMeshInstance2D` for cars | One draw call for thousands of cars; roads redraw only when edited. |
| UI | Godot **Control** nodes (toolbar, panels, sliders) | Built in; no extra UI library. |
| Tests | **xUnit** on the simulation library | The simulation has no Godot dependency, so it tests like any .NET library. |
| Save files | **JSON** via `System.Text.Json` | Human-readable, built into .NET. |
| Platforms | Windows first; Godot can also export macOS/Linux **[A]** | |

---

## 3. Architecture

The key rule: **the simulation, the road data and the road markings live in `Traffic.Core`, and Core knows nothing about Godot.** Core is a plain C# class library. Godot handles drawing and interaction: the drawing tools, snapping and selecting objects happen there, and turn into Core commands. Some coupling between the two is fine (confirmed); the test is that a 3D view can be added later by replacing the Godot drawing and tools, while the simulation, data and markings stay in Core untouched.

```
Traffic.sln
├── Traffic.Core/          plain .NET class library, no Godot reference
│   ├── Network/           nodes, roads, curve points, lanes, connectors, junction control, signs
│   ├── Geometry/          Bézier centerlines, lane offsets, marking layout (which lines, yellow/white,
│   │                      solid/dashed, where): the source of data and logic for road markings
│   ├── Editing/           network change commands: add/connect/split/merge/delete, node roles and
│   │                      rate resets, connector regeneration, undo/redo
│   ├── Simulation/        clock and stepping, spawning, routing, cars, personalities, IDM/MOBIL/strategic,
│   │                      signs and memory, lights, accidents, statistics and logs
│   ├── Settings/          Settings… and Driver… values, defaults for new objects
│   ├── Units/             SI ↔ mph/feet conversions
│   └── Persistence/       JSON save/load (map + its settings)
├── Traffic.Core.Tests/    xUnit tests for everything above
└── Traffic.Godot/         the Godot project (references Traffic.Core); no traffic rules here
    ├── Views2D/           draws the road/marking geometry and car/light snapshot Core provides
    ├── Camera/            pan/zoom, screen ↔ world conversion
    ├── Tools/             drawing tools, snapping, ghost previews, selecting objects → Core commands
    └── UI/                toolbar, property panels, dialogs, stats bar: show Core data, send Core commands
```

```
 input ─▶ Tools ──commands──▶ Traffic.Core.Editing ──▶ Network
                                                         │
 Godot _PhysicsProcess ──Step(dt)──▶ Traffic.Core.Simulation (reads Network)
                                                         │
 Views2D (today) / Views3D (later) ◀──read-only snapshot─┘
```

- **One-way dependency**: `Traffic.Godot` references `Traffic.Core`, never the reverse. Core uses `System.Numerics.Vector2`, not Godot's `Vector2`.
- **Internally, world units are meters** (and m/s), in a flat x/y plane; the physics formulas are simplest in SI. **Everything the user sees is in US units**: mph for speeds, feet for lengths, 0–60 mph times for acceleration. Nodes carry an unused `Elevation` field (default 0) so a 3D view, bridges or hills can come later without changing the save format.
- **Fixed timestep** (e.g. 20 Hz) owned by Core's simulation clock: Godot calls `Advance(realSeconds)` once per frame, and Core decides how many fixed steps to run from the pause state and speed (1×–8×). Deterministic and independent of frame rate.
- **Seeded random number generator** so a scenario replays identically (useful for debugging accidents).
- Views read a per-tick **snapshot** (car positions, headings, light states) and interpolate between ticks for smooth motion. They never mutate the simulation; edits go through command objects, which also gives undo/redo for free.
- **Path to 3D later**: add `Views3D/` with a `Camera3D`, extruded road meshes and car models, reading the same snapshot and marking geometry. The simulation, network commands, marking data and save files stay as they are; the 3D view gets its own drawing, tools and selection.

**Where things live**

| Concern | Traffic.Core | Traffic.Godot |
|---|---|---|
| Road drawing tools | Applies the result as commands: add Nodes/roads, connect, split | Tool state (chain drawing, dragging), snapping, ghost preview, rejecting bad placements |
| Connect, split, merge, delete | The rules: Node roles by road count, merge-to-longer-road, curve refit, rate loss/restore, connector regeneration | Tells Core what the user did |
| Selection | — | Picking which Node, Curve point, road, sign or car was clicked |
| Properties panels | Property values, validation, edits as undoable commands, derived values (reaction time, remembered vs actual limit, "Doing:") | Displays values, sends edits |
| Settings… / Driver… | Settings model, defaults applied to new objects, "Apply to all existing", trait distributions | Dialog widgets |
| Undo / redo | Command stack | Buttons and shortcuts call it |
| Simulation | Clock and stepping, spawning, destinations, A\*, driver models, signs and memory, mistakes, lights, collisions, accident log, statistics | Shows the snapshot and stats |
| Road markings | Source of data and logic: which lines exist, color, solid/dashed, positions; signal head positions and states | Draws them |
| Presentation | — | Camera, zoom/LOD, interpolation between ticks, color modes, follow-car camera |
| Persistence and units | JSON save/load, SI ↔ mph/feet | Calls them; formats numbers for display |

---

## 4. Road network

### 4.0 Driving side: right-hand traffic
The simulator uses **right-hand traffic with US conventions** throughout. Everything that depends on the side of the road follows from this:

| Area | Rule |
|---|---|
| Lanes | Cars drive on the **right**. On a two-way road, each direction's lanes are to the right of the yellow center line. |
| Markings | **Yellow** lines are always on the driver's **left** (center line, left edge of divided and one-way roads); **white** edge lines on the right. |
| Lane use | Keep right except to pass; slower traffic uses the rightmost lane. The leftmost lane is for left turns and passing. |
| Passing | **On the left only**, crossing a dashed yellow line on two-way roads. Undertaking (passing on the right) on multi-lane roads is a rule-breaking behavior (section 5.1). |
| Turns | **Right turns** are the short, tight turn from the rightmost lane. **Left turns** cross oncoming traffic from the leftmost lane (or a left-turn pocket / center turn lane) and must **yield to oncoming traffic** unless they have a protected green arrow. |
| Red lights | **Right on red** after a full stop is allowed by default (configurable per light, section 6). |
| Roundabouts | Traffic circulates **counter-clockwise**; entering traffic turns right into the circle and **yields to traffic already circulating** (coming from the left). |
| Merges | Where one-way roads join (e.g. an on-ramp), the joining road merges from the **right**; exits split off to the right **[A]**. |
| Signs | Speed limit and other signs stand on the **right side** of the road, facing oncoming drivers. |
| U-turns | Made to the left, from the leftmost lane. |
| Stop signs | All-way stop ties: the car on the **right** goes first. |
| Uncontrolled intersections | Yield to the car on the **right**; left turns yield to oncoming traffic. |

The connectors, lane offsets, MOBIL lane changing and rendering all read this one setting. It's stored as a world setting so a left-hand option could be added later without rework **[A]**.

### 4.1 Data model
The network is deliberately simple, in the style of floor-plan editors: **every road is two Nodes and one Curve point.** There are only two kinds of point.

- **Node**: sits at each end of every road. Roads that meet share a Node. What a Node does depends on how many roads touch it:

  | Roads at the Node | What it is |
  |---|---|
  | 1 | A **road end**: generator/sink rates (section 4.5), optional cul-de-sac bulb. **The only kind of Node that can generate or absorb cars.** |
  | 2 | A **joint** between two roads (a bend, or a change of road type). Can be deleted to merge the two roads (section 4.3). |
  | 3 or more | An **intersection**, with junction control: none / yield / stop sign / all-way stop / traffic light / roundabout. |

- **Curve point**: exactly **one per road**, a grab handle that starts at the road's midpoint (straight road). Dragging it bends the road into a smooth arc that passes through the handle. A road that needs more than one bend is drawn as several roads joined at Nodes.
- **Road**: Node A, Node B, Curve point, **road type** and properties (section 4.4). Its centerline is a quadratic Bézier computed from the three points, and its **lanes** are offsets from that centerline.
- **Lane**: direction, width (derived from the road's width, section 4.4), allowed movements at its end (left / straight / right / U-turn). Speed limits come from signs, not lanes (section 4.6).
- **Connector**: generated automatically inside each Node, a short path linking an incoming lane to an outgoing lane. Cars follow lanes, then connectors, then lanes.

Because a road is just three points, saving, undo, hit-testing and the later 3D view all stay simple.

Lengths are shown in feet; 1 lane ≈ 12 ft, so zoom and car sizes are realistic.

### 4.2 Road types

| Type | Lanes | Divider | Notes |
|---|---|---|---|
| Single lane | 1 each way | Dashed yellow center (passing allowed) | Residential default. |
| Two lane | 2 each way | Double solid yellow center | Arterial. |
| Two lane divided | 2 each way | Median (grass/concrete strip) | Left turns only at junctions/median cuts. |
| One-way road | 1–4, one direction | None | Direction arrow shown; reversible with a tool. Yellow edge line on the left, white on the right. Also the building block for highways and ramps (below). |
| Turn lane (modifier) | +1 | — | Added to the approach of a junction: left-turn pocket, right-turn pocket, or center two-way-left-turn lane. |
| Roundabout | 1–2 circulating | Central island | Not drawn as a road: it is a junction control on an intersection Node (3+ roads). The Roundabout tool turns a Node into one, sized by a diameter property **[A]**. Counter-clockwise circulation; entries yield to circulating traffic. |
| Cul-de-sac | 1 each way | None | A road whose end Node (where you finish drawing) gets a round turnaround bulb. Cars turn around in it; that Node is a road end with generator/sink rates (section 4.5). |

**Divided highways and ramps are not separate types** (confirmed): a divided highway is just **two one-way roads** side by side with high speed limit signs, and a ramp is a one-way road joining one of them at a Node. The editor doesn't validate how they're connected; if someone wires a highway into a strange junction to see what breaks, that's allowed.

Each type has defaults (width, lane count) that can be changed per road afterward (section 4.4).

### 4.3 Building roads (editor)
- **Road toolbar** (left side of the window, section 8.3): a Select button, then one button per road type from section 4.2 (with an icon showing its markings). Click a road type, then draw. Esc or Select returns to selecting.
- **Drawing**: click to place the first Node, then each further click places another Node, creating a straight road between it and the previous one (a chain of roads). Double-click/Enter finishes, Esc cancels the road in progress. A ghost road previews the result at its real width. Curves are added afterward by dragging Curve points.
- **Grid / angle snapping** toggle (snap to 15° increments and a 10 ft grid).
- **Connecting** (all connections happen at Nodes):
  - **Onto a Node**: a click within a snap radius of an existing Node uses that Node, so the new road joins there.
  - **Onto the middle of a road**: a click on an existing road adds a Node at that spot, **splitting** the existing road in two, and the new road ends on that Node (a T intersection).
  - **Across a road** **[A]**: a new road drawn straight over an existing one gets a Node at the crossing, splitting both into a cross intersection.
  - Too-close or near-parallel overlaps are rejected with a red ghost and a tooltip.
  - After any change, the affected Nodes **regenerate their connectors**: lanes line up by position, turn movements get assigned for right-hand traffic (leftmost lane = left/U-turn/straight, rightmost = right/straight, etc.). **No junction control is placed automatically** (confirmed): a new intersection starts **uncontrolled** until you add stop/yield signs, a traffic light or a roundabout. A joint between two different road types gets a **transition** (lane taper or merge).
- **Editing with the Select tool**:
  - **Drag a Node** to move it; every road attached to it follows.
  - **Drag a Curve point** to bend its road. Double-click it to straighten the road again.
  - **Add a Node** mid-road (double-click the road, or "Split road" in Road Properties) to split it into two roads with the same properties.
  - **Click a Node** to open **Node Properties** in the left panel: roads connected, junction control (intersections), generator/sink rates and cul-de-sac bulb (road ends), and a **Delete node** button.
- **Deleting**:
  - **Delete road** (Road Properties, or Delete key) removes the road. Nodes left with no roads disappear; the rest update their type by road count.
  - **Delete node** on a joint (2 roads) **merges** the two roads into one. The merged road keeps the properties of the longer road **[A]**, and its single Curve point is placed to best fit the old shape, so two separately bent roads may come out slightly smoother.
  - Delete node on a road end (1 road) deletes that road **[A]**; on an intersection (3+ roads) it is disabled, since there is no single road to merge into.
- **Undo / redo** for all edits.

### 4.4 Road properties
Clicking a road with the Select tool highlights it, and the left toolbar **switches from road types to the Road Properties panel** for that road. Changes apply immediately and can be undone. While it is selected, its two Nodes and Curve point show as handles for dragging.

```
┌ Road Properties ──────┐
│ ← Road types          │
│ Type   [Two lane  ▾]  │
│ Width  [  48 ] ft     │
│                       │
│ [ Delete road ]       │
└───────────────────────┘
```

- **← Road types** (or Esc, or clicking empty ground) deselects the road and brings the road types back.
- **Delete road** removes it (undoable).

**v1 properties**

| Property | Applies to | Notes |
|---|---|---|
| **Width** (feet) | Every road type | Total pavement width. Defaults per type (e.g. single lane 26 ft, two lane 48 ft). Lane widths are the width split evenly across the lanes; a warning appears if a lane drops below 9 ft. The drawing, connectors and car positions update to match. |
| **Bulb diameter** (feet) | Cul-de-sac | Size of the turnaround circle. Default 80 ft. |

Road type is shown in the panel too and can be switched (e.g. upgrade a two lane road to divided) without redrawing.

**Possible future properties** (not in v1; listed so the data model leaves room)
- Name (street name label)
- Lane count and per-lane width
- Direction (for one-way roads) and lane-use arrows
- Median width and type (painted, concrete, grass)
- No-passing zones (switch yellow center line between dashed and solid)
- Shoulders, curbs, sidewalks, bike lanes
- On-street parking lanes
- Surface condition / friction (wet, icy, gravel), affecting braking
- Street lighting (affects distraction at night)
- Grade / elevation (for the later 3D view)
- Vehicle restrictions (no trucks), tolls
- Traffic calming (speed bumps)

### 4.5 Road ends, generators and sinks
Every road has to start somewhere. **Rule: only a Node with exactly one road attached can be a generator/sink.** Joints (2 roads) and intersections (3+) never create or remove cars, and their Node Properties don't show rates.

- When a second road connects to a road end, it becomes a joint and **loses its generator/sink rates**; cars already queued for that exit re-route to another exit.
- When a Node drops back to one road (a road deleted, or a split undone), it becomes a road end again with the default rates. Undo restores the exact earlier rates.

A Node with only one road attached is a **road end**. Clicking it opens Node Properties, which for a road end shows:

| Property | Meaning | Default (from **Settings…**, section 8.4) |
|---|---|---|
| **Generator rate** | Cars created at this end, in cars per minute. Arrivals are random around this average (not evenly spaced), and a car only appears when there is room. | 10 / min (cul-de-sac: 0.1 / min) |
| **Sink rate** | Cars that can leave the map at this end, in cars per minute. If cars arrive faster than this, they queue on the road leading to it. | 20 / min (cul-de-sac: 2 / min) |
| **Default speed limit** | The limit every car created here starts out believing, until it sees a sign (section 4.6). | 35 mph (cul-de-sac: 25 mph) **[A]** |

- Either rate can be 0: a pure entry point (sink 0), a pure exit (generator 0), or a plain dead end (both 0, where cars just turn around).
- **Destinations**: a new car picks a destination among the other road ends with a sink rate above 0, weighted by sink rate, so busy exits attract more traffic. It then routes there with **A\*** over the lane graph (travel time weighted). Routes re-plan if the road is edited or a link stays jammed.
- End types: an **open end** (where a road runs off the edge of what you built: cars drive in from and out to "the world"), or a **cul-de-sac** (cars come from and go to the homes around the bulb).
- A global **traffic multiplier** (e.g. 0.5× to 3×) scales every generator rate at once, for quick rush-hour tests.
- Live counters on each end (generated, absorbed, queued) show in its panel; an overlay toggle shows them on the map.
- Possible future end properties: time-of-day schedules, destination preferences (e.g. "most cars from here go downtown"), vehicle mix.

### 4.6 Speed limit signs
- **Placing**: a **Speed limit sign** tool in the left toolbar. Click a spot on a road to place a sign there; it stands on the **right side** of the road for the direction of travel nearest where you clicked (for a two-way road, place one per direction). Signs sit at a position along a road, so they move with it when the road is reshaped, and are kept on the correct piece when a road is split or merged.
- **Sign properties** (click a sign): limit value (15–90 mph in steps of 5), direction it applies to, and **Delete sign**.
- **Units**: mph.
- The **actual limit** at any point is the last sign passed in that direction, or the generator's default if there is none. It's used for stats and for judging speeding in the accident log.

**Driver speed limit memory**
- Each car remembers one value: the **last speed limit it saw**. A new car starts with its generator Node's default limit.
- When a car passes a sign, it may **miss it**. The chance of missing grows with **distraction** (main factor) and **intoxication** **[A]**; a fully attentive, sober driver never misses one. A missed sign leaves the old remembered limit in place.
- The memory carries across intersections and turns: a driver who turns from a 45 mph road onto a 25 mph street keeps thinking 45 until they see (and notice) a 25 sign. That's realistic and a deliberate source of speeding.
- Speed is chosen from the **remembered** limit, not the actual one; personality then decides how far over or under they drive (section 5.1). So a rule breaker may knowingly ignore a limit they saw, while a careful but distracted driver may speed without knowing it.

---

## 5. Driver behavior

### 5.1 Personality traits
Every trait is named for the **bad** behavior and scored **0 to 100**: **0 is a perfect driver, 100 is the worst case.** That way every slider reads the same way: higher means more trouble.

| Trait | 0 (perfect) | 100 (worst) |
|---|---|---|
| **Aggression** | Gentle acceleration, big gaps | Hard acceleration, tailgating, constant lane changes, forces merges |
| **Inconsideration** | Lets cars merge, yields at ambiguous junctions, keeps the box clear | Ignores others, blocks intersections, never lets anyone in |
| **Rule breaking** | Obeys limits, full stops, signals | Speeds, rolls stops, runs late yellows and reds |
| **Distraction** | Full attention | Very slow reaction, late braking, drifts in lane, slow to go on green, misses signs. Covers phone use and any other inattention. |
| **Intoxication** | Sober | Badly impaired: slow reaction, weaving, misjudged gaps, speed swings |
| **Inexperience** (confirmed) | Smooth, confident at roundabouts and merges | Drives slower, often below the limit; hesitant, needs huge gaps, brakes unexpectedly, occasionally crosses lane lines or ends up on the wrong side of the street (see below) |
| **Impatience** (confirmed) | Stays steady in traffic | Turns aggressive quickly when stuck behind slow cars |
| **Indecision** | Decides promptly | Changes lanes late or aborts halfway, brakes suddenly approaching a fork or turn, hesitates at intersections even when the way is clear |
| **Unfamiliarity** | Knows the route | Very occasionally makes a wrong turn or suddenly turns around (see below) |
| **Slow reaction** | Quick reactions | Long reaction time (age, fatigue) that slows *everything*: braking, lane keeping, decisions (see below) |

Overconfidence is not a separate trait: it emerges from high inexperience plus high impatience (a novice who won't wait).

#### Driver settings (the **Driver…** dialog)
Each trait has a row in the Driver… dialog:

```
[x] Aggression       weight [====|-----]  40
[x] Distraction      weight [==|-------]  20
[ ] Intoxication     weight [---------]    -   (off: every driver scores 0)
```

- **Enable checkbox**: when off, the trait is 0 for every driver, so it has no effect at all. When on, each new car gets a **random score from 0 to 100** for that trait.
- **Weight (0–100)**: sets where that random score tends to land. **[A: interpretation to confirm]** The weight is the average score across all drivers for the trait: weight 20 means most drivers score low, with a few high outliers; weight 80 means most score high. Weight 0 is the same as off; weight 100 makes everyone the worst case. (Intoxication and unfamiliarity are the exception, below.)
- Scores are drawn from a **Beta distribution** with mean = the weight and one global spread (±15 points at weight 50, narrowing near 0 and 100), so every run has a realistic spread rather than identical drivers and the average stays exactly the weight (confirmed, section 11 item 14; details in MILESTONE_5.md section 4.1).
- **Intoxication** and **Unfamiliarity** are either-or: a driver is drunk or sober, unfamiliar with the area or not (GPS and local knowledge keep most at 0). Their weight is the **% of drivers who have the trait**. Those drivers score 100 × Beta(mean 0.70), mostly 55–85; everyone else scores 0.
- Changes apply to **newly spawned cars**; a "re-roll all drivers" button applies them to cars already on the road.
- Presets can be saved and loaded (e.g. "Sunday morning", "Rush hour", "Friday night").

#### How scores become driving
Scores feed into concrete driving parameters rather than ad-hoc rules (↑ means a higher score raises the parameter):

| Parameter | Driven mostly by |
|---|---|
| Desired speed (relative to the driver's **remembered** limit, section 4.6) | aggression ↑, rule breaking ↑, inexperience ↓ |
| Chance of missing a speed limit sign | distraction ↑, intoxication ↑ |
| Following time gap | aggression ↓, inconsideration ↓ |
| Acceleration / braking used (share of the car's maximum, section 5.3) | aggression ↑ |
| Reaction time | slow reaction ↑ (main), distraction ↑, intoxication ↑ |
| Gap needed at merges/turns | aggression ↓, inexperience ↑, slow reaction ↑ |
| Lane-change eagerness | aggression ↑, impatience ↑ |
| Willingness to run yellow/red, roll stops | rule breaking ↑, aggression ↑ |
| Lane-keeping noise (weaving) | intoxication ↑, distraction ↑, slow reaction ↑ |
| Hesitation before going (junctions, lane changes) | indecision ↑, slow reaction ↑ |
| Wrong turns and turnarounds | unfamiliarity ↑ |
| Yielding to others | inconsideration ↓ |

#### Inexperience and speed
Inexperience **lowers the top speed a driver is willing to drive**, and can take it **below the speed limit**. The reduction scales with the score: at 100 the driver tops out about **15% under** whatever speed their other traits would choose (confirmed by Richard, 2026-12-17; e.g. 30 mph in a 35 zone); at 50 about 7.5% under; at 0 no change. It is applied after aggression and rule breaking, so an aggressive novice still drives slower than an aggressive expert.

#### Inexperience mistakes
Two random mistakes, each rolled **once per road a car enters** **[A: basis]**, with the chance scaled by the inexperience score (score 100 = the full rate, 50 = half, 0 = never):

| Mistake | Chance at score 100 | What happens |
|---|---|---|
| **Crossing a lane line** | 1% | The car drifts over a lane line (into the next lane or over the center line) for a few seconds, then corrects back. |
| **Wrong side of the street** | 0.01% | Usually when turning onto a road, the car takes the lane for oncoming traffic and drives against traffic until it notices (oncoming car, sign, or a few seconds) and moves back. |

- Other drivers react with normal IDM braking and MOBIL lane changes; with accidents off they always avoid it, with accidents on these are real crash risks and are logged as the cause.
- Car Properties shows the mistake while it is happening (e.g. "Doing: wrong side of road").

#### Slow reaction
Sets the driver's base **reaction time**, from about **0.7 s** at 0 to **2.0 s** at 100 **[A: range]**; distraction and intoxication add to it. Reaction time is a delay applied to the whole driver, not just braking: the car acts on what it perceived that long ago. So a slow driver:
- brakes late and harder for slowing traffic, lights and stop lines;
- corrects lane drift late, so weaves more within the lane;
- takes longer to notice a gap, a green light or a lane change opportunity, and to act on the strategic layer's lane target;
- reacts late to another driver's mistake (a bigger crash risk with accidents on).

#### Unfamiliarity mistakes
Rolled with very low chances, scaled by the unfamiliarity score like the inexperience mistakes **[A: rates and basis]**:

| Mistake | Chance at score 100 | What happens |
|---|---|---|
| **Wrong turn** | 1% per intersection passed (Richard, 2026-12-17) | Takes a different exit than its route; A\* re-routes from there. |
| **Turning around** | 0.1% per road entered | Decides it's going the wrong way and turns around at the next safe spot (a U-turn where allowed, a cul-de-sac, or a turn at the next intersection), then re-routes. |

#### Indecision
- Lane changes for a turn start, pause or abort halfway, and often happen later than the strategic layer wanted.
- Near a fork or turn, sudden braking while "choosing", a hazard for tailgaters.
- At stop signs, yields and unprotected lefts, waits longer than needed even with a clear gap, and may let several acceptable gaps pass.

Some scores drift during a trip (e.g. impatience pushes aggression up while stuck in traffic), which makes jams feel organic.

### 5.2 Driving models (the "rules") (confirmed)
Each driver thinks in three layers, the standard structure in traffic simulation. Each layer feeds the one below it:

| Layer | Question it answers | Model | How often |
|---|---|---|---|
| **Strategic** | Which way am I going, and which lane do I need for it? | A\* route (section 4.5) + lane targeting below | On spawn, on re-route, and when approaching each junction |
| **Tactical** | Should I change lanes now? | **MOBIL**, with a bias toward the target lane | Every tick |
| **Operational** | How hard do I accelerate or brake? | **IDM** | Every tick |

**Strategic layer: lane targeting**
- From its route, each car knows its next turn or exit and which lanes allow that movement (e.g. "left turn at the next Node: leftmost lane or left-turn pocket"). That set is its **target lanes**.
- **Urgency** rises from 0 to 1 as the distance to the turn shrinks. Urgency adds a **bias to MOBIL's incentive** toward the target lanes: a small nudge far away, overriding everything else close to the turn.
- As urgency grows the driver also **accepts smaller gaps**, and near the end will **slow down or stop** to wait for a gap to merge, rather than drive past the turn.
- **Personality** sets when urgency starts: low inexperience and low aggression move over early and calmly; aggressive or impatient drivers stay in the fast lane and cut over late; distraction can make a driver notice late (urgency starts late and rises steeply).
- **Courtesy**: drivers already in the target lane with low inconsideration ease off to open a gap for a car signaling to merge; inconsiderate ones close it.
- **Missed turn**: if a car can't get over in time, it carries on and A\* re-routes from where it is. It never stops dead on a through lane except at its last chance point.

**Tactical and operational layers**
- **Car following**: the **Intelligent Driver Model (IDM)**, a well-known, stable model for speed and spacing, with the parameters above. Reaction time is modeled by having each car act on what it perceived *N* ms ago.
- **Lane changing**: **MOBIL** (decides a lane change if it helps the driver more than it hurts followers). Its "politeness" factor is the inverse of *inconsideration*. Right-hand rules are built in: a bias to keep right, passing on the left, and passing on the right only for high rule breaking. Required lane changes come from the strategic layer's target lanes and urgency (above).
- **Junctions**:
  - Uncontrolled intersection (the default for new intersections): slow down, yield to traffic from the right, left turns yield to oncoming; inconsiderate and aggressive drivers may barge through.
  - Stop sign: decelerate to 0, wait, then go when the gap is acceptable. Rule-breakers roll through.
  - Yield / roundabout entry: gap acceptance against circulating/priority traffic (at roundabouts, traffic coming from the left).
  - Unprotected left turn: wait in the intersection or at the stop line for a gap in **oncoming** traffic; gap size set by aggression and inexperience.
  - Right on red: full stop, then go when the cross traffic from the left is clear; rule breakers may roll it.
  - All-way stop: first-come first-served queue; on a tie the car on the right goes first; drivers with low inconsideration wave others on.
  - Traffic light: see section 6. Yellow decision uses distance, speed and personality ("can I stop comfortably?" vs "I'll make it").
  - Don't-block-the-box: drivers with low inconsideration won't enter if there's no room on the far side.
- **Perception**: cars "see" a limited distance ahead and to the sides; distraction occasionally blanks perception for a short moment.

### 5.3 Car properties
Each car has two separate parts: the **car** (what the vehicle *can* do) and the **driver** (how much of that they *choose* to use). An aggressive driver in a slow car still accelerates slowly; a calm driver in a fast car rarely uses its full power.

**Car specs** are rolled when the car spawns, from ranges set in the **Settings…** dialog **[A]** (e.g. "mostly sedans, a few sports cars"):

| Spec | Example range |
|---|---|
| Length / width | 13–17 ft / 5.5–6.5 ft |
| Max acceleration | 0–60 mph in 14 s (sluggish) down to 5 s (sporty) |
| Max braking | Stopping distance from 60 mph: 200 ft down to 120 ft |
| Top speed | 95–155 mph |
| Color | random, or set by the active color mode |

Possible future specs: vehicle class (truck, bus, motorcycle), mass, turning radius, brake condition.

**Clicking a car** selects it, highlights its route on the map, and switches the left toolbar to the **Car Properties** panel:

```
┌ Car Properties ───────────────┐
│ ← Road types      [Follow ◉]  │
│ CAR                           │
│ Size        15 × 6 ft         │
│ 0–60 mph    8.6 s             │
│ 60–0 mph    140 ft            │
│ Top speed   120 mph           │
│ DRIVER                        │
│ Aggression     ███████░░░ 72  │
│ Inconsiderate  ███░░░░░░░ 31  │
│ Rule breaking  █████░░░░░ 48  │
│ Distraction    ██░░░░░░░░ 18  │
│ Intoxication   ░░░░░░░░░░  0  │
│ Inexperience   ████░░░░░░ 40  │
│ Impatience     ██████░░░░ 63  │
│ Indecision     ██░░░░░░░░ 22  │
│ Unfamiliarity  ███░░░░░░░ 30  │
│ Slow reaction  █████░░░░░ 55  │
│ Reaction time  0.9 s          │
│ Following gap  1.1 s          │
│ Desired speed  +12% of limit  │
│ NOW                           │
│ Speed 34 mph   Accelerating   │
│ Thinks limit 35 (actual 25)   │
│ Doing: changing lane left     │
│ From: North end  To: Elm cul- │
│       de-sac   ETA 1:40       │
│ [ Remove car ]                │
└───────────────────────────────┘
```

- **Car** section: the specs above.
- **Now** section also shows the limit the driver **remembers** next to the **actual** limit, so you can see when a sign was missed.
- **Driver** section: all ten trait scores as bars (disabled traits show 0 and are greyed out), plus the driving parameters they produce (reaction time, following gap, desired speed, share of max acceleration/braking used).
- **Now** section, updated live: speed, current acceleration/braking, what the driver is doing (following, changing lane, waiting for a gap, stopped at light), origin, destination and estimated time to arrive.
- **Follow** toggle keeps the camera centered on the car.
- **Remove car** deletes it from the simulation.
- v1 shows these values read-only **[A]**; editing a driver's scores live is a possible later addition.
- If the car leaves the map while selected, the panel says so and returns to road types.

Other ways to watch drivers:
- Optional color modes: color cars by any trait, by speed, or by delay.

---

## 6. Traffic lights

### 6.1 Configuration per intersection
- **Phases**: each phase lists which movements get green (e.g. N/S through + right, then N/S protected left, then E/W …). Auto-generated from the junction's geometry, then editable.
- **Timing per phase**: green, yellow, all-red clearance.
- **Left turns** (across oncoming traffic): protected (green arrow), permissive (flashing yellow arrow / yield to oncoming on green), or protected-permissive.
- **Right on red** (after a full stop): allowed by default, can be forbidden per light.
- **Modes**:
  - **Fixed time** (cycle repeats).
  - **Actuated**: induction-loop detectors on approaches extend green up to a max, skip phases with no demand.
  - **Flashing**: flashing red (all-way stop) or flashing yellow (caution) for night mode.
- **Coordination** (v2, confirmed): group lights on a corridor with a shared cycle and offsets for a "green wave".

### 6.2 Behavior
- Light state machine runs in the simulation tick, so it's deterministic.
- Lights are drawn as small signal heads at each stop line, showing the state for that lane (including arrows).
- Default timing for a newly placed light comes from Settings… and is adjusted to approach speed (standard yellow-time formula) **[A]**.

---

## 7. Accidents

- **"Allow accidents" checkbox** in the **Settings…** dialog (section 8.4), off by default (confirmed). Accidents only come from driver errors, never random events.
- **Off**: collisions are prevented; cars always brake in time, even impaired ones (they just drive badly).
- **On**: collision detection uses car bounding boxes (oriented rectangles). A crash happens when two boxes overlap, which can only result from personality-driven errors (late reaction, running a red, misjudged gap, weaving).
- **Weaving must be real**: up to milestone 5, weaving (up to 4 ft for a fully intoxicated driver) and inexperienced drivers' lane-line drift only change how the car is drawn. With accidents, the car's actual position must weave and drift too, so its bounding box can hit cars in the next lane (Richard, 2026-12-17).
- **On crash**: cars stop, show a crash marker, block their lanes for a configurable time, then are cleared. Traffic behind reroutes or merges around it.
- **Severity / frequency slider** to scale error likelihood for demo purposes.
- **Accident log**: time, location, cars involved and their traits, and probable cause (e.g. "ran red light: rule breaking 88, intoxication 70"). Click an entry to jump the camera there.

---

## 8. UI and rendering

### 8.1 Camera
- **Zoom**: Godot `Camera2D`, mouse wheel / trackpad pinch, zooming toward the cursor; range from a whole-town view (about 2 miles across the screen) down to a bumper view (about 50 ft across). Keyboard +/−.
- **Pan**: middle- or right-drag, WASD/arrow keys.
- **Level of detail**: at far zoom, lane markings and car details are dropped and cars become dots; at near zoom, full markings, signals and car shapes are drawn.

### 8.2 Road visuals
- Asphalt is **black/dark gray**.
- **White lines**: dashed between lanes going the same direction; solid at road edges and stop lines. **No crosswalks in v1** (confirmed); if added later they are decoration only.
- **Yellow lines**: separate opposing directions: dashed (passing allowed) on single lane roads, double solid on multi-lane roads, solid yellow on the left edge of divided roads.
- Speed limit signs drawn as small white circular/rectangular signs beside the road showing the number (hidden at far zoom).
- Turn arrows painted in turn lanes; medians in green/gray; roundabout island in green.
- Background: plain light green or gray ground with optional grid overlay.

### 8.3 Layout
```
┌──────────────────────────────────────────────────────┐
│ File  Undo Redo   Driver…   Settings…                │  top bar
├────────────┬─────────────────────────────────────────┤
│ Left       │                                         │
│ toolbar    │               map                       │
│ (road types│                                         │
│  OR        │                                         │
│  properties)                                         │
├────────────┴─────────────────────────────────────────┤
│ ▶ ❚❚  1× 2× 4× 8×   Traffic ×1.0   stats             │  bottom bar
└──────────────────────────────────────────────────────┘
```

- **Left toolbar** has two modes:
  - **Road types** (default): Select, one button per road type (section 4.3), then traffic light, stop/yield sign and speed limit sign tools.
  - **Properties**: shown when something is selected; replaces the road types. For a road it is the Road Properties panel with its Delete button (section 4.4). Cars show the Car Properties panel (section 5.3). Nodes show Node Properties (section 4.3): road end rates, junction control and lights, Delete node. "← Road types", Esc or clicking empty ground switches back.
- **Top bar**: file (new/save/load), undo/redo, **Driver…** (trait checkboxes and weights, section 5.1) and **Settings…** (section 8.4).
- **Bottom bar**: play/pause, speed (1×–8×), traffic multiplier (section 4.5), live stats (cars, average speed, throughput, accident count).
- **Save / load / new**, plus a few **sample maps** (grid town, highway built from one-way roads with ramps, roundabout).

### 8.4 Settings… dialog
Global options and the defaults that new objects start with. Changing a default affects only things created afterward; existing Nodes and roads keep their own values. An **"Apply to all existing"** button next to each default overwrites them in one undoable step **[A]**.

| Group | Settings |
|---|---|
| **Simulation** | **Allow accidents** checkbox (section 7), accident frequency slider, random seed. *Future:* **Rubbernecking** checkbox: drivers slow down to look when passing an accident or stopped car (not in v1). |
| **New road ends** | Default speed limit (35 mph), default generator rate (10 / min), default sink rate (20 / min) |
| **New cul-de-sacs** | Default speed limit (25 mph), generator rate (0.1 / min), sink rate (2 / min), bulb diameter (80 ft) |
| **New roads** | Default width per road type |
| **New traffic lights** | Default phase timings (green, yellow, all-red), right on red allowed |
| **New cars** | Ranges for size, 0–60 mph time, stopping distance and top speed (section 5.3) |
| **Editor** | Grid/angle snapping on/off, grid size |

Settings are saved with the map file, so each map keeps its own defaults **[A]**.

---

## 9. Performance targets **[A]**
- 2,000 cars at 60 fps on a mid-range laptop.
- Spatial index (uniform grid) for neighbor lookups and collision checks, inside `Traffic.Core`.
- Cars drawn with a single `MultiMeshInstance2D`; road geometry rebuilt only for roads that changed.
- Only optimize past this when a measurement asks for it.

---

## 10. Milestones

1. **Skeleton**: solution with `Traffic.Core`, `Traffic.Core.Tests` and the Godot project wired together; empty world with camera zoom/pan; fixed-timestep loop calling `Core`. Details: [MILESTONE_1.md](MILESTONE_1.md).
2. **Roads v1**: left road toolbar, Node/Curve point model, draw single-lane roads, connect and split at Nodes, drag Curve points, delete/merge Nodes, Road Properties panel (width, delete), render with markings, save/load. Details: [MILESTONE_2.md](MILESTONE_2.md).
3. **Cars v1**: road ends with generator/sink rates and default speed limit, speed limit signs and driver limit memory, A\* routing, IDM following, simple uncontrolled junctions. Details: [MILESTONE_3.md](MILESTONE_3.md).
4. **Road types**: multi-lane, divided, one-way (with merging where one-way roads join), turn lanes, cul-de-sacs, curves, transitions. Cars need lane changes to use these, so this milestone also brings **MOBIL lane changes** and **strategic lane targeting**, with every driver using the same default (average) parameters until milestone 5. Moved ahead of personalities at Richard's request (2026-12-14).
5. **Personalities**: trait model, car specs, parameter mapping (traits now tune the MOBIL and lane-targeting behavior from milestone 4), Car Properties panel.
6. **Junction control (signs only)**: stop signs, yield signs, all-way stop (with the car-on-the-right tie rule), unprotected left turns yielding to oncoming traffic. No traffic lights yet.
7. **Traffic lights** (section 6). Big enough to split into steps, each runnable on its own:
   1. **Signal model in Core**: a light controller per intersection Node, a state machine of phases (green, yellow, all-red), driven by the fixed simulation tick. Unit tests for phase sequencing and timing.
   2. **Placing and drawing**: traffic light tool, turning a Node into a signalized intersection, signal heads drawn at each stop line showing the state per lane.
   3. **Fixed-time, simple phases**: auto-generated two-phase plan (one road, then the other), all movements permissive. Cars stop on red, go on green.
   4. **Yellow decision**: each driver decides "stop or go" at the onset of yellow from distance, speed, car braking and personality; red-light running by rule breakers. Yellow time from approach speed.
   5. **Turn handling**: permissive left turns yielding to oncoming traffic, protected left arrows, protected-permissive, right on red after a full stop.
   6. **Phase editor**: Node Properties panel for lights: view and edit phases, which movements each phase serves, and timings. Defaults come from Settings….
   7. **Actuated mode**: detectors on approaches, gap-out and max-green, skipping phases with no demand.
   8. **Flashing modes**: flashing red (acts as all-way stop) and flashing yellow.
   9. **Edge cases and tests**: lights on roads of different widths and lane counts, editing roads while a light runs (the plan regenerates safely), deleting a light back to signs, and scenario tests checking no conflicting greens ever overlap.
8. **Roundabouts and highways**: roundabout junction control on Nodes; tuning merges and high-speed driving on highways built from one-way roads.
9. **Accidents**: Settings checkbox, collision detection, blockage, log; weaving and lane-line drift become real sideways movement, not just drawing (section 7).
10. **Polish**: stats, color modes, sample maps, undo/redo, LOD, performance pass, graphics.

Each milestone ends with something you can run and look at.

---

## 11. Assumptions to confirm

1. ✅ **Confirmed: Versions**: Godot 4.8 (.NET edition) on .NET 10. (Windows first is still an assumption.)
2. ✅ **Confirmed: Scope v1**: cars only, flat 2D world, no pedestrians/bridges.
3. ✅ **Confirmed: Driving models**: IDM for following, MOBIL for lane changes, plus a strategic lane-targeting layer, all parameterized by personality.
4. ✅ **Confirmed: Extra traits**: *inexperience* (including lane-line and wrong-side mistakes) and *impatience*.
   Still to confirm: the inexperience mistake chances are rolled once per road entered.
5. ✅ **Resolved: Divided highways** are two one-way roads with high speed limits; ramps are one-way roads too. No connection rules are enforced.
6. ✅ **Resolved: No auto-placed junction control.** New intersections start uncontrolled (yield to the right) until the user adds signs, lights or a roundabout.
7. ✅ **Confirmed: Accidents** default to off; when on, they only come from driver errors, not random events.
8. ✅ **Confirmed: Spawning and destinations** only at road ends (Nodes with exactly one road), via generator/sink rates; destinations weighted by sink rate.
9. ✅ **Confirmed: Light coordination** (green waves) deferred to v2.
10. **Performance target** of ~2,000 cars at 60 fps.
11. ✅ **Resolved: No crosswalks** in v1; decoration only if added later.
12. ✅ **Confirmed: 3D view** is planned for later, not v1; v1 only reserves room for it (Godot-free core, elevation field, snapshot-based views).
13. ✅ **Confirmed: Trait weight** means the average score across all drivers for that trait (section 5.1).
14. ✅ **Confirmed (2026-12-17): Distribution of randomness**: a Beta distribution with mean = weight and one global spread (±15 points at weight 50), no clamping needed and no per-trait spread setting. For the either-or traits, intoxication and unfamiliarity, the weight is instead the % of drivers who have the trait (score 100 × Beta(mean 0.70), others 0). See section 5.1.
