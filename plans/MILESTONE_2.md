# Milestone 2: Roads v1

From [PLAN.md](PLAN.md), section 10:

> **Roads v1**: left road toolbar, Node/Curve point model, draw single-lane roads, connect and split at Nodes, drag Curve points, delete/merge Nodes, Road Properties panel (width, delete), render with markings, save/load.

Still no cars. The point is a road network you can draw, reshape, delete, save and load, stored in `Traffic.Core` in the form milestone 3's cars will drive on. Only one road type (single lane, one lane each way, dashed yellow center) exists; the other types come in milestone 5.

> All of this milestone's assumptions were confirmed by Richard on 2026-12-14; see section 10.

---

## 1. Done when

- [ ] `dotnet build` builds all three projects with no errors or warnings, and `dotnet test` passes.
- [ ] The left toolbar shows **Select**, **Single lane** and a **Snap** checkbox.
- [ ] With Single lane active: click, click, click draws a chain of straight roads; double-click or Enter finishes the chain; Esc drops the ghost road and returns to Select (Select highlighted). A ghost road follows the mouse at its real width.
- [ ] The ghost turns red, with a reason next to the cursor, for a road that's too short or would loop back onto its own Node. Clicking a red ghost does nothing.
- [ ] Drawing a road less than 20° from another road at its start Node swings the ghost out to exactly 20° on that side instead of refusing it.
- [ ] Clicking on an existing Node joins the new road there. Clicking on the middle of a road splits it and joins there (a T). Drawing straight across a road splits both at the crossing (a +).
- [ ] With Snap on, the first point lands on a 10 ft grid, and later points snap to 15° angles and 10 ft lengths. Nodes and roads still win over the grid.
- [ ] With Select: hovering highlights the Node or road under the cursor. Dragging a Node moves it with its roads. Clicking a road selects it and shows its two Nodes and its Curve point as handles; dragging the Curve point bends the road through it; double-clicking it straightens the road. Double-clicking a road splits it there.
- [ ] Moves and bends that would make roads cross away from a Node, or break the length/angle rules, are refused: the handle stops at the last valid spot.
- [ ] Selecting a road swaps the toolbar to **Road Properties**: type (read-only for now), width in feet, Split road, Delete road. Width changes redraw at once; a warning shows when a lane drops below 9 ft.
- [ ] Selecting a Node shows **Node Properties**: what it is (road end / joint / intersection), how many roads, and Delete node. Delete on a joint merges its two roads; on a road end it deletes the road; on an intersection it is disabled.
- [ ] Delete key deletes the selected road or Node; Esc or "← Road types" or clicking empty ground deselects.
- [ ] Roads draw as dark asphalt with a dashed yellow center line and solid white edge lines. Markings stop short of intersections, and joints and intersections are filled so roads meet cleanly.
- [ ] Zoomed far out, markings are hidden; roads stay visible.
- [ ] File ▸ New / Open… / Save / Save As… (Ctrl+N / Ctrl+O / Ctrl+S) work. A saved map reloads identically. Unsaved changes prompt before New, Open and closing the window. A broken file shows an error and leaves the current map alone.

---

## 2. Tools

Nothing new. Same as milestone 1.

---

## 3. Folder layout

New files only; the milestone 1 files stay as they are except where noted.

