using Godot;
using Traffic.Core;

/// <summary>Asphalt, joins and markings. Drawn in world coordinates; redrawn only when the network or zoom changes.</summary>
public partial class RoadsView : Node2D
{
    const float MarkingsMinPixelsPerMeter = 1; // about a mile across a 1600 px window
    const float MinMarkingPixels = 1.5f;       // thinner lines can drop out entirely when rasterized
    static readonly Color Asphalt = new("#2E2E2E");
    static readonly Color WhiteLine = new("#F2F2F2");
    static readonly Color YellowLine = new("#F2C200");
    public const float SignSize = 4 * Units.MetersPerFoot; // sign panel width; signs are drawn larger than life to stay readable
    const int SignFontSize = 32;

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

        foreach (Road road in network.Roads.Values)
            DrawPolyline(network.CurveOf(road.Id).Flatten().ToGodot(), Asphalt, road.Width);
        foreach (int nodeId in network.Nodes.Keys)
            if (network.RoadsAt(nodeId).Count >= 2)
                DrawCircle(network.Nodes[nodeId].Position.ToGodot(), network.JoinRadius(nodeId), Asphalt);

        if (pixelsPerMeter < MarkingsMinPixelsPerMeter)
            return;
        float lineWidth = Mathf.Max(MarkingLayout.LineWidth, MinMarkingPixels / pixelsPerMeter);
        foreach (Marking marking in MarkingLayout.For(network))
            DrawPolyline([.. marking.Points.Select(p => p.ToGodot())], marking.Color == MarkingColor.Yellow ? YellowLine : WhiteLine, lineWidth);
        foreach (SpeedSign sign in network.Signs.Values)
            DrawSign(Picker.SignPosition(network, sign).ToGodot(), Mathf.RoundToInt(Units.MetersPerSecondToMph(sign.Limit)).ToString());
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
