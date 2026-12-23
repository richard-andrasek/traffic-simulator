using Godot;
using Traffic.Core;

/// <summary>Hover, select, drag Nodes and Curve points, double-click to straighten or split, Delete, Esc.</summary>
public partial class SelectTool : Node2D
{
    static readonly Color HoverColor = new(0.55f, 0.8f, 1f, 0.35f);
    static readonly Color SelectedColor = new(0.2f, 0.5f, 1f, 0.45f);
    static readonly Color NodeHandleColor = Colors.White;
    static readonly Color CurveHandleColor = new(1f, 0.6f, 0.1f);
    static readonly Color HandleOutlineColor = new(0.1f, 0.1f, 0.1f);
    const float HandleRadiusPixels = 6;
    const float DragThresholdPixels = 3;
    const int NodeLabelFontSize = 14; // a press that moves less than this is a click, not a drag

    Main main = null!;
    Pick hover;
    PickKind dragging = PickKind.None;
    int dragId;
    Vector2 grabOffset;
    Vector2 pressScreenPosition;
    bool moved;

    public void Init(Main main) => this.main = main;

    RoadNetwork Network => main.Simulation.Network;
    EditorState State => main.State;
    bool Active => State.Tool == EditorTool.Select;
    float PixelsPerMeter => GetCanvasTransform().X.Length();

    Pick PickUnderMouse() => Picker.At(Network, State.SelectedRoad, GetGlobalMousePosition(), PixelsPerMeter, main.Simulation.Cars, main.Simulation.Lanes);

    public override void _Process(double delta)
    {
        hover = Active && dragging == PickKind.None ? PickUnderMouse() : default;
        QueueRedraw();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!Active)
            return;
        switch (@event)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } click:
                GetViewport().GuiReleaseFocus();
                Press(PickUnderMouse(), click);
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false }:
                if (dragging == PickKind.Node && !moved)
                    State.Select(PickKind.Node, dragId);
                dragging = PickKind.None;
                break;
            case InputEventMouseMotion motion when dragging != PickKind.None:
                moved |= motion.Position.DistanceTo(pressScreenPosition) >= DragThresholdPixels;
                if (moved)
                    Drag((GetGlobalMousePosition() + grabOffset).ToCore());
                break;
            case InputEventKey { Pressed: true, Keycode: Key.Delete or Key.Backspace }:
                DeleteSelected();
                break;
            case InputEventKey { Pressed: true, Keycode: Key.Escape }:
                State.ClearSelection();
                break;
            default:
                return;
        }
        GetViewport().SetInputAsHandled();
    }

    void Press(Pick pick, InputEventMouseButton click)
    {
        if (click.DoubleClick)
        {
            if (pick.Kind == PickKind.CurvePoint)
                NetworkEditor.StraightenRoad(Network, pick.Id);
            else if (pick.Kind == PickKind.Road)
                switch (NetworkEditor.SnapOntoRoad(Network, pick.Id, pick.T))
                {
                    case RoadAnchor.AtNode near:
                        State.Select(PickKind.Node, near.NodeId);
                        break;
                    case RoadAnchor.OnRoad at when NetworkEditor.SplitRoad(Network, at.RoadId, at.T, out int node) is null:
                        State.Select(PickKind.Node, node);
                        break;
                }
            return;
        }
        switch (pick.Kind)
        {
            case PickKind.Node or PickKind.CurvePoint:
                (dragging, dragId, moved, pressScreenPosition) = (pick.Kind, pick.Id, false, click.Position);
                var handle = pick.Kind == PickKind.Node ? Network.Nodes[pick.Id].Position : Network.Roads[pick.Id].CurvePoint;
                grabOffset = handle.ToGodot() - GetGlobalMousePosition();
                break;
            case PickKind.Road or PickKind.Sign or PickKind.Car:
                State.Select(pick.Kind, pick.Id);
                break;
            default:
                State.ClearSelection();
                break;
        }
    }

    /// <summary>Refused moves are simply not applied, so the handle stops at the last valid spot.</summary>
    void Drag(System.Numerics.Vector2 position)
    {
        if (dragging == PickKind.Node)
            NetworkEditor.MoveNode(Network, dragId, State.SnapEnabled ? Picker.SnapToGrid(position) : position);
        else
            NetworkEditor.MoveCurvePoint(Network, dragId, position);
    }

    void DeleteSelected()
    {
        if (State.SelectedRoad is int road)
            NetworkEditor.DeleteRoad(Network, road);
        else if (State.SelectedSign is int sign)
            NetworkEditor.DeleteSign(Network, sign);
        else if (State.SelectedCar is int car)
            main.Simulation.RemoveCar(car);
        else if (State.SelectedNode is int node && NetworkEditor.DeleteNode(Network, node) is not null)
            return;
        State.ClearSelection();
    }

    public override void _Draw()
    {
        if (!Active)
            return;
        if (hover.Kind == PickKind.Road && hover.Id != State.SelectedRoad)
            DrawRoad(hover.Id, HoverColor);
        if (State.SelectedRoad is int road && Network.Roads.TryGetValue(road, out Road? selected))
        {
            DrawRoad(road, SelectedColor);
            foreach (int end in new[] { selected.NodeA, selected.NodeB })
            {
                // Labelled so the road's "Into node N" pocket settings can be matched to the map.
                Vector2 at = Network.Nodes[end].Position.ToGodot();
                DrawHandle(at, NodeHandleColor);
                DrawSetTransform(at, 0, Vector2.One / PixelsPerMeter);
                DrawString(ThemeDB.FallbackFont, new Vector2(10, -10), $"Node {end}", fontSize: NodeLabelFontSize, modulate: Colors.White);
                DrawSetTransform(Vector2.Zero, 0, Vector2.One);
            }
            DrawHandle(selected.CurvePoint.ToGodot(), CurveHandleColor);
        }
        foreach (int? sign in new[] { State.SelectedSign, hover.Kind == PickKind.Sign ? hover.Id : null })
            if (sign is int id && Network.Signs.TryGetValue(id, out SpeedSign? s))
                DrawCircle(Picker.SignPosition(Network, s).ToGodot(), RoadsView.SignSize, sign == State.SelectedSign ? SelectedColor : HoverColor);
        foreach (int? node in new[] { State.SelectedNode, hover.Kind == PickKind.Node ? hover.Id : null })
            if (node is int id && Network.Nodes.TryGetValue(id, out var n))
                DrawHandle(n.Position.ToGodot(), NodeHandleColor);
    }

    void DrawRoad(int roadId, Color color) =>
        DrawPolyline(Network.CurveOf(roadId).Flatten().ToGodot(), color, Network.Roads[roadId].Width);

    void DrawHandle(Vector2 position, Color color)
    {
        float radius = HandleRadiusPixels / PixelsPerMeter;
        DrawCircle(position, radius * 1.4f, HandleOutlineColor);
        DrawCircle(position, radius, color);
    }
}
