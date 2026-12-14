# Milestone 1: Skeleton

From [PLAN.md](PLAN.md), section 10:

> **Skeleton**: solution with `Traffic.Core`, `Traffic.Core.Tests` and the Godot project wired together; empty world with camera zoom/pan; fixed-timestep loop calling `Core`.

No roads, cars or editing yet. The point is a working foundation: the three projects build together, Core ticks on its own clock, and you can fly around an empty map.

---

## 1. Done when

- [ ] `dotnet build` at the repository root builds all three projects with no errors or warnings.
- [ ] `dotnet test` passes every test in `Traffic.Core.Tests`.
- [ ] Opening `Traffic.Godot` in Godot 4.8 (.NET) and pressing Play shows a window with a light green ground and a grid.
- [ ] Mouse wheel zooms toward the cursor, between about 2 miles and about 50 ft across the screen, and stops at those limits. `+` / `-` also zoom.
- [ ] Middle- or right-drag pans; WASD / arrow keys pan at a speed that feels the same at any zoom.
- [ ] The grid stays readable at every zoom (fine lines fade out when zoomed out).
- [ ] The bottom bar shows simulation time and tick count. Play/pause (and Space) stops and starts them; 1× / 2× / 4× / 8× visibly changes how fast they climb.
- [ ] `Traffic.Core` has no reference to Godot (enforced by a test).

---

## 2. Tools to install

| Tool | Version | Notes |
|---|---|---|
| .NET SDK | 10.0 | `dotnet --version` should print 10.x. |
| Godot | 4.8 stable, **.NET edition** | The standard edition can't run C#. Godot 4.8 requires .NET 10. |
| IDE | Visual Studio 2026, Rider, or VS Code with C# Dev Kit | Set it as Godot's external editor (Editor Settings → Dotnet → Editor). |
| Git | any | Optional but recommended; `.gitignore` below. |

---

## 3. Folder layout

The three projects sit side by side. This matters: Godot's `.csproj` compiles every `.cs` file under its own folder, so `Traffic.Core` must **not** be inside `Traffic.Godot/`.

```
E:\Projects\Traffic\
├── plans\
│   ├── PLAN.md
│   └── MILESTONE_1.md
├── Traffic.slnx                     solution for the IDE and dotnet CLI
├── Directory.Build.props            shared settings (net10.0, nullable, warnings)
├── .gitignore
├── Traffic.Core\
│   ├── Traffic.Core.csproj
│   └── Simulation\
│       ├── SimulationClock.cs
│       └── Simulation.cs
├── Traffic.Core.Tests\
│   ├── Traffic.Core.Tests.csproj
│   ├── SimulationClockTests.cs
│   ├── SimulationTests.cs
│   └── ArchitectureTests.cs
└── Traffic.Godot\
    ├── project.godot
    ├── Traffic.Godot.csproj
    ├── Main.tscn
    ├── Main.cs                      owns the Simulation, drives it each frame, bottom bar
    ├── CameraController.cs          zoom/pan
    └── GroundView.cs                ground color + grid
```

`Directory.Build.props` (applies to all three projects):

```xml
<Project>
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
  </PropertyGroup>
</Project>
```

`.gitignore`: `bin/`, `obj/`, `.godot/`, `.vs/`, `.idea/`, `*.user`.

---

## 4. Setup steps

> Done 2026-12-14: all these files already exist in `E:\Projects\Traffic`. The steps below are kept as a record of how they were made.

