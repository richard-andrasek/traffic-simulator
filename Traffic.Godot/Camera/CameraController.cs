using Godot;
using Traffic.Core;

/// <summary>Zoom toward the cursor and pan. 1 world unit = 1 m, so Zoom is pixels per meter.</summary>
public partial class CameraController : Camera2D
{
    const float MaxViewWidthFeet = 10_560; // 2 miles
    const float MinViewWidthFeet = 50;
    const float StartViewWidthFeet = 1_000;
    const float WheelZoomFactor = 1.1f;
    const float KeyPanScreensPerSecond = 0.75f;

    float ViewportWidth => GetViewportRect().Size.X;

    float ZoomForViewWidth(float feet) => ViewportWidth / (feet * Units.MetersPerFoot);

    public override void _Ready() => Zoom = Vector2.One * ZoomForViewWidth(StartViewWidthFeet);

    public override void _Process(double delta)
    {
        Main main = GetParent<Main>();
        if (main.State.Following && main.Simulation.Cars.FirstOrDefault(c => c.Id == main.State.SelectedCar) is Car car)
            Position = car.PreviousPosition.ToGodot().Lerp(car.Position.ToGodot(), (float)main.Simulation.Clock.Alpha);
        Vector2 direction = Input.GetVector("pan_left", "pan_right", "pan_up", "pan_down");
        Position += direction * KeyPanScreensPerSecond * ViewportWidth / Zoom.X * (float)delta;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        Vector2 screenCenter = GetViewportRect().Size / 2;
        switch (@event)
        {
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp } wheel:
                ZoomAt(wheel.Position, WheelZoomFactor);
                break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelDown } wheel:
                ZoomAt(wheel.Position, 1 / WheelZoomFactor);
                break;
            case InputEventMouseMotion motion when (motion.ButtonMask & (MouseButtonMask.Middle | MouseButtonMask.Right)) != 0:
                Position -= motion.Relative / Zoom.X;
                GetParent<Main>().State.Following = false; // dragging the map ends Follow
                break;
            default:
                if (@event.IsActionPressed("zoom_in", allowEcho: true))
                    ZoomAt(screenCenter, WheelZoomFactor);
                else if (@event.IsActionPressed("zoom_out", allowEcho: true))
                    ZoomAt(screenCenter, 1 / WheelZoomFactor);
                break;
        }
    }

    /// <summary>Changes zoom while keeping the world point under screenPoint in place.</summary>
    void ZoomAt(Vector2 screenPoint, float factor)
    {
        Vector2 fromCenter = screenPoint - GetViewportRect().Size / 2;
        Vector2 worldPoint = Position + fromCenter / Zoom.X;
        float zoom = Mathf.Clamp(Zoom.X * factor, ZoomForViewWidth(MaxViewWidthFeet), ZoomForViewWidth(MinViewWidthFeet));
        Zoom = Vector2.One * zoom;
        Position = worldPoint - fromCenter / zoom;
    }
}
