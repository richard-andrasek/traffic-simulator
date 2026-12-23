using Godot;
using Traffic.Core;

/// <summary>Asphalt, joins and markings. Drawn in world coordinates; redrawn only when the network or zoom changes.</summary>
public partial class RoadsView : Node2D
{
    public const float MarkingsMinPixelsPerMeter = 1; // about a mile across a 1600 px window
    const float MinMarkingPixels = 1.5f;       // thinner lines can drop out entirely when rasterized
    static readonly Color Asphalt = new("#2E2E2E");
    static readonly Color WhiteLine = new("#F2F2F2");
    static readonly Color YellowLine = new("#F2C200");
    static readonly Color StopRed = new("#C8102E");
    public const float SignSize = 4 * Units.MetersPerFoot; // sign panel width; signs are drawn larger than life to stay readable
    const int SignFontSize = 32;
    const float ArrowLength = 10 * Units.MetersPerFoot;

    Main main = null!;
    RoadNetwork? drawnNetwork;
    long drawnVersion;
    float drawnPixelsPerMeter;

    public void Init(Main main) => this.main = main;

    float PixelsPerMeter => GetCanvasTransform().X.Length();

    public override void _Process(double delta)
    {
        RoadNetwork network = main.Simulation.Network;
        if (network != drawnNetwork || network.Version != drawnVersion || PixelsPerMeter != drawnPixelsPerMeter)
            QueueRedraw();
    }

    public override void _Draw()
    {
        RoadNetwork network = drawnNetwork = main.Simulation.Network;
        drawnVersion = network.Version;
        float pixelsPerMeter = drawnPixelsPerMeter = PixelsPerMeter;

        foreach (PavementStrip strip in MarkingLayout.PocketPavement(network))
            DrawPolyline([.. strip.Line.Select(p => p.ToGodot())], Asphalt, strip.Width);
        foreach (PavementDisc bulb in MarkingLayout.Bulbs(network))
            DrawCircle(bulb.Center.ToGodot(), bulb.Radius, Asphalt);
        foreach (Road road in network.Roads.Values)
            DrawPolyline(network.CurveOf(road.Id).Flatten().ToGodot(), Asphalt, road.Width);
        foreach (int nodeId in network.Nodes.Keys)
            if (network.RoadsAt(nodeId).Count >= 2)
                DrawCircle(network.Nodes[nodeId].Position.ToGodot(), network.JoinRadius(nodeId), Asphalt);

        if (pixelsPerMeter < MarkingsMinPixelsPerMeter)
            return;
        float lineWidth = Mathf.Max(MarkingLayout.LineWidth, MinMarkingPixels / pixelsPerMeter);
        foreach (Marking marking in MarkingLayout.For(network))
            DrawPolyline([.. marking.Points.Select(p => p.ToGodot())], marking.Color == MarkingColor.Yellow ? YellowLine : WhiteLine,
                Mathf.Max(marking.Width, MinMarkingPixels / pixelsPerMeter));
        foreach (PaintedArrow arrow in MarkingLayout.Arrows(network))
            DrawArrow(arrow, lineWidth * 2);
        foreach (SpeedSign sign in network.Signs.Values)
            DrawSign(Picker.SignPosition(network, sign).ToGodot(), Mathf.RoundToInt(Units.MetersPerSecondToMph(sign.Limit)).ToString());
        foreach (Road road in network.Roads.Values)
            foreach (int end in new[] { road.NodeA, road.NodeB })
                if (road.SignInto(end) is var junctionSign and not JunctionSign.None)
                    DrawJunctionSign(this, Picker.JunctionSignPosition(network, road.Id, end).ToGodot(), junctionSign, Colors.White);
    }

    /// <summary>A red octagon with a white border (stop), or a white triangle with a red border, point down (yield).
    /// Tint fades or reddens it for a tool's ghost.</summary>
    public static void DrawJunctionSign(CanvasItem canvas, Vector2 center, JunctionSign sign, Color tint)
    {
        float radius = SignSize * 0.6f;
        Vector2[] Shape(int corners, float r, float turn) =>
            [.. Enumerable.Range(0, corners).Select(k => center + r * Vector2.FromAngle(turn + k * Mathf.Tau / corners))];
        if (sign == JunctionSign.Stop)
        {
            canvas.DrawColoredPolygon(Shape(8, radius, Mathf.Pi / 8), Colors.White * tint);
            canvas.DrawColoredPolygon(Shape(8, radius * 0.85f, Mathf.Pi / 8), StopRed * tint);
        }
        else
        {
            canvas.DrawColoredPolygon(Shape(3, radius * 1.2f, Mathf.Pi / 2), StopRed * tint);   // y-down: first corner points down
            canvas.DrawColoredPolygon(Shape(3, radius * 0.7f, Mathf.Pi / 2), Colors.White * tint);
        }
    }

    /// <summary>A lane arrow: straight, or bending left or right halfway along.</summary>
    void DrawArrow(PaintedArrow arrow, float width)
    {
        Vector2 point = arrow.Point.ToGodot(), along = arrow.Direction.ToGodot().Normalized(), right = new(-along.Y, along.X);
        Vector2 tail = point - along * ArrowLength / 2, bend = arrow.Kind == Turn.Straight ? tail : point;
        Vector2 head = arrow.Kind switch { Turn.Left => -right, Turn.Right => right, _ => along };
        Vector2 tip = bend + head * (arrow.Kind == Turn.Straight ? ArrowLength : ArrowLength / 2);
        Vector2 side = new(-head.Y, head.X);
        DrawPolyline([tail, bend, tip], WhiteLine, width);
        DrawColoredPolygon([tip + head * width, tip - head * ArrowLength / 4 + side * ArrowLength / 6, tip - head * ArrowLength / 4 - side * ArrowLength / 6], WhiteLine);
    }

    /// <summary>A white panel with a black border and the limit, upright on screen.</summary>
    void DrawSign(Vector2 center, string text)
    {
        var size = new Vector2(SignSize, SignSize * 1.2f);
        var panel = new Rect2(center - size / 2, size);
        DrawRect(panel.Grow(SignSize * 0.08f), Colors.Black);
        DrawRect(panel, Colors.White);
        Font font = ThemeDB.FallbackFont;
        float scale = SignSize * 0.8f / font.GetStringSize("00", fontSize: SignFontSize).X;
        Vector2 textSize = font.GetStringSize(text, fontSize: SignFontSize);
        DrawSetTransform(center, 0, Vector2.One * scale);
        DrawString(font, new Vector2(-textSize.X / 2, font.GetAscent(SignFontSize) / 2.6f), text, fontSize: SignFontSize, modulate: Colors.Black);
        DrawSetTransform(Vector2.Zero, 0, Vector2.One);
    }
}
