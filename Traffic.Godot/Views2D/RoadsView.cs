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
    }
}