1. **Create the Godot project.** In the Godot 4.8 .NET project manager, create a project named `Traffic.Godot` in `E:\Projects\Traffic\Traffic.Godot` (Compatibility or Forward+ renderer; Forward+ keeps the later 3D view open). Create a C# script once so Godot generates `Traffic.Godot.csproj`.
2. **Edit `Traffic.Godot.csproj`** so it looks like this (Godot's generated file plus the reference):
   ```xml
   <Project Sdk="Godot.NET.Sdk/4.8.0">
     <PropertyGroup>
       <EnableDynamicLoading>true</EnableDynamicLoading>
     </PropertyGroup>
     <ItemGroup>
       <ProjectReference Include="..\Traffic.Core\Traffic.Core.csproj" />
     </ItemGroup>
   </Project>
   ```
3. **Create Core and tests** from `E:\Projects\Traffic`:
   ```
   dotnet new classlib -n Traffic.Core
   dotnet new xunit   -n Traffic.Core.Tests
   dotnet add Traffic.Core.Tests reference Traffic.Core
   dotnet new sln -n Traffic
   dotnet sln add Traffic.Core Traffic.Core.Tests Traffic.Godot\Traffic.Godot.csproj
   ```
   Delete the template's `Class1.cs` and `UnitTest1.cs`. Remove `TargetFramework` / `Nullable` / `ImplicitUsings` from the generated `.csproj` files, since `Directory.Build.props` sets them.
4. **Godot's Build button** needs no setup: Godot 4.8 builds `Traffic.Godot.csproj` directly, without a solution file (checked 2026-12-14). On first open Godot adds a `.cs.uid` file next to each script and a `<TargetFramework>` line to `Traffic.Godot.csproj`; both are normal, commit them.
5. **Window settings** (Project Settings → Display → Window): title "Traffic Simulator", size 1600 × 900, resizable. Main scene: `Main.tscn`.

---

## 5. Traffic.Core

Namespace: `Traffic.Core` for both classes (not `Traffic.Core.Simulation`, which would clash with the `Simulation` class).

Only the simulation clock and an empty simulation are needed now. No units, random numbers, settings or network classes until a milestone uses them.

### `SimulationClock`
Turns real elapsed time into a whole number of fixed simulation steps. Pure arithmetic, no Godot.

| Member | Meaning |
|---|---|
| `const double StepSeconds = 0.05` | 20 Hz fixed step. |
| `const int MaxStepsPerAdvance = 40` | Cap after a long stall (window dragged, debugger break) so the sim doesn't try to "catch up" for seconds. Excess time is dropped. |
| `bool Paused` | When true, `Advance` returns 0 and builds up no time. |
| `int SpeedMultiplier` | 1, 2, 4 or 8. Any other value throws `ArgumentOutOfRangeException`. |
| `int Advance(double realSeconds)` | Adds `realSeconds × SpeedMultiplier` to an internal accumulator; returns how many whole steps fit and keeps the remainder. Negative input throws. |
| `double Alpha` | Accumulator ÷ `StepSeconds` (0–1): how far between the last step and the next. Views use it later to interpolate car positions. |

### `Simulation`
The object Godot talks to. In this milestone it has no world contents yet.

| Member | Meaning |
|---|---|
| `SimulationClock Clock` | The clock above. |
| `long Tick` | Steps run so far. |
| `double SimTimeSeconds` | `Tick × StepSeconds`. |
| `void Advance(double realSeconds)` | Asks the clock for a step count and calls `Step()` that many times. |
| `void Step()` | One fixed step. For now only increments `Tick`; later milestones add spawning, cars and lights here. |

---

## 6. Traffic.Core.Tests

`SimulationClockTests`
- 1.0 s at 1× → 20 steps.
- 0.5 s at 4× → 40 steps; 0.25 s at 8× → 40 steps (both just at the cap, not over it).
- Two calls of 0.03 s → 0 steps then 1 step (remainder carries over); `Alpha` is 0.2 after the second call.
- Paused: 1.0 s → 0 steps, and un-pausing doesn't release stored time.
- A 10 s stall → exactly `MaxStepsPerAdvance` steps, and the next small call isn't inflated by leftover time.
- `SpeedMultiplier = 3` and `Advance(-1)` both throw.

`SimulationTests`
- `Advance(1.0)` at 1× → `Tick == 20`, `SimTimeSeconds == 1.0`.
- Paused → `Tick` unchanged.

`ArchitectureTests`
- `typeof(Simulation).Assembly.GetReferencedAssemblies()` contains no name starting with `Godot`. This keeps the core-has-no-Godot rule from PLAN.md section 3 from slipping.

---

## 7. Traffic.Godot

World units in Godot are **meters**, matching Core: 1 Godot unit = 1 m. Camera zoom is therefore pixels per meter.

### `Main.tscn`
```
Main (Node2D, Main.cs)
├── Ground (Node2D, GroundView.cs)
├── Camera (Camera2D, CameraController.cs)
└── UI (CanvasLayer)
    └── BottomBar (PanelContainer, anchored bottom, full width)
        └── HBox
            ├── PlayPause (Button)
            ├── Speed1x / Speed2x / Speed4x / Speed8x (Buttons in a ButtonGroup, toggle mode)
            └── Status (Label: "Time 00:01:23   Tick 1660")
```

### `Main.cs`
- Creates one `Simulation` in `_Ready`.
- `_Process(delta)`: `simulation.Advance(delta)`, then updates the Status label (time as hh:mm:ss).
- Buttons and the `toggle_pause` action set `Clock.Paused` / `Clock.SpeedMultiplier`. The play/pause button shows ▶ or ❚❚. Bar buttons have focus mode None, so Space never also presses a focused button.
- Uses `_Process` rather than `_PhysicsProcess`: Core's clock decides the step count, so Godot's physics tick isn't involved.

### `CameraController.cs` (on the `Camera2D`)
Named constants, since they'll be tuned:

| Constant | Value | Meaning |
|---|---|---|
| `MaxViewWidthFeet` | 10 560 (2 miles) | Most zoomed-out view width. |
| `MinViewWidthFeet` | 50 | Most zoomed-in view width. |
| `WheelZoomFactor` | 1.1 | Zoom change per wheel notch or key press. |
| `KeyPanScreensPerSecond` | 0.75 | Keyboard pan speed as a fraction of the visible width, so it feels the same at any zoom. |

- Zoom limits are computed from the current viewport width each time (so resizing the window keeps the "2 miles / 50 ft across" meaning).
- **Zoom toward cursor**: record the world point under the mouse, change zoom, move the camera so that same world point is under the mouse again.
- **Drag pan**: middle or right button held; move the camera by the mouse delta divided by zoom.
- **Keys**: `pan_left/right/up/down`, `zoom_in/out` actions (see input map).
- Starting view: centered on (0, 0), about 1 000 ft across.

### `GroundView.cs`
- Fills the visible area with light green (`#A8C98F`, tweakable) in `_Draw`.
- Grid lines at 10 ft, 100 ft and 1 000 ft (3.048 m, 30.48 m, 304.8 m). Draw only levels whose spacing on screen is at least `MinGridPixelSpacing = 8` px; the coarser the level, the darker the line. A level fades in between 8 px and `FullGridPixelSpacing = 24` px so lines don't pop in. Lines use width −1, Godot's always-1-px line, so no division by zoom is needed.
- Redraws (`QueueRedraw`) when the camera moves or zooms, drawing only the visible area.

### Input map (`project.godot` → Input Map)

| Action | Keys |
|---|---|
| `pan_left` | A, Left |
| `pan_right` | D, Right |
| `pan_up` | W, Up |
| `pan_down` | S, Down |
| `zoom_in` | `+` / `=`, keypad + |
| `zoom_out` | `-`, keypad − |
| `toggle_pause` | Space |

---

## 8. Task order

1. Install tools (section 2).
2. Create the folder layout, Godot project, Core and test projects, solution, `Directory.Build.props`, `.gitignore` (sections 3–4). Commit.
3. Write `SimulationClock` + its tests until green.
4. Write `Simulation` + its tests, and the architecture test.
5. Build `Main.tscn` with the bottom bar and `Main.cs`; confirm time/tick update, pause and speed buttons work.
6. Add `GroundView` (fixed zoom first), then `CameraController` with zoom limits, zoom-to-cursor and both pan methods.
7. Add the grid level-of-detail rule; check readability from 2 miles to 50 ft.
8. Walk through section 1's checklist. Commit and tag `milestone-1`.

---

## 9. Not in this milestone

Roads, Nodes, Curve points, markings, the left toolbar, top bar, Settings…/Driver… dialogs, units conversion, save/load, cars, random numbers. All start in milestone 2 or later.

---

## 10. Checks during setup

- **Godot.NET.Sdk version**: `4.8.0` is published on NuGet and matches Godot 4.8 stable; if the editor generates a different version string, keep the editor's.
- **Solution format**: .NET 10 creates `Traffic.slnx` by default. VS 2026 and Rider open it; if your IDE doesn't, use `dotnet new sln --format sln` instead.
- **Godot Build button**: no setup needed (setup step 4).
