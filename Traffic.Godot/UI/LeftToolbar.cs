using Godot;
using Traffic.Core;

/// <summary>Road types and tools, swapped for Road, Node, Sign or Car properties while something is selected.</summary>
public partial class LeftToolbar : PanelContainer
{
    const float MinLaneWidthFeet = 9;
    const float Gravity = 9.81f; // m/s²
    const float DriverInfoScale = 0.65f; // of the normal text size, so the panel fits on the screen
    static readonly Color WarningColor = new(1f, 0.6f, 0.2f);

    Main main = null!;
    static readonly (string Name, RoadType? Type)[] DrawTypes =
        [("Single lane", RoadType.SingleLane), ("Two lane", RoadType.TwoLane), ("Two lane divided", null), ("One-way", RoadType.OneWay), ("Cul-de-sac", RoadType.CulDeSac)];
    static readonly RoadType[] Types = Enum.GetValues<RoadType>();

    VBoxContainer roadTypes = null!, roadProperties = null!, nodeProperties = null!, roadEnd = null!, signProperties = null!, carProperties = null!;
    VBoxContainer oneWayOnly = null!, culDeSacOnly = null!, pocketSection = null!;
    Button selectButton = null!, signButton = null!, stopButton = null!, yieldButton = null!, lightButton = null!, deleteNodeButton = null!;
    VBoxContainer approaches = null!, approachRows = null!;
    Label controlLabel = null!;
    VBoxContainer lightSection = null!, phaseRows = null!;
    Label cycleLabel = null!, lightNow = null!;
    readonly List<(Label Mark, Label Name, SpinBox Green, Label Times)> phases = [];
    string shownPhases = "";
    static readonly string[] Compass = ["E", "SE", "S", "SW", "W", "NW", "N", "NE"]; // from +x, turning toward +y (down)
    readonly List<Button> drawButtons = [];
    Label roadLength = null!, laneWarning = null!, roadRefusal = null!, nodeKindLabel = null!, nodeRoadsLabel = null!, endCounters = null!, endNote = null!;
    Label carSpecs = null!, driverInfo = null!, carNow = null!;
    CheckButton follow = null!;
    readonly (Label Name, ProgressBar Bar, Label Value)[] traitRows = new (Label, ProgressBar, Label)[Personality.All.Length];
    OptionButton typeBox = null!;
    SpinBox widthBox = null!, lanesBox = null!, bulbBox = null!, pocketLengthBox = null!, generatorBox = null!, sinkBox = null!, defaultLimitBox = null!, signLimitBox = null!;
    readonly (HBoxContainer Row, Label Into, CheckBox Left, CheckBox Right)[] pocketRows = new (HBoxContainer, Label, CheckBox, CheckBox)[2];
    long shownVersion = -1;

    RoadNetwork Network => main.Simulation.Network;
    EditorState State => main.State;

