using Godot;
using Traffic.Core;

/// <summary>Click a road to place a speed limit sign on the side clicked (it applies to the traffic on that side).
/// Esc returns to Select.</summary>
public partial class SignTool : Node2D
{
    const float NewSignMph = 35;
    static readonly Color GhostColor = new(1, 1, 1, 0.6f);

    Main main = null!;
    (int Road, float T, bool Forward)? target;

    public void Init(Main main) => this.main = main;

    RoadNetwork Network => main.Simulation.Network;
    bool Active => main.State.Tool == EditorTool.PlaceSign;

    public override void _Process(double delta)
    {
        target = null;
        if (Active)
        {
            Vector2 mouse = GetGlobalMousePosition();
            Pick pick = Picker.At(Network, null, mouse, GetCanvasTransform().X.Length());
            if (pick.Kind == PickKind.Road)
                target = (pick.Id, pick.T, Network.Roads[pick.Id].Type == RoadType.OneWay // one-way: always its direction
                    || Picker.ClickedForwardSide(Network, pick.Id, pick.T, mouse));
        }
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
                if (target is var (road, t, forward)
                    && NetworkEditor.AddSign(Network, road, t, forward, Units.MphToMetersPerSecond(NewSignMph), out int sign) is null)
                {
                    main.State.SetTool(EditorTool.Select);
                    main.State.Select(PickKind.Sign, sign);
                }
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
        if (target is var (road, t, forward))
            DrawCircle(Picker.SignPosition(Network, road, t, forward).ToGodot(), RoadsView.SignSize, GhostColor);
    }
}
