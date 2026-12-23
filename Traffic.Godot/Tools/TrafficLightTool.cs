using Godot;
using Traffic.Core;

/// <summary>Traffic lights (MILESTONE_7A sections 6.1 and 6.3). The tool: click an intersection, joint or merge to put a light on it, or
/// to take it away; it stays active, Esc returns to Select. Also draws every light's signal heads, above the cars.</summary>
public partial class TrafficLightTool : Node2D
{
    static readonly Color HeadColor = new(0.08f, 0.08f, 0.08f);
    static readonly Color RefusedTint = new(1, 0.2f, 0.2f, 0.7f);
    static readonly (SignalLight Light, Color Color)[] Lamps =
        [(SignalLight.Red, new("#FF3B30")), (SignalLight.Yellow, new("#FFC800")), (SignalLight.Green, new("#2EDB5A"))];
    const float LampRadius = 1 * Units.MetersPerFoot;
    const float HeadLength = 8 * Units.MetersPerFoot, HeadWidth = 2.6f * Units.MetersPerFoot; // across the lane, along it
    const float LampSpacing = 2.5f * Units.MetersPerFoot;
    const float DimLamp = 0.75f;      // how much darker an unlit lamp is
    const float DotPixels = 4;        // zoomed far out: one dot per approach
    const float GhostAlpha = 0.6f;

    Main main = null!;
    int? target;

    public void Init(Main main) => this.main = main;

    RoadNetwork Network => main.Simulation.Network;
    bool Active => main.State.Tool == EditorTool.PlaceLight;

    public override void _Process(double delta)
    {
        target = Active && Picker.At(Network, null, GetGlobalMousePosition(), GetCanvasTransform().X.Length(), lanes: main.Simulation.Lanes) is { Kind: PickKind.Node, Id: var id } ? id : null;
        QueueRedraw();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!Active)
            return;
        switch (@event)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true }:
                GetViewport().GuiReleaseFocus();
                if (target is int node && Network.Nodes.ContainsKey(node))
                    NetworkEditor.SetSignal(Network, node, Network.Nodes[node].Signal is null); // refused where the ghost is red
                break;
            case InputEventKey { Pressed: true, Keycode: Key.Escape }:
                main.State.SetTool(EditorTool.Select);
                break;
            default:
                return;
        }
        GetViewport().SetInputAsHandled();
    }

    public override void _Draw()
    {
        Simulation simulation = main.Simulation;
        float pixelsPerMeter = GetCanvasTransform().X.Length();
        var heads = MarkingLayout.SignalHeads(simulation.Lanes);
        if (pixelsPerMeter < RoadsView.MarkingsMinPixelsPerMeter)
            foreach (var approach in heads.GroupBy(h => h.Lane.Link))
                DrawCircle(approach.First().Point.ToGodot(), DotPixels / pixelsPerMeter, ColorOf(simulation.Signals[approach.First().NodeId].LightOf(approach.First().Phase)));
        else
            foreach (SignalHead head in heads)
                DrawHead(head.Point.ToGodot(), head.Direction.ToGodot().Angle() + Mathf.Pi / 2, simulation.Signals[head.NodeId].LightOf(head.Phase), Colors.White);

        if (target is int node && Network.Nodes.TryGetValue(node, out var at) && at.Signal is null)
            DrawHead(at.Position.ToGodot(), 0, null, Network.TakesSignal(node) ? new Color(1, 1, 1, GhostAlpha) : RefusedTint);
    }

    static Color ColorOf(SignalLight light) => Lamps.Single(l => l.Light == light).Color;

    /// <summary>A dark box with red, yellow and green lamps from left to right as the driver sees it; all lit when
    /// `lit` is null (the tool's ghost).</summary>
    void DrawHead(Vector2 center, float angle, SignalLight? lit, Color tint)
    {
        DrawSetTransform(center, angle);
        DrawRect(new Rect2(-HeadLength / 2, -HeadWidth / 2, HeadLength, HeadWidth), HeadColor * tint);
        for (int i = 0; i < Lamps.Length; i++)
            DrawCircle(new Vector2((i - 1) * LampSpacing, 0), LampRadius, (lit is null || lit == Lamps[i].Light ? Lamps[i].Color : Lamps[i].Color.Darkened(DimLamp)) * tint);
        DrawSetTransform(Vector2.Zero);
    }
}