    public void Init(Main main)
    {
        this.main = main;
        var box = new VBoxContainer();
        AddChild(box);

        roadTypes = Section(box);
        var tools = new ButtonGroup();
        selectButton = ToolButton("Select", tools, EditorTool.Select);
        foreach (var (name, type) in DrawTypes)
        {
            var button = ToolButton(name, tools, EditorTool.DrawRoad);
            button.Pressed += () => State.SetDrawTool(type);
            drawButtons.Add(button);
        }
        signButton = ToolButton("Speed limit", tools, EditorTool.PlaceSign);
        stopButton = ToolButton("Stop sign", tools, EditorTool.PlaceStop);
        yieldButton = ToolButton("Yield sign", tools, EditorTool.PlaceYield);
        lightButton = ToolButton("Traffic light", tools, EditorTool.PlaceLight);
        var snap = new CheckBox { Text = "Snap", ButtonPressed = State.SnapEnabled, FocusMode = FocusModeEnum.None };
        snap.Toggled += on => State.SnapEnabled = on;
        roadTypes.AddChild(snap);

        roadProperties = Section(box, "Road Properties");
        AddLabel(roadProperties, "Type");
        typeBox = new OptionButton { FocusMode = FocusModeEnum.None };
        foreach (RoadType type in Types)
            typeBox.AddItem(RoadTypes.Name(type));
        typeBox.ItemSelected += index => EditRoad(road => NetworkEditor.SetRoadType(Network, road, Types[index]));
        roadProperties.AddChild(typeBox);
        roadLength = AddLabel(roadProperties);
        widthBox = AddSpinBox(roadProperties, "Width (ft)", NetworkEditor.MinRoadWidthFeet, NetworkEditor.MaxRoadWidthFeet, 1,
            feet => EditRoad(road => NetworkEditor.SetRoadWidth(Network, road, Units.FeetToMeters(feet))));
        laneWarning = AddLabel(roadProperties, $"Lanes under {MinLaneWidthFeet} ft");
        laneWarning.Modulate = WarningColor;

        oneWayOnly = new VBoxContainer();
        roadProperties.AddChild(oneWayOnly);
        lanesBox = AddSpinBox(oneWayOnly, "Lanes", 1, RoadTypes.MaxOneWayLanes, 1, lanes => EditRoad(road => NetworkEditor.SetLaneCount(Network, road, (int)lanes)));
        AddButton(oneWayOnly, "Reverse direction", () => EditRoad(road => NetworkEditor.ReverseRoad(Network, road)));

        culDeSacOnly = new VBoxContainer();
        roadProperties.AddChild(culDeSacOnly);
        bulbBox = AddSpinBox(culDeSacOnly, "Bulb (ft)", RoadTypes.MinBulbFeet, RoadTypes.MaxBulbFeet, 1,
            feet => EditRoad(road => NetworkEditor.SetBulbDiameter(Network, road, Units.FeetToMeters(feet))));

        pocketSection = new VBoxContainer();
        roadProperties.AddChild(pocketSection);
        AddLabel(pocketSection, "Turn pockets");
        for (int i = 0; i < pocketRows.Length; i++)
        {
            var row = new HBoxContainer();
            pocketSection.AddChild(row);
            var into = AddLabel(row);
            CheckBox left = new() { Text = "Left", FocusMode = FocusModeEnum.None }, right = new() { Text = "Right", FocusMode = FocusModeEnum.None };
            row.AddChild(left);
            row.AddChild(right);
            int end = i;
            left.Toggled += _ => EditPockets(end);
            right.Toggled += _ => EditPockets(end);
            pocketRows[i] = (row, into, left, right);
        }
        pocketLengthBox = AddSpinBox(pocketSection, "Pocket length (ft)", RoadTypes.MinPocketFeet, RoadTypes.MaxPocketFeet, 1,
            feet => EditRoad(road => NetworkEditor.SetPocketLength(Network, road, Units.FeetToMeters(feet))));
        roadRefusal = AddLabel(roadProperties);
        roadRefusal.Modulate = WarningColor;
        roadRefusal.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        roadRefusal.CustomMinimumSize = new Vector2(160, 0);
        AddButton(roadProperties, "Split road", () =>
        {
            if (NetworkEditor.SplitRoad(Network, State.SelectedRoad!.Value, 0.5f, out int node) is null)
                State.Select(PickKind.Node, node);
        });
        AddButton(roadProperties, "Delete road", () =>
        {
            NetworkEditor.DeleteRoad(Network, State.SelectedRoad!.Value);
            State.ClearSelection();
        });

        nodeProperties = Section(box, "Node Properties");
        nodeKindLabel = AddLabel(nodeProperties);
        nodeRoadsLabel = AddLabel(nodeProperties);
        approaches = new VBoxContainer();
        nodeProperties.AddChild(approaches);
        controlLabel = AddLabel(approaches);
        AddLabel(approaches, "APPROACHES");
        approachRows = new VBoxContainer();
        approaches.AddChild(approachRows);
        var signButtons = new HBoxContainer();
        approaches.AddChild(signButtons);
        AddButton(signButtons, "All-way stop", () => NetworkEditor.SetAllApproaches(Network, State.SelectedNode!.Value, JunctionSign.Stop));
        AddButton(signButtons, "Clear signs", () => NetworkEditor.SetAllApproaches(Network, State.SelectedNode!.Value, JunctionSign.None));
        lightSection = new VBoxContainer();
        nodeProperties.AddChild(lightSection);
        AddLabel(lightSection, "Control: Traffic light (fixed)");
        cycleLabel = AddLabel(lightSection);
        AddLabel(lightSection, "PHASES");
        phaseRows = new VBoxContainer();
        lightSection.AddChild(phaseRows);
        lightNow = AddLabel(lightSection);
        AddButton(lightSection, "Remove light", () => NetworkEditor.SetSignal(Network, State.SelectedNode!.Value, false));
        roadEnd = new VBoxContainer();
        nodeProperties.AddChild(roadEnd);
        endNote = AddLabel(roadEnd);
        generatorBox = AddSpinBox(roadEnd, "Generator (cars/min)", 0, RoadEnd.MaxPerMinute, 0.1, value => EditEnd(e => e with { GeneratorPerMinute = value }));
        sinkBox = AddSpinBox(roadEnd, "Sink (cars/min)", 0, RoadEnd.MaxPerMinute, 0.1, value => EditEnd(e => e with { SinkPerMinute = value }));
        defaultLimitBox = AddSpinBox(roadEnd, "Default limit (mph)", SpeedLimits.MinMph, SpeedLimits.MaxMph, SpeedLimits.StepMph,
            value => EditEnd(e => e with { DefaultSpeedLimit = Units.MphToMetersPerSecond(value) }));
        endCounters = AddLabel(roadEnd);
        deleteNodeButton = AddButton(nodeProperties, "Delete node", () =>
        {
            if (NetworkEditor.DeleteNode(Network, State.SelectedNode!.Value) is null)
                State.ClearSelection();
        });

        signProperties = Section(box, "Sign Properties");
        signLimitBox = AddSpinBox(signProperties, "Limit (mph)", SpeedLimits.MinMph, SpeedLimits.MaxMph, SpeedLimits.StepMph,
            value => NetworkEditor.SetSignLimit(Network, State.SelectedSign!.Value, Units.MphToMetersPerSecond(value)));
        AddButton(signProperties, "Flip direction", () => NetworkEditor.FlipSign(Network, State.SelectedSign!.Value));
        AddButton(signProperties, "Delete sign", () =>
        {
            NetworkEditor.DeleteSign(Network, State.SelectedSign!.Value);
            State.ClearSelection();
        });

        carProperties = new VBoxContainer();
        box.AddChild(carProperties);
        var top = new HBoxContainer();
        carProperties.AddChild(top);
        AddButton(top, "← Road types", State.ClearSelection);
        follow = new CheckButton { Text = "Follow", FocusMode = FocusModeEnum.None };
        follow.Toggled += on => State.Following = on;
        top.AddChild(follow);
        AddLabel(carProperties, "Car Properties");
        AddLabel(carProperties, "CAR");
        carSpecs = AddLabel(carProperties);
        AddLabel(carProperties, "DRIVER");
        var traits = new GridContainer { Columns = 3 };
        carProperties.AddChild(traits);
        foreach (Trait trait in Personality.All)
        {
            var bar = new ProgressBar { MaxValue = 100, ShowPercentage = false, CustomMinimumSize = new Vector2(80, 0), SizeFlagsVertical = SizeFlags.ShrinkCenter };
            Label name = AddLabel(traits, DriverDialog.Names[(int)trait]);
            traits.AddChild(bar);
            traitRows[(int)trait] = (name, bar, AddLabel(traits));
        }
        driverInfo = AddLabel(carProperties);
        driverInfo.AddThemeFontSizeOverride("font_size", Mathf.RoundToInt(DriverInfoScale * driverInfo.GetThemeFontSize("font_size")));
        AddLabel(carProperties, "NOW");
        carNow = AddLabel(carProperties);
        AddButton(carProperties, "Remove car", () =>
        {
            main.Simulation.RemoveCar(State.SelectedCar!.Value);
            State.ClearSelection();
        });

        State.Changed += Refresh;
        Refresh();
    }

