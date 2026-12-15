using Godot;
using Traffic.Core;

/// <summary>Road types and tools, swapped for Road, Node, Sign or Car properties while something is selected.</summary>
public partial class LeftToolbar : PanelContainer
{
    const float MinLaneWidthFeet = 9;
    static readonly Color WarningColor = new(1f, 0.6f, 0.2f);

    Main main = null!;
    VBoxContainer roadTypes = null!, roadProperties = null!, nodeProperties = null!, roadEnd = null!, signProperties = null!, carProperties = null!;
    Button selectButton = null!, singleLaneButton = null!, signButton = null!, deleteNodeButton = null!;
    Label roadTypeLabel = null!, laneWarning = null!, nodeKindLabel = null!, nodeRoadsLabel = null!, endCounters = null!, carInfo = null!;
    SpinBox widthBox = null!, generatorBox = null!, sinkBox = null!, defaultLimitBox = null!, signLimitBox = null!;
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
        singleLaneButton = ToolButton("Single lane", tools, EditorTool.DrawRoad);
        signButton = ToolButton("Speed limit", tools, EditorTool.PlaceSign);
        var snap = new CheckBox { Text = "Snap", ButtonPressed = State.SnapEnabled, FocusMode = FocusModeEnum.None };
        snap.Toggled += on => State.SnapEnabled = on;
        roadTypes.AddChild(snap);

        roadProperties = Section(box, "Road Properties");
        roadTypeLabel = AddLabel(roadProperties);
        var widthRow = new HBoxContainer();
        widthRow.AddChild(new Label { Text = "Width (ft)" });
        widthBox = new SpinBox { MinValue = NetworkEditor.MinRoadWidthFeet, MaxValue = NetworkEditor.MaxRoadWidthFeet, Step = 1 };
        widthBox.ValueChanged += feet => NetworkEditor.SetRoadWidth(Network, State.SelectedRoad!.Value, Units.FeetToMeters((float)feet));
        widthRow.AddChild(widthBox);
        roadProperties.AddChild(widthRow);
        laneWarning = AddLabel(roadProperties, $"Lanes under {MinLaneWidthFeet} ft");
        laneWarning.Modulate = WarningColor;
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
        roadEnd = new VBoxContainer();
        nodeProperties.AddChild(roadEnd);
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

        carProperties = Section(box, "Car");
        carInfo = AddLabel(carProperties);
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
        if (carProperties.IsVisibleInTree() && main.Simulation.Cars.FirstOrDefault(c => c.Id == State.SelectedCar) is Car car)
            carInfo.Text = $"Speed {Mph(car.Speed)} mph\nDoing: {car.Doing}\n"
                + $"Thinks limit {Mph(car.RememberedLimit)} mph\n(actual {Mph(car.ActualLimit)} mph)\n"
                + $"From: Node {car.Origin}\nTo: Node {car.Destination}";
    }

    static int Mph(float metersPerSecond) => Mathf.RoundToInt(Units.MetersPerSecondToMph(metersPerSecond));

    void EditEnd(Func<RoadEnd, RoadEnd> change)
    {
        int nodeId = State.SelectedNode!.Value;
        if (Network.Nodes[nodeId].End is RoadEnd end)
            NetworkEditor.SetRoadEnd(Network, nodeId, change(end));
    }

    void Refresh()
    {
        shownVersion = Network.Version;
        selectButton.SetPressedNoSignal(State.Tool == EditorTool.Select);
        singleLaneButton.SetPressedNoSignal(State.Tool == EditorTool.DrawRoad);
        signButton.SetPressedNoSignal(State.Tool == EditorTool.PlaceSign);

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
            roadTypeLabel.Text = "Type: Single lane";
            float widthFeet = Units.MetersToFeet(road.Width);
            widthBox.SetValueNoSignal(Math.Round(widthFeet));
            laneWarning.Visible = widthFeet / RoadTypes.LaneCount(road.Type) < MinLaneWidthFeet;
        }
        if (hasNode)
        {
            int nodeId = State.SelectedNode!.Value;
            nodeKindLabel.Text = Network.KindOf(nodeId) switch
            {
                NodeKind.RoadEnd => "Road end",
                NodeKind.Joint => "Joint",
                _ => "Intersection",
            };
            nodeRoadsLabel.Text = $"Roads: {Network.RoadsAt(nodeId).Count}";
            RoadEnd? end = Network.Nodes[nodeId].End;
            roadEnd.Visible = end is not null;
            if (end is not null)
            {
                generatorBox.SetValueNoSignal(end.GeneratorPerMinute);
                sinkBox.SetValueNoSignal(end.SinkPerMinute);
                defaultLimitBox.SetValueNoSignal(Mph(end.DefaultSpeedLimit));
            }
            string? refusal = NetworkEditor.DeleteNode(Network.Clone(), nodeId);
            deleteNodeButton.Disabled = refusal is not null;
            deleteNodeButton.TooltipText = refusal ?? "";
        }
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