```
E:\Projects\Traffic\
├── plans\MILESTONE_2.md
├── Traffic.Core\
│   ├── Units\Units.cs                   feet/meters (mph comes in milestone 3)
│   ├── Network\
│   │   ├── Node.cs
│   │   ├── Road.cs                      also RoadType
│   │   └── RoadNetwork.cs               nodes, roads, ids, Version, Clone
│   ├── Geometry\
│   │   ├── RoadCurve.cs                 the quadratic Bézier: points, tangents, split, flatten, closest point
│   │   ├── RoadShapes.cs                pavement outlines and join discs
│   │   └── MarkingLayout.cs             which lines, where, what color, dashes
│   ├── Editing\
│   │   ├── RoadAnchor.cs                where a drawn road starts/ends: Node, point on road, or free
│   │   └── NetworkEditor.cs             every edit and its rules
│   ├── Persistence\MapFile.cs           JSON save/load
│   └── Simulation\Simulation.cs         gains a Network property
├── Traffic.Core.Tests\
│   ├── RoadCurveTests.cs
│   ├── NetworkEditorTests.cs
│   ├── MarkingLayoutTests.cs
│   └── MapFileTests.cs
└── Traffic.Godot\
    ├── Main.cs / Main.tscn              grow: toolbar, top bar, views, tools
    ├── EditorState.cs                   active tool, selection, hover, snap flag
    ├── VectorExtensions.cs              System.Numerics.Vector2 ↔ Godot.Vector2
    ├── Camera\CameraController.cs       moved (milestone 1 file)
    ├── Views2D\
    │   ├── GroundView.cs                moved (milestone 1 file)
    │   ├── RoadsView.cs                 asphalt, joins, markings
    │   └── EditorOverlay.cs             hover, selection, handles, ghost road
    ├── Tools\
    │   ├── Picker.cs                    what's under the cursor; snapping
    │   ├── SelectTool.cs
    │   └── DrawRoadTool.cs
    └── UI\
        ├── LeftToolbar.cs               road types ⇄ properties
        ├── RoadPropertiesPanel.cs
        ├── NodePropertiesPanel.cs
        └── TopBar.cs                    File menu, dialogs, unsaved-changes prompt
```

Move `CameraController.cs` and `GroundView.cs` with Godot's FileSystem dock (drag into the new folders), so `Main.tscn` and the `.uid` files follow. Both files then use `Units.MetersPerFoot` from Core instead of their own copy of the constant.

---

## 4. Coordinates