    public override void _Process(double delta)
    {
        if (Network.Version != shownVersion)
            Refresh();
        ShowLive();
    }

    /// <summary>Values that change as the simulation runs: road end counters and the selected car.</summary>
    void ShowLive()
    {
        if (roadEnd.IsVisibleInTree())
        {
            var stats = main.Simulation.StatsAt(State.SelectedNode!.Value);
            endCounters.Text = $"Generated {stats.Generated}\nAbsorbed {stats.Absorbed}\nWaiting {stats.Waiting}";
        }
        if (lightSection.IsVisibleInTree() && main.Simulation.Signals.TryGetValue(State.SelectedNode!.Value, out SignalController? light) && light.Phase < phases.Count)
        {
            bool held = main.Simulation.Lanes.Signals[State.SelectedNode!.Value][light.Phase].Roads.Count == 0;
            string interval = light.Interval switch { SignalInterval.Green => held ? "red" : "green", SignalInterval.Yellow => "yellow", _ => "all-red" };
            lightNow.Text = $"Now: phase {light.Phase + 1} {interval}, {Math.Ceiling(light.SecondsLeft):0} s left";
            for (int i = 0; i < phases.Count; i++)
                phases[i].Mark.Text = i == light.Phase ? "▶" : "";
        }
        if (carProperties.IsVisibleInTree() && main.Simulation.Cars.FirstOrDefault(c => c.Id == State.SelectedCar) is Car car)
            ShowCar(car);
    }

