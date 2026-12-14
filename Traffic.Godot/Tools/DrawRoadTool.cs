using Godot;
using Traffic.Core;

/// <summary>Click, click, click draws a chain of roads; double-click or Enter finishes the chain; Esc drops the ghost road and returns to Select.</summary>
public partial class DrawRoadTool : Node2D
{
    static readonly Color GhostColor = new(0.25f, 0.25f, 0.25f, 0.6f);
    static readonly Color RefusedColor = new(0.85f, 0.1f, 0.1f, 0.6f);
    static readonly Color RefusedTextColor = new(0.6f, 0, 0);
    const float SnapMarkerRadiusPixels = 4;
    const int TooltipFontSize = 16;

    Main main = null!;
    RoadAnchor? start;
    (RoadAnchor Anchor, Vector2 Point) target;
    string? refusal;

    public void Init(Main main) => this.main = main;

    RoadNetwork Network => main.Simulation.Network;
    bool Active => main.State.Tool == EditorTool.DrawRoad;
    float PixelsPerMeter => GetCanvasTransform().X.Length();

    public override void _Process(double delta)
    {
        if (Active)
            UpdateTarget();
        else
            start = null;
        QueueRedraw();
    }

    void UpdateTarget()
    {
        target = Picker.SnapForDrawing(Network, main.State.SnapEnabled, start, GetGlobalMousePosition(), PixelsPerMeter);
        refusal = start is null ? null : NetworkEditor.AddRoad(Network.Clone(), start, target.Anchor, out _);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!Active)
            return;
        switch (@event)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } click:
                GetViewport().GuiReleaseFocus();
                UpdateTarget();
                if (click.DoubleClick)
                    start = null; // the double-click's first press already placed the last road
                else if (start is null)
                    start = target.Anchor;
                else if (refusal is null && NetworkEditor.AddRoad(Network, start, target.Anchor, out int end) is null)
                    start = new RoadAnchor.AtNode(end);
                break;
            case InputEventKey { Pressed: true, Keycode: Key.Enter or Key.KpEnter }:
                start = null;
                break;
            case InputEventKey { Pressed: true, Keycode: Key.Escape }:
                start = null;
                main.State.SetTool(EditorTool.Select);
                break;
            default:
                return;
        }
        GetViewport().SetInputAsHandled();
    }

    public override void _Draw()
    {
        if (!Active)
            return;
        float pixelsPerMeter = PixelsPerMeter;
        if (start is not null)
        {
            Vector2 from = Picker.AnchorPoint(Network, start).ToGodot();
            DrawLine(from, target.Point, refusal is null ? GhostColor : RefusedColor, RoadTypes.DefaultWidth(RoadType.SingleLane));
        }
        DrawCircle(target.Point, SnapMarkerRadiusPixels / pixelsPerMeter, Colors.White);
        if (refusal is not null)
        {
            // Text at a fixed screen size next to the cursor.
            DrawSetTransform(target.Point, 0, Vector2.One / pixelsPerMeter);
            DrawString(ThemeDB.FallbackFont, new Vector2(14, -10), refusal, fontSize: TooltipFontSize, modulate: RefusedTextColor);
            DrawSetTransform(Vector2.Zero, 0, Vector2.One);
        }
    }
}