Core and Godot use the **same** flat coordinates: meters, x to the right, **y down** (Godot's 2D convention), 1 Godot unit = 1 m. No flipping anywhere in the 2D view.

This matters for right-hand traffic. For a direction of travel `d = (dx, dy)`, the **right-hand side** is `(-dy, dx)`. Example: driving toward +x, the right side is +y (down on screen). Everything that offsets lanes or markings uses this one rule, as a helper `RoadCurve.RightNormal(t)`. The 3D view later maps Core (x, y) to Godot 3D (x, z), which keeps the same handedness.

---

## 5. Traffic.Core

Namespace `Traffic.Core` throughout, as in milestone 1. Core still has no Godot reference; it uses `System.Numerics.Vector2` (float). Lengths and widths are in **meters**; feet appear only in the UI.

### `Units`
| Member | Value |
|---|---|
| `const float MetersPerFoot` | 0.3048 |
| `float FeetToMeters(float)`, `float MetersToFeet(float)` | |

### `Node`
| Member | Meaning |
|---|---|
| `int Id` | Stable, saved in the map file. |
| `Vector2 Position` | |
| `float Elevation` | Always 0 for now; saved so 3D/bridges don't change the format (PLAN section 3). |

Setters are `internal`: only `NetworkEditor` and `MapFile` change the network. The test project gets `InternalsVisibleTo`.

### `Road` and `RoadType`
| Member | Meaning |
|---|---|
| `int Id` | |
| `int NodeA`, `int NodeB` | End Node ids. Drawing direction is A → B. |
| `Vector2 CurvePoint` | The handle. The road passes through it (section `RoadCurve`). Starts at the midpoint of A and B. |
| `RoadType Type` | `enum RoadType { SingleLane }` for now; the other types arrive in milestone 4. Saved as a string. |
| `float Width` | Total pavement width, meters. |

`RoadType` defaults live next to the enum: `DefaultWidth(SingleLane)` = 26 ft, `LaneCount(SingleLane)` = 2 (one each way). The Settings… dialog takes over the defaults in a later milestone.

### `RoadNetwork`
| Member | Meaning |
|---|---|
| `IReadOnlyDictionary<int, Node> Nodes`, `IReadOnlyDictionary<int, Road> Roads` | |
| `IReadOnlyList<int> RoadsAt(int nodeId)` | Roads touching a Node (kept as an index, updated on every edit). Its count is what makes the Node a road end (1), joint (2) or intersection (3+). |
| `NodeKind KindOf(int nodeId)` | `RoadEnd`, `Joint`, `Intersection`. |
| `RoadCurve CurveOf(int roadId)` | |
| `long Version` | Goes up by one on every change. Views redraw when it changes; the top bar compares it with the version last saved to know about unsaved changes. |
| `RoadNetwork Clone()` | Deep copy, ids and next-id counters included. Used by `NetworkEditor` to try an edit before doing it. |

Ids come from counters (`nextNodeId`, `nextRoadId`) that never reuse a number within a session; after loading they continue from the highest id in the file.

`Simulation` gets `public RoadNetwork Network { get; set; } = new();`. `Step()` doesn't use it yet.

### `RoadCurve` (Geometry)
A road's centerline is a **quadratic Bézier** through its three points. With ends `A`, `B` and handle `H`, the Bézier control point is

```
C = 2H − (A + B) / 2
P(t) = (1−t)²A + 2(1−t)t·C + t²B,   t in 0..1
```

so the curve passes exactly through `H` at `t = 0.5`, and a handle at the midpoint gives a straight road.

| Member | Meaning |
|---|---|
| `Vector2 PointAt(float t)`, `Vector2 TangentAt(float t)`, `Vector2 RightNormal(float t)` | Right normal per section 4. |
| `Vector2 DirectionFrom(Node end)` | Unit direction the road leaves a Node in (toward `C`, or toward the other end if `C` sits on the Node). Used for the angle rule. |
| `(RoadCurve first, RoadCurve second) SplitAt(float t)` | Exact de Casteljau split; each half gets its own handle at its `t = 0.5` point, so splitting doesn't change the road's shape at all. |
| `IReadOnlyList<(Vector2 point, float t)> Flatten()` | Polyline samples. Segment count = `ceil(total turn ÷ MaxTurnPerSegmentDegrees)`, at least 1, where total turn is the angle between the start and end tangents (a quadratic Bézier turns one way only, so this bounds every segment). `MaxTurnPerSegmentDegrees = 3`. A straight road is one segment. |
| `float Length` | Arc length of the flattened polyline. |
| `(float t, float distance) Closest(Vector2 point)` | Nearest point on the flattened curve, with `t` interpolated between samples. Used for picking and for splitting where the user clicked. |
| `static RoadCurve Through(Vector2 a, Vector2 handle, Vector2 b)` | |

### `NetworkEditor` (Editing)
Every change to the network goes through this class, and it owns the rules. The Godot tools never touch `Node` or `Road` directly.

**How each edit works**: apply it to `network.Clone()`, check the result, and if the check passes apply the same edit to the real network (ids match because the clone copied the id counters). Every edit therefore has two forms:

```csharp
string? CheckAddRoad(RoadAnchor from, RoadAnchor to)   // null = allowed, otherwise the reason (shown in the ghost tooltip)
int     AddRoad(RoadAnchor from, RoadAnchor to)        // returns the end Node's id, to continue the chain;
                                                       // throws InvalidOperationException(reason) if not allowed
```

`RoadAnchor` is where the user clicked, as decided by Godot's snapping:
- `RoadAnchor.AtNode(int nodeId)`
- `RoadAnchor.OnRoad(int roadId, float t)`: splits that road at `t` and uses the new Node
- `RoadAnchor.Free(Vector2 position)`: a new Node

| Edit | Behavior |
|---|---|
| `AddRoad(from, to)` | Resolves both anchors to Nodes (splitting roads for `OnRoad`), then finds every existing road the straight segment crosses (flattened-polyline intersection) and splits both at each crossing, in order along the new segment. The new road is therefore one or more roads ending in a chain of Nodes. New roads are `SingleLane` at the default width. |
| `MoveNode(nodeId, position)` | Moves the Node. Each attached road's Curve point moves by **half** the Node's movement, so a straight road stays straight and a bent one keeps roughly its bend. |
| `MoveCurvePoint(roadId, position)` | |
| `StraightenRoad(roadId)` | Curve point back to the midpoint. |
| `SplitRoad(roadId, t)` | New Node at `P(t)`; both halves keep the original's type and width, and the exact shape (`RoadCurve.SplitAt`). Returns the new Node id. |
| `SetRoadWidth(roadId, width)` | Allowed range 10–100 ft (`MinRoadWidthFeet`, `MaxRoadWidthFeet`). Not checked against neighbors; a wide road may overlap another visually. |
| `DeleteRoad(roadId)` | Removes the road; Nodes left with no roads are removed too. |
| `DeleteNode(nodeId)` | Road end (1 road): deletes that road. Joint (2 roads): **merges** them into one road from the far end of one to the far end of the other, keeping the type and width of the **longer** road. The merged road's Curve point is the point halfway along the old two-road path (by length), so the new curve passes through the middle of the old shape. Intersection (3+): refused ("Can't delete an intersection; delete a road instead"). |

Each method has a `Check…` partner the UI uses to grey out buttons or refuse a drag.

**The rules** (checked on the result, for every road and Node the edit touched):

| Rule | Constant | Reason shown |
|---|---|---|
| Road length ≥ 20 ft (confirmed) | `MinRoadLengthFeet = 20` | "Road too short" |
| Angle between any two roads at a Node ≥ 20° (confirmed; see below) | `MinJunctionAngleDegrees = 20` | "Roads too close in angle" |
| A road can't end where it starts | | "Road would loop onto itself" |
| No two roads between the same pair of Nodes | | "Those Nodes are already joined" |
| Roads never cross except at a shared Node | | "Would cross another road" |
| A merge can't produce a loop (both roads lead to the same Node) | | "Merging would make a loop" |

**How the angle is measured**: between the directions the two roads *leave* the Node (`RoadCurve.DirectionFrom`), from 0° to 180°. Splitting a straight road gives two roads leaving in opposite directions, so **180°**, which is always allowed; a right-angle T is 90°. Only narrow V shapes, where two roads leave the Node almost on top of each other, fall under 20°.

**Clamping instead of refusing** (Richard, 2026-12-14): `Vector2? ClampToMinAngle(int nodeId, Vector2 target)` takes the free end of a road being drawn from `nodeId` and, if its direction is within 20° of a road already leaving that Node, rotates it about the Node (same distance) to exactly 20° from that road, on the side it was already on (+20° or −20°). If that lands within 20° of another road at the Node, it tries the next boundary out; if no direction fits (roads packed less than 40° apart), it returns null and the road is refused. The rule lives in Core so the 3D view's tools get it too; Godot's `Picker` calls it. The angle rule in the table stays as the backstop for edits that can't be clamped: a road whose far end lands on an existing Node or road (both ends fixed), a crossing under 20°, and Node or Curve point drags. Those are still refused.

The last-but-one rule is the network's main **invariant**: two roads only meet at a Node they share. `AddRoad` keeps it by splitting at crossings; moves and bends keep it by refusing. Milestone 3's cars rely on it.

Junction control, connectors, generator/sink rates and lanes are **not** created in this milestone (section 9).

### `RoadShapes` (Geometry)
What the pavement looks like, for any view to draw:
- `Vector2[] Outline(Road)`: left edge then right edge reversed, both offset by `Width / 2` from the flattened centerline.
- `float JoinRadius(int nodeId)`: half the widest road at that Node.
- Every Node with 2+ roads gets a filled disc of that radius, so joints and intersections have no gaps or notches.

### `MarkingLayout` (Geometry)
The source of truth for road markings (PLAN section 3). `IReadOnlyList<Marking> For(RoadNetwork)`, where

```csharp
public enum MarkingColor { White, Yellow }
public sealed record Marking(Vector2[] Points, MarkingColor Color);   // one solid polyline; a dashed line is many short ones
public const float LineWidthFeet = 4f / 12;                           // 4 in
```

For a `SingleLane` road (one lane each way):

| Line | Where | Style |
|---|---|---|
| Center | On the centerline | **Yellow, dashed**: 10 ft line, 30 ft gap (US standard), pattern starting at Node A. Passing allowed (PLAN section 8.2). |
| Edges | `Width / 2 − 2 ft` from the centerline, both sides | **White, solid** |

Trimming: at a Node with **3+ roads**, every marking on its roads stops `JoinRadius` short of the Node, so no lines run through the intersection. At joints and road ends nothing is trimmed. Constants `DashLengthFeet = 10`, `DashGapFeet = 30`, `EdgeLineInsetFeet = 2`.

### `MapFile` (Persistence)
`void Save(RoadNetwork, Stream)` and `RoadNetwork Load(Stream)`, with `System.Text.Json`. All values in **SI** (meters):

```json
{
  "format": 1,
  "nodes": [ { "id": 1, "x": 0.0, "y": 0.0, "elevation": 0.0 },
             { "id": 2, "x": 60.96, "y": 0.0, "elevation": 0.0 } ],
  "roads": [ { "id": 1, "a": 1, "b": 2, "curveX": 30.48, "curveY": 0.0, "type": "SingleLane", "width": 7.3152 } ]
}
```

- The file is plain DTO records, separate from `Node`/`Road`, so the classes can change without breaking old files.
- **Load is a trust boundary**: wrong `format`, duplicate ids, a road pointing at a missing Node, a non-finite number, an unknown road type or a width outside the allowed range throw `InvalidDataException` with a readable message. The Godot side shows it and keeps the current map.
- Settings and cars are not in the file yet; later milestones add fields and bump `format`.
- Extension: `.traffic` (the contents are JSON).

---

## 6. Traffic.Core.Tests

`RoadCurveTests`
- The curve passes through the handle at `t = 0.5`; a midpoint handle gives a straight curve whose `Length` equals the distance between the ends.
- `SplitAt(0.3)`: both halves trace the original (sample points match within 1 mm).
- A straight curve flattens to one segment; a 90° bend to `ceil(90 / 3) = 30`.
- `Closest` returns the right `t` and distance for a point beside a straight road.
- `RightNormal` of a road drawn toward +x is (0, 1).

`NetworkEditorTests`
- Free → free creates 2 Nodes and 1 road; both Nodes are road ends.
- Ending on an existing Node reuses it (it becomes a joint).
- `OnRoad` splits: 3 roads, the new Node is an intersection, original width kept on both halves.
- Drawing across a road creates a 4-road intersection at the crossing.
- Splitting a straight road is allowed (180° at the new Node); two roads 15° apart at a Node are refused.
- `ClampToMinAngle`: a target 10° from an existing road comes back at 20° on the same side, at the same distance; −10° comes back at −20°; a target 30° away is unchanged; a Node whose roads leave less than 40° apart all round returns null.
- Too short, too sharp an angle, a loop and a duplicate pair are each refused with their reason, and the network (and `Version`) is unchanged.
- Delete road removes orphan Nodes only.
- Delete joint merges: one road, the longer road's width, and the merged curve passes within 1 cm of the old path's halfway point.
- Delete road end deletes the road; delete intersection is refused.
- A merge that would loop is refused.
- `MoveNode` that would make a road too short, or make roads cross, is refused; a valid move keeps a straight road straight.
- Ids are never reused after deletes.

`MarkingLayoutTests`
- A straight 100 ft road: 3 yellow dashes (0–10, 40–50, 80–90 ft) and 2 white edge lines, offset to the correct sides.
- At a 3-road Node, markings stop `JoinRadius` short of it; at a joint they don't.

`MapFileTests`
- Save then load gives the same Nodes, roads, positions, widths and types, and new ids continue after the highest loaded id.
- A road referencing a missing Node, and `"format": 99`, each throw `InvalidDataException`.

`ArchitectureTests` stays as it is.

---

## 7. Traffic.Godot

### Scene (`Main.tscn`)
```
Main (Node2D, Main.cs)
├── Ground (Node2D, Views2D/GroundView.cs)
├── Roads (Node2D, Views2D/RoadsView.cs)
├── Overlay (Node2D, Views2D/EditorOverlay.cs)
├── SelectTool (Node, Tools/SelectTool.cs)
├── DrawRoadTool (Node, Tools/DrawRoadTool.cs)
├── Camera (Camera2D, Camera/CameraController.cs)
└── UI (CanvasLayer)
    ├── TopBar (PanelContainer, anchored top, UI/TopBar.cs)
    │   └── HBox: File (MenuButton)
    ├── LeftToolbar (PanelContainer, anchored left between the bars, ~200 px wide, UI/LeftToolbar.cs)
    │   ├── RoadTypes (VBox): Select, Single lane (toggle buttons in a ButtonGroup), Snap (CheckBox, on by default)
    │   ├── RoadProperties (VBox, UI/RoadPropertiesPanel.cs, hidden)
    │   └── NodeProperties (VBox, UI/NodePropertiesPanel.cs, hidden)
    ├── GhostTooltip (Label, follows the mouse, hidden)
    ├── FileDialog, ErrorDialog (AcceptDialog), UnsavedDialog (ConfirmationDialog)
    └── BottomBar (as in milestone 1)
```

Panels have mouse filter Stop, so clicks on the UI never reach the tools (tools use `_UnhandledInput`).

### `Main.cs`
Owns the `Simulation` and one `EditorState`, and hands both to every child that needs them in `_Ready` (an `Init(simulation, state)` method on each). Otherwise as in milestone 1.

### `EditorState.cs`
Plain C# class (not a Node): `ActiveTool` (`Select` or `DrawRoad`), `SelectedRoad`, `SelectedNode` (nullable ids, at most one set), `Hover` (what's under the cursor), `SnapEnabled`, and `event Action Changed`. When the network changes, any selected id that no longer exists is cleared.

### `VectorExtensions.cs`
`ToGodot()` and `ToCore()` between `System.Numerics.Vector2` and `Godot.Vector2`. Same numbers, since the coordinates match (section 4).

### `Picker.cs`
Answers "what's under this screen point?" for both tools, in priority order:

1. The selected road's Curve point handle, then its Node handles.
2. Any Node within `NodePickRadiusPixels = 12`.
3. Any road whose centerline is within `Width / 2 + RoadPickSlackPixels (4)`: returns the road and `t` (via `RoadCurve.Closest`).
4. Nothing.

Pixel radii are divided by the camera zoom, so picking feels the same at any zoom. It also does **snapping** for the draw tool: a Node or road hit wins; otherwise, with Snap on, the first point rounds to the 10 ft grid (`GridSnapFeet = 10`) and later points round the direction from the previous Node to 15° (`AngleSnapDegrees = 15`) and the length to 10 ft. Last, a free end is passed through `NetworkEditor.ClampToMinAngle` from the previous Node, so the 20° minimum wins over the 15° angle snap. The result is a `RoadAnchor` plus the world point to show.

Picking loops over all roads on each mouse move. Fine for hand-drawn maps; PLAN section 9's spatial grid comes when a measurement asks for it.

### `DrawRoadTool.cs`
Active when the Single lane button is pressed.
- Mouse move: ask `Picker` for the anchor, then `CheckAddRoad(previous, anchor)` for the ghost color and tooltip.
- Click: if allowed, `AddRoad`; the returned Node becomes the start of the next road. The first click just sets the start anchor (no road yet). Clicking a red ghost does nothing.
- Double-click (Godot sends it as the second press with `DoubleClick = true`) or Enter: finish the chain; the road from the first click of the double-click is kept.
- Esc: drop the ghost road (roads already placed stay) and switch back to Select, whether or not a road was started (Richard, 2026-12-14).

### `SelectTool.cs`
- Click: select what `Picker` returns (road or Node), or clear the selection on empty ground.
- Drag a Node (any Node, selected or not) or the selected road's Curve point: on each mouse move, call `CheckMoveNode` / `CheckMoveCurvePoint`; apply it only if allowed, so the handle stops at the last valid spot. Node drags snap to the grid when Snap is on.
- Double-click the Curve point: `StraightenRoad`. Double-click elsewhere on a road: `SplitRoad` at that `t`, and select the new Node.
- Delete key: delete the selected road or Node (through the same `Check…` as the panel buttons). Esc: clear the selection.

### `RoadsView.cs`
Draws in world coordinates, so camera moves don't need a redraw. Redraws only when `Network.Version` changes or the zoom changes.
1. Join discs (`RoadShapes.JoinRadius`) and road outlines (`RoadShapes.Outline`), asphalt `#2E2E2E`.
2. Markings from `MarkingLayout`: `DrawPolyline`, white `#F2F2F2` / yellow `#F2C200`, width `max(LineWidth, 1 px)` so lines never vanish into sub-pixels.
3. Markings are skipped entirely below `MarkingsMinPixelsPerMeter = 1` (about a mile across a 1600 px window).

### `EditorOverlay.cs`
Redrawn every frame (it's small): hover outline (light blue), selected road outline (blue), Node and Curve point handles as fixed-size circles (8 px, divided by zoom), and the draw tool's ghost road at real width, translucent gray or red. Nodes are only visible as dots when hovered or part of the selection.

### `LeftToolbar.cs`, `RoadPropertiesPanel.cs`, `NodePropertiesPanel.cs`
- No selection: shows RoadTypes. A road selected: Road Properties. A Node selected: Node Properties. "← Road types", Esc or clicking empty ground switches back (PLAN section 8.3).
- **Road Properties** (PLAN section 4.4): Type (label, "Single lane"), Width (`SpinBox`, feet, 10–100, step 1, converted with `Units`), a warning label "Lanes under 9 ft" when `width ÷ LaneCount < 9 ft`, **Split road** (splits at `t = 0.5`), **Delete road**.
- **Node Properties**: kind ("Road end", "Joint", "Intersection"), number of roads, **Delete node** (disabled with the reason as tooltip when `CheckDeleteNode` refuses). Rates, junction control and signs come in later milestones.

### `TopBar.cs`
- File menu: **New**, **Open…**, **Save**, **Save As…**, shortcuts Ctrl+N / Ctrl+O / Ctrl+S.
- One `FileDialog` (`UseNativeDialog = true`, `Access = Filesystem`, filter `*.traffic`).
- Remembers the current file path and the `Network.Version` at the last save/load; the window title shows the file name and a `*` when they differ.
- **Unsaved changes**: New, Open and closing the window ask "Save changes?" (Save / Don't save / Cancel). Closing needs `GetTree().AutoAcceptQuit = false` and handling `NotificationWMCloseRequest` in `Main`.
- Load errors (`InvalidDataException`, IO errors) show in the error dialog; the current map stays.
- New/Open replace `simulation.Network` and clear the selection.

### Input map additions

| Action | Keys |
|---|---|
| `finish_road` | Enter, keypad Enter |
| `cancel` | Esc |
| `delete_selected` | Delete, Backspace |
| `file_new` / `file_open` / `file_save` | Ctrl+N / Ctrl+O / Ctrl+S |

---

## 8. Task order

1. Move `CameraController.cs` and `GroundView.cs` into `Camera/` and `Views2D/`; add `Units` and switch both to `Units.MetersPerFoot`. Run, commit.
2. `RoadCurve` + tests.
3. `Node`, `Road`, `RoadNetwork` (index, `Version`, `Clone`), `Simulation.Network`.
4. `NetworkEditor` one edit at a time, each with its tests: AddRoad free/free, AddRoad onto Node, split, crossings, rules, delete road, delete node and merge, moves.
5. `RoadShapes`, `MarkingLayout` + tests.
6. `RoadsView` drawing a network built in code; check it at several zooms.
7. `EditorState`, `Picker`, `DrawRoadTool` with ghost and tooltip; then `SelectTool` with hover, selection, drags and double-clicks; then `EditorOverlay`.
8. Left toolbar and both properties panels.
9. `MapFile` + tests, then `TopBar` with dialogs and the unsaved-changes prompt.
10. Walk through section 1's checklist. Commit and tag `milestone-2`.

---

## 9. Not in this milestone

- **Undo/redo**: PLAN lists it under polish (milestone 10). Because every edit already goes through `NetworkEditor` and the network has `Clone()`, undo can later be added as a stack of snapshots taken before each edit.
- Other road types, road type switching, transitions, cul-de-sacs (milestone 4).
- Lanes, connectors, generator/sink rates, default speed limits, speed limit signs, cars (milestone 3).
- Junction control of any kind (milestones 6–8). New intersections are simply uncontrolled.
- Settings… and Driver… dialogs, sample maps, LOD beyond hiding markings, spatial index.
- Splitting roads when a dragged Node or Curve point crosses another road: the drag is refused instead.
- Checking that a tight curve isn't narrower than the road (a very sharp bend draws a kinked edge).

---

## 10. Assumptions (all confirmed)

1. ✅ **Confirmed: Minimum road length 20 ft.**
   ✅ **Confirmed: Minimum angle 20°** between roads at a Node, measured between the directions they leave it, so a straight split is 180° and always allowed. While drawing, a road under 20° is swung out to ±20° instead of refused (section 5, the rules).
2. ✅ **Confirmed: Crossing splits both roads**: no overpass in v1; drawing over a road creates a Node where they intersect (a + intersection).
3. ✅ **Confirmed: Merge keeps the longer road's properties**, and **deleting a road end deletes its road** (both from PLAN section 4.3).
4. ✅ **Confirmed: Snap is on by default**: first point to a 10 ft grid, then 15° angles and 10 ft lengths from the previous Node.
5. ✅ **Confirmed: Moving a Node moves the end of every road attached to it.** Each road's Curve point moves by half as much, so a straight road stays straight: drag the top Node of a vertical road up and to the right, and the road tilts with it.
6. ✅ **Confirmed: Drags that break a rule are refused** rather than splitting or allowing overlaps.
7. ✅ **Confirmed: Map files use the `.traffic` extension** with JSON inside, all values in **meters** (SI) for simpler math. Everything the user sees stays US/imperial: feet now, and mph for speeds from milestone 3. Conversion happens only at the UI boundary, through Core's `Units` class; Core and save files never store feet or mph.
8. ✅ **Confirmed: Center line dashes are 10 ft with 30 ft gaps; edge lines 2 ft in from the pavement edge; lines 4 in wide.** (Changed 2026-12-14 from 1 ft so about 2 ft of asphalt shows outside each edge line; the default single-lane width went from 24 to 26 ft so the painted lanes stay 11 ft. Real shoulders come later.) Good enough for now; markings get more attention in later milestones (multi-lane roads, turn lanes, stop lines).

---

## 11. As built (2026-12-14)

The code follows this plan, with these simplifications:

- **`NetworkEditor` is a static class** whose edits take the network as their first argument and return `null` when done or the refusal reason. There are no separate `Check…` methods: to preview an edit (ghost color, greyed-out Delete node), run it on `network.Clone()`.
- **`ClampToMinAngle(network, RoadAnchor from, target)`** takes the anchor rather than a Node id, so the 20° swing also works when a road starts on the middle of an existing road.
- **No `RoadShapes` class.** Godot draws each road as one thick polyline along the flattened centerline, which needs no outline polygon. `JoinRadius` lives on `RoadNetwork`. A small internal `Geometry/Polyline.cs` holds the shared polyline math (slice, length, segment crossing).
- **No "merge would make a loop" rule.** It can't happen without two roads between the same Nodes, which the "already joined" rule prevents; a merged road that would end where it starts is caught by the loop rule anyway.
- **No `EditorOverlay`**: each tool draws its own overlay (`SelectTool`: hover, selection, handles; `DrawRoadTool`: ghost, snap dot, refusal text). Road Properties and Node Properties are built inside `LeftToolbar.cs` rather than separate panel scripts, and the toolbar UI is built in code.
- **No input map additions**: Enter, Esc and Delete/Backspace are read directly in the tools; File shortcuts are the menu's accelerators (Ctrl+N, Ctrl+O, Ctrl+S, and Ctrl+Shift+S for Save As).
- **Saving writes to `name.traffic.tmp` first** and then replaces the file, so a failed save never damages an existing map.
- **Ending a road on a road near its end snaps instead of being refused** (Richard, 2026-12-14). A point closer than 20 ft to either end of the road would leave a piece that's too short, so `NetworkEditor.SnapOntoRoad` changes it. Within 10 ft of the end, it snaps to that end's Node. Between 10 and 20 ft, it slides out to 20 ft from the end. The same applies when you start a road on a road, and when you double-click to split one.
- **A road being drawn is never shorter than 20 ft** (Richard, 2026-12-14). If the cursor is closer than that to the start point, `NetworkEditor.StretchToMinLength` extends the ghost to 20 ft in the cursor's direction, and clicking places that 20 ft road, so "Road too short" doesn't appear while drawing to empty ground. Right after a click the cursor sits on the new start Node; that Node (and the road just drawn) no longer counts as a snap target for the next road, and the ghost continues straight on from the last road. It can still appear when the end is on an existing Node, or when a crossing would leave a short piece.
- Markings are drawn at least 1.5 px wide, since 1 px lines dropped out in testing at the default zoom.