    /// <summary>The Car, Driver and Now sections of PLAN section 5.3 (without ETA).</summary>
    void ShowCar(Car car)
    {
        follow.SetPressedNoSignal(State.Following);
        CarSpecs specs = car.Specs;
        carSpecs.Text = $"{Personality.Describe(car.Traits, main.Simulation.Drivers)}\nSize  {Units.MetersToFeet(specs.Length):0} × {Units.MetersToFeet(specs.Width):0.#} ft\n"
            + $"0–60 mph  {specs.ZeroToSixtySeconds:0.0} s\n60–0 mph  {Units.MetersToFeet(specs.StoppingDistanceFromSixty):0} ft\n"
            + $"Top speed  {Mph(specs.TopSpeed)} mph";
        foreach (Trait trait in Personality.All)
        {
            var (name, bar, value) = traitRows[(int)trait];
            float score = car.Traits[trait];
            bool impatient = trait == Trait.Aggression && car.EffectiveAggression > score + 0.5f;
            bar.Value = score;
            value.Text = impatient ? $"{score:0} → {car.EffectiveAggression:0}" : $"{score:0}";
            value.TooltipText = impatient ? $"Impatient: aggression is {car.EffectiveAggression:0} right now" : "";
            name.Modulate = bar.Modulate = value.Modulate = main.Simulation.Drivers[trait].Enabled ? Colors.White : new Color(1, 1, 1, 0.4f);
        }
        DriverParams p = car.Params;
        driverInfo.Text = $"Reaction time  {p.ReactionTime:0.0} s\nFollowing gap  {p.TimeGap:0.0} s\n"
            + $"Desired speed  {(p.SpeedFactor - 1) * 100:+0;-0;+0}% of limit\n"
            + $"Accel / brake  {p.MaxAcceleration / specs.MaxAcceleration:0%} / {p.ComfortableBraking / specs.MaxBraking:0%} used\n"
            + $"Gap needed  ×{p.GapFactor:0.00}\n"
            + (Units.MetersPerSecondToMph(p.StopSpeed) >= 3 ? $"Rolls stops at {Mph(p.StopSpeed)} mph" : $"Stops at {Units.MetersPerSecondToMph(p.StopSpeed):0.0} mph, pauses {p.StopPause:0.0} s")
            + $"\nStops for yellow up to {p.YellowBrake / Gravity:0.00} g"
            + (p.RedRunSeconds > 0 ? $"\nRuns reds up to {p.RedRunSeconds:0.0} s old" : "");
        string motion = car.Speed < 0.1f && car.Acceleration <= 0 ? "Stopped" : car.Acceleration > 0.2f ? "Accelerating" : car.Acceleration < -0.2f ? "Braking" : "Steady";
        carNow.Text = $"Speed {Mph(car.Speed)} mph   {motion}\nWaiting time  {car.StoppedSeconds:0} s\n"
            + $"Thinks limit {Mph(car.RememberedLimit)} (actual {Mph(car.ActualLimit)})\nDoing: {Describe(car.Doing)}\n"
            + $"From: Node {car.Origin}   To: Node {car.Destination}";
    }

