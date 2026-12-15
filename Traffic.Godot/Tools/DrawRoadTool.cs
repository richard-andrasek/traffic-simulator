using Godot;
using Traffic.Core;
using CoreVector = System.Numerics.Vector2;

/// <summary>Click, click, click draws a chain of roads; double-click or Enter finishes the chain; Esc drops the ghost road and returns to Select.
/// A divided road is drawn along its median: each click adds two one-way roads, one each side, whose ends snap on their own.</summary>
public partial class DrawRoadTool : Node2D
{
    static readonly Color GhostColor = new(0.25f, 0.25f, 0.25f, 0.6f);
    static readonly Color RefusedColor = new(0.85f, 0.1f, 0.1f, 0.6f);
    static readonly Color RefusedTextColor = new(0.6f, 0, 0);
    const float SnapMarkerRadiusPixels = 4;
    const int TooltipFontSize = 16;

    /// <summary>A divided road's two roads; Corner moves the end Nodes of the last pair so the bend keeps its gap.</summary>
    record struct Pair(RoadAnchor RightFrom, RoadAnchor RightTo, RoadAnchor LeftFrom, RoadAnchor LeftTo, (CoreVector Right, CoreVector Left)? Corner);

    Main main = null!;
    RoadAnchor? start;
    (RoadAnchor Anchor, Vector2 Point) target;
    string? refusal;
    RoadType? drawType;

    // Divided road: where the median starts, the direction of the last piece, and the Nodes it ended at.
    CoreVector? median;
    CoreVector inDirection;
    (int Right, int Left)? ends;
    bool endsFree; // placed free (not snapped), so they may move to the miter corner
    Pair pair;

    public void Init(Main main) => this.main = main;

    RoadNetwork Network => main.Simulation.Network;
    bool Active => main.State.Tool == EditorTool.DrawRoad;
    float PixelsPerMeter => GetCanvasTransform().X.Length();
    RoadType? DrawType => main.State.DrawType;

    public override void _Process(double delta)
    {
        if (!Active || DrawType != drawType)
            Finish();
        drawType = DrawType;
        if (Active)
            UpdateTarget();
        QueueRedraw();
    }

    void Finish() => (start, median, ends) = (null, null, null);

    void UpdateTarget()
    {
        RoadAnchor? from = DrawType is null ? median is CoreVector m ? new RoadAnchor.Free(m) : null : start;
        target = Picker.SnapForDrawing(Network, main.State.SnapEnabled, from, GetGlobalMousePosition(), PixelsPerMeter);
        if (DrawType is RoadType type)
            refusal = start is null ? null : NetworkEditor.AddRoad(Network.Clone(), start, target.Anchor, out _, type);
        else if (median is not null)
        {
            pair = PairTo(target.Point.ToCore());
            refusal = Place(Network.Clone(), pair, out _, out _);
        }
        else
            refusal = null;
    }

    Pair PairTo(CoreVector to)
    {
        var (rightFrom, rightTo, leftFrom, leftTo) = DividedRoad.Offsets(median!.Value, to);
        RoadAnchor Snap(CoreVector point) => Picker.SnapForDrawing(Network, false, null, point.ToGodot(), PixelsPerMeter).Anchor;
        if (ends is not var (right, left))
            return new(Snap(rightFrom), Snap(rightTo), Snap(leftFrom), Snap(leftTo), null);
        CoreVector outDirection = to - median.Value;
        var corner = endsFree
            ? (DividedRoad.Corner(median.Value, inDirection, outDirection, 1), DividedRoad.Corner(median.Value, inDirection, outDirection, -1))
            : ((CoreVector, CoreVector)?)null;
        return new(new RoadAnchor.AtNode(right), Snap(rightTo), new RoadAnchor.AtNode(left), Snap(leftTo), corner);
    }

    string? Place(RoadNetwork network, Pair p, out int rightEnd, out int leftEnd)
    {
        (rightEnd, leftEnd) = (0, 0);
        if (p.Corner is var (right, left) && ends is var (r, l)
            && (NetworkEditor.MoveNode(network, r, right) ?? NetworkEditor.MoveNode(network, l, left)) is string refused)
            return refused;
        return NetworkEditor.AddDividedRoad(network, p.RightFrom, p.RightTo, p.LeftFrom, p.LeftTo, out rightEnd, out leftEnd);
    }

    void Click()
    {
        CoreVector point = target.Point.ToCore();
        if (DrawType is RoadType type)
        {
            if (start is null)
                start = target.Anchor;
            else if (refusal is null && NetworkEditor.AddRoad(Network, start, target.Anchor, out int end, type) is null)
            {
                start = new RoadAnchor.AtNode(end);
                if (type == RoadType.CulDeSac) // a cul-de-sac ends at its bulb: nothing to chain on from it
                {
                    Finish();
                    main.State.SetTool(EditorTool.Select);
                }
            }
        }
        else if (median is null)
            median = point;
        else if (refusal is null && Place(Network, pair, out int right, out int left) is null)
        {
            (ends, endsFree, inDirection, median) = ((right, left), pair.RightTo is RoadAnchor.Free && pair.LeftTo is RoadAnchor.Free, point - median.Value, point);
        }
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
                    Finish(); // the double-click's first press already placed the last road
                else
                    Click();
                break;
            case InputEventKey { Pressed: true, Keycode: Key.Enter or Key.KpEnter }:
                Finish();
                break;
            case InputEventKey { Pressed: true, Keycode: Key.Escape }:
                Finish();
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
        Color color = refusal is null ? GhostColor : RefusedColor;
        if (DrawType is RoadType type)
        {
            if (start is not null)
                DrawLine(Picker.AnchorPoint(Network, start).ToGodot(), target.Point, color, RoadTypes.DefaultWidth(type));
            if (type == RoadType.CulDeSac && start is not null)
                DrawCircle(target.Point, Units.FeetToMeters(RoadTypes.DefaultBulbFeet) / 2, color);
        }
        else if (median is not null)
        {
            float width = RoadTypes.DefaultWidth(RoadType.OneWay);
            DrawLine((pair.Corner?.Right ?? Picker.AnchorPoint(Network, pair.RightFrom)).ToGodot(), Picker.AnchorPoint(Network, pair.RightTo).ToGodot(), color, width);
            DrawLine((pair.Corner?.Left ?? Picker.AnchorPoint(Network, pair.LeftFrom)).ToGodot(), Picker.AnchorPoint(Network, pair.LeftTo).ToGodot(), color, width);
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
