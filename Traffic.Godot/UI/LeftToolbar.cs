using Godot;
using Traffic.Core;

/// <summary>Road types and tools, swapped for Road Properties or Node Properties while something is selected.</summary>
public partial class LeftToolbar : PanelContainer
{
    const float MinLaneWidthFeet = 9;
    static readonly Color WarningColor = new(1f, 0.6f, 0.2f);

    Main main = null!;
    VBoxContainer roadTypes = null!, roadProperties = null!, nodeProperties = null!;
    Button selectButton = null!, singleLaneButton = null!, deleteNodeButton = null!;
    Label roadTypeLabel = null!, laneWarning = null!, nodeKindLabel = null!, nodeRoadsLabel = null!;
    SpinBox widthBox = null!;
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
                State.SelectNode(node);
        });
        AddButton(roadProperties, "Delete road", () =>
        {
            NetworkEditor.DeleteRoad(Network, State.SelectedRoad!.Value);
            State.ClearSelection();
        });

        nodeProperties = Section(box, "Node Properties");
        nodeKindLabel = AddLabel(nodeProperties);
        nodeRoadsLabel = AddLabel(nodeProperties);
        deleteNodeButton = AddButton(nodeProperties, "Delete node", () =>
        {
            if (NetworkEditor.DeleteNode(Network, State.SelectedNode!.Value) is null)
                State.ClearSelection();
        });

        State.Changed += Refresh;
        Refresh();
    }

    public override void _Process(double delta)
    {
        if (Network.Version != shownVersion)
            Refresh();
    }

    void Refresh()
    {
        shownVersion = Network.Version;
        selectButton.SetPressedNoSignal(State.Tool == EditorTool.Select);
        singleLaneButton.SetPressedNoSignal(State.Tool == EditorTool.DrawRoad);

        Network.Roads.TryGetValue(State.SelectedRoad ?? 0, out Road? road);
        bool hasNode = Network.Nodes.ContainsKey(State.SelectedNode ?? 0);
        roadTypes.Visible = road is null && !hasNode;
        roadProperties.Visible = road is not null;
        nodeProperties.Visible = hasNode;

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

    static Label AddLabel(Container parent, string text = "")
    {
        var label = new Label { Text = text };
        parent.AddChild(label);
        return label;
    }
}