    /// <summary>"WaitingForGap" → "Waiting for gap".</summary>
    static string Describe(CarActivity doing) =>
        System.Text.RegularExpressions.Regex.Replace(doing.ToString(), "(?<=.)([A-Z])", m => " " + m.Value.ToLowerInvariant());

    static int Mph(float metersPerSecond) => Mathf.RoundToInt(Units.MetersPerSecondToMph(metersPerSecond));

    void EditEnd(Func<RoadEnd, RoadEnd> change)
    {
        int nodeId = State.SelectedNode!.Value;
        if (Network.Nodes[nodeId].End is RoadEnd end)
            NetworkEditor.SetRoadEnd(Network, nodeId, change(end));
    }

    /// <summary>Applies a road edit; a refusal is shown under the road's properties, and the boxes go back to the road as it is.</summary>
    void EditRoad(Func<int, string?> edit)
    {
        string? refusal = edit(State.SelectedRoad!.Value);
        Refresh();
        roadRefusal.Text = refusal ?? "";
    }

    void EditPockets(int end)
    {
        Road road = Network.Roads[State.SelectedRoad!.Value];
        var (_, _, left, right) = pocketRows[end];
        var pockets = (left.ButtonPressed ? Pockets.Left : Pockets.None) | (right.ButtonPressed ? Pockets.Right : Pockets.None);
        EditRoad(id => NetworkEditor.SetPockets(Network, id, end == 0 ? road.NodeA : road.NodeB, pockets));
    }

    void Refresh()
    {
        shownVersion = Network.Version;
        selectButton.SetPressedNoSignal(State.Tool == EditorTool.Select);
        for (int i = 0; i < DrawTypes.Length; i++)
            drawButtons[i].SetPressedNoSignal(State.Tool == EditorTool.DrawRoad && State.DrawType == DrawTypes[i].Type);
        signButton.SetPressedNoSignal(State.Tool == EditorTool.PlaceSign);
        stopButton.SetPressedNoSignal(State.Tool == EditorTool.PlaceStop);
        yieldButton.SetPressedNoSignal(State.Tool == EditorTool.PlaceYield);
        lightButton.SetPressedNoSignal(State.Tool == EditorTool.PlaceLight);

        Network.Roads.TryGetValue(State.SelectedRoad ?? 0, out Road? road);
        Network.Signs.TryGetValue(State.SelectedSign ?? 0, out SpeedSign? sign);
        bool hasNode = Network.Nodes.ContainsKey(State.SelectedNode ?? 0);
        roadProperties.Visible = road is not null;
        nodeProperties.Visible = hasNode;
        signProperties.Visible = sign is not null;
        carProperties.Visible = State.SelectedCar is not null;
        roadTypes.Visible = !(roadProperties.Visible || nodeProperties.Visible || signProperties.Visible || carProperties.Visible);
        if (sign is not null)
            signLimitBox.SetValueNoSignal(Mph(sign.Limit));

        if (road is not null)
        {
            roadRefusal.Text = "";
            typeBox.Select(Array.IndexOf(Types, road.Type));
            roadLength.Text = $"Length  {Units.MetersToFeet(Network.CurveOf(road.Id).Length):0} ft";
            float widthFeet = Units.MetersToFeet(road.Width);
            widthBox.SetValueNoSignal(Math.Round(widthFeet));
            laneWarning.Visible = widthFeet / RoadTypes.LaneCount(road) < MinLaneWidthFeet;
            oneWayOnly.Visible = road.Type == RoadType.OneWay;
            lanesBox.SetValueNoSignal(road.OneWayLanes);
            culDeSacOnly.Visible = road.Type == RoadType.CulDeSac;
            bulbBox.SetValueNoSignal(Math.Round(Units.MetersToFeet(road.BulbDiameter)));
            int[] ends = [road.NodeA, road.NodeB];
            for (int i = 0; i < ends.Length; i++)
            {
                var (row, into, left, right) = pocketRows[i];
                row.Visible = Network.KindOf(ends[i]) == NodeKind.Intersection;
                into.Text = $"Into node {ends[i]}";
                left.Disabled = !RoadTypes.CanHave(road.Type, Pockets.Left);
                left.SetPressedNoSignal(road.PocketsInto(ends[i]).HasFlag(Pockets.Left));
                right.SetPressedNoSignal(road.PocketsInto(ends[i]).HasFlag(Pockets.Right));
            }
            pocketSection.Visible = pocketRows.Any(r => r.Row.Visible);
            pocketLengthBox.SetValueNoSignal(Math.Round(Units.MetersToFeet(road.PocketLength)));
        }
        if (hasNode)
        {
            int nodeId = State.SelectedNode!.Value;
            nodeKindLabel.Text = Network.KindOf(nodeId) switch
            {
                NodeKind.RoadEnd => "Road end",
                NodeKind.Flow => Network.RoadsAt(nodeId).Count == 2 ? "Joint" : Network.TakesSignal(nodeId) ? "Merge" : "Diverge",
                _ => "Intersection",
            };
            nodeRoadsLabel.Text = $"Roads: {Network.RoadsAt(nodeId).Count}";
            ShowApproaches(nodeId);
            ShowLight(nodeId);
            RoadEnd? end = Network.Nodes[nodeId].End;
            roadEnd.Visible = end is not null;
            if (end is not null)
            {
                // A one-way road only drives one way through its end: no cars can start (or finish) there.
                Road only = Network.Roads[Network.RoadsAt(nodeId)[0]];
                bool oneWay = only.Type == RoadType.OneWay;
                generatorBox.Editable = !(oneWay && only.NodeB == nodeId);
                sinkBox.Editable = !(oneWay && only.NodeA == nodeId);
                endNote.Text = !oneWay ? "" : only.NodeB == nodeId ? "One-way road leads in" : "One-way road leads out";
                endNote.Visible = oneWay;
                generatorBox.SetValueNoSignal(end.GeneratorPerMinute);
                sinkBox.SetValueNoSignal(end.SinkPerMinute);
                defaultLimitBox.SetValueNoSignal(Mph(end.DefaultSpeedLimit));
            }
            string? refusal = NetworkEditor.DeleteNode(Network.Clone(), nodeId);
            deleteNodeButton.Disabled = refusal is not null;
            deleteNodeButton.TooltipText = refusal ?? "";
        }
    }

