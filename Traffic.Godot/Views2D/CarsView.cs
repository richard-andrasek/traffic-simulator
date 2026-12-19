using Godot;
using Traffic.Core;

/// <summary>Cars as rectangles, interpolated between simulation ticks. The selected car is outlined, with its route.</summary>
public partial class CarsView : Node2D
{
    const float MinCarPixels = 3; // zoomed far out, cars stay visible as dots
    static readonly Color SelectedOutline = new(0.2f, 0.5f, 1f);
    static readonly Color RouteColor = new(0.2f, 0.5f, 1f, 0.6f);

    Main main = null!;

    public void Init(Main main) => this.main = main;

    public override void _Process(double delta) => QueueRedraw();

    public override void _Draw()
    {
        Simulation simulation = main.Simulation;
        float alpha = (float)simulation.Clock.Alpha, pixelsPerMeter = GetCanvasTransform().X.Length();
        foreach (Car car in simulation.Cars)
        {
            float length = Mathf.Max(car.Length, MinCarPixels / pixelsPerMeter), width = Mathf.Max(car.Width, MinCarPixels / pixelsPerMeter);
            Vector2 front = car.PreviousPosition.ToGodot().Lerp(car.Position.ToGodot(), alpha);
            DrawSetTransform(front, Mathf.LerpAngle(car.PreviousHeading, car.Heading, alpha));
            var body = new Rect2(-length, -width / 2, length, width);
            var color = Color.FromHsv(car.Hue, 0.65f, 0.9f);
            DrawRect(body, color);
            DrawRect(new Rect2(-length * 0.25f, -width / 2, length * 0.25f, width), color.Darkened(0.35f)); // the front
            if (car.Id == main.State.SelectedCar)
                DrawRect(body.Grow(2 / pixelsPerMeter), SelectedOutline, filled: false, width: 2 / pixelsPerMeter);
        }
        DrawSetTransform(Vector2.Zero);

        if (simulation.Cars.FirstOrDefault(c => c.Id == main.State.SelectedCar) is Car selected)
            for (int k = selected.RouteIndex; k < selected.Route.Count; k++)
                DrawPolyline([.. selected.Route[k].Points.Select(p => p.ToGodot())], RouteColor, 2 / pixelsPerMeter);
    }
}