    /// <summary>Control and one None / Yield / Stop row per approach, named by the compass point it comes from.</summary>
    void ShowApproaches(int nodeId)
    {
        approaches.Visible = Network.TakesJunctionSigns(nodeId);
        State.HighlightedApproaches = [];
        foreach (var row in approachRows.GetChildren())
            row.QueueFree();
        if (!approaches.Visible)
            return;
        var roads = Network.ApproachesTo(nodeId).ToList();
        int signed = roads.Count(r => r.SignInto(nodeId) != JunctionSign.None);
        controlLabel.Text = "Control: " + (signed == 0 ? "Uncontrolled" : Network.IsAllWayStop(nodeId) ? "All-way stop" : $"Signs on {signed} of {roads.Count}");
        foreach (Road road in roads)
        {
            var row = new HBoxContainer();
            approachRows.AddChild(row);
            AddLabel(row, $"From {ComesFrom(road.Id, nodeId),-2} (road {road.Id})").SizeFlagsHorizontal = SizeFlags.ExpandFill;
            var choice = new OptionButton { FocusMode = FocusModeEnum.None };
            foreach (JunctionSign sign in Enum.GetValues<JunctionSign>())
                choice.AddItem(sign.ToString());
            choice.Select((int)road.SignInto(nodeId));
            int roadId = road.Id;
            choice.ItemSelected += index => NetworkEditor.SetJunctionSign(Network, roadId, nodeId, (JunctionSign)(int)index);
            row.AddChild(choice);
            HighlightOnHover(row, [(roadId, nodeId)]);
        }
    }

    /// <summary>The compass point an approach's traffic comes from: where its road leaves the Node.</summary>
    string ComesFrom(int roadId, int nodeId)
    {
        var direction = Network.DirectionFrom(roadId, nodeId);
        return Compass[Mathf.PosMod(Mathf.RoundToInt(Mathf.Atan2(direction.Y, direction.X) / (Mathf.Pi / 4)), 8)];
    }

    void HighlightOnHover(Control row, IReadOnlyList<(int Road, int Node)> approachesOfRow)
    {
        row.MouseEntered += () => State.HighlightedApproaches = approachesOfRow;
        row.MouseExited += () => State.HighlightedApproaches = [];
        row.MouseFilter = MouseFilterEnum.Pass;
    }

    /// <summary>The light's cycle and one row per phase. Rows are only rebuilt for other phases, so a green being edited
    /// keeps its box.</summary>
    void ShowLight(int nodeId)
    {
        lightSection.Visible = Network.Nodes[nodeId].Signal is not null;
        if (Network.Nodes[nodeId].Signal is not SignalSettings signal)
            return;
        var plan = LaneGraph.Build(Network).Signals[nodeId]; // Simulation.Lanes may be one edit behind
        string key = nodeId + ": " + string.Join(" / ", plan.Select(p => string.Join("+", p.Roads)));
        if (key != shownPhases)
        {
            shownPhases = key;
            phases.Clear();
            foreach (var old in phaseRows.GetChildren())
                old.QueueFree();
            for (int i = 0; i < plan.Count; i++)
            {
                int phase = i;
                var row = new VBoxContainer();
                phaseRows.AddChild(row);
                var title = new HBoxContainer();
                row.AddChild(title);
                Label mark = AddLabel(title), name = AddLabel(title);
                mark.CustomMinimumSize = new Vector2(16, 0);
                var line = new HBoxContainer();
                row.AddChild(line);
                SpinBox green = AddSpinBox(line, plan[i].Roads.Count > 0 ? "Green (s)" : "Red (s)", SignalSettings.MinGreen, SignalSettings.MaxGreen, 1, seconds => NetworkEditor.SetGreen(Network, nodeId, phase, seconds));
                phases.Add((mark, name, green, AddLabel(row)));
                HighlightOnHover(row, [.. plan[i].Roads.Select(r => (r, nodeId))]);
            }
        }
        for (int i = 0; i < plan.Count; i++)
        {
            bool held = plan[i].Roads.Count == 0;
            phases[i].Name.Text = $"{i + 1}  {(held ? "Everyone waits" : string.Join(" + ", plan[i].Roads.Select(r => ComesFrom(r, nodeId))))}";
            phases[i].Green.SetValueNoSignal(signal.Greens[i]);
            phases[i].Times.Visible = !held;
            phases[i].Times.Text = $"Yellow {plan[i].Yellow:0.0} s   All-red {plan[i].AllRed:0.0} s";
        }
        cycleLabel.Text = $"Cycle: {signal.Greens.Sum() + plan.Sum(p => p.Yellow + p.AllRed):0} s";
    }

    VBoxContainer Section(VBoxContainer parent, string? title = null)
    {
        var section = new VBoxContainer();
        parent.AddChild(section);
        if (title is not null)
        {
            AddButton(section, "← Road types", State.ClearSelection);
            AddLabel(section, title);
        }
        return section;
    }

    Button ToolButton(string text, ButtonGroup group, EditorTool tool)
    {
        var button = AddButton(roadTypes, text, () => State.SetTool(tool));
        button.ToggleMode = true;
        button.ButtonGroup = group;
        return button;
    }

    static Button AddButton(Container parent, string text, Action pressed)
    {
        var button = new Button { Text = text, FocusMode = FocusModeEnum.None };
        button.Pressed += pressed;
        parent.AddChild(button);
        return button;
    }

    static SpinBox AddSpinBox(Container parent, string label, double min, double max, double step, Action<float> changed)
    {
        AddLabel(parent, label);
        var box = new SpinBox { MinValue = min, MaxValue = max, Step = step };
        box.ValueChanged += value => changed((float)value);
        parent.AddChild(box);
        return box;
    }

    static Label AddLabel(Container parent, string text = "")
    {
        var label = new Label { Text = text };
        parent.AddChild(label);
        return label;
    }
}
