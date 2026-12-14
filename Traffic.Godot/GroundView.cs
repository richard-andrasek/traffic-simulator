using Godot;

/// <summary>Light green ground with a 10 / 100 / 1000 ft grid, drawn only over the visible area.</summary>
public partial class GroundView : Node2D
{
    const float MetersPerFoot = 0.3048f;
    const float MinGridPixelSpacing = 8;   // a grid level is hidden below this on-screen spacing...
    const float FullGridPixelSpacing = 24; // ...and fades in until fully visible at this spacing
    static readonly Color GroundColor = new("#A8C98F");
    static readonly (float SpacingFeet, float Alpha)[] GridLevels = [(10, 0.08f), (100, 0.16f), (1_000, 0.3f)];

    Transform2D drawnCanvasTransform;
    Vector2 drawnViewportSize;

    public override void _Process(double delta)
    {
        if (GetCanvasTransform() != drawnCanvasTransform || GetViewportRect().Size != drawnViewportSize)
            QueueRedraw();
    }

    public override void _Draw()
    {
        drawnCanvasTransform = GetCanvasTransform();
        drawnViewportSize = GetViewportRect().Size;
        float pixelsPerMeter = drawnCanvasTransform.X.Length();
        Rect2 visible = drawnCanvasTransform.AffineInverse() * GetViewportRect();
        DrawRect(visible, GroundColor);

        foreach (var (spacingFeet, alpha) in GridLevels)
        {
            float spacing = spacingFeet * MetersPerFoot;
            float fade = Mathf.Clamp(Mathf.InverseLerp(MinGridPixelSpacing, FullGridPixelSpacing, spacing * pixelsPerMeter), 0, 1);
            if (fade <= 0)
                continue;

            var points = new List<Vector2>();
            for (float x = Mathf.Ceil(visible.Position.X / spacing) * spacing; x <= visible.End.X; x += spacing)
                points.AddRange([new Vector2(x, visible.Position.Y), new Vector2(x, visible.End.Y)]);
            for (float y = Mathf.Ceil(visible.Position.Y / spacing) * spacing; y <= visible.End.Y; y += spacing)
                points.AddRange([new Vector2(visible.Position.X, y), new Vector2(visible.End.X, y)]);
            // Width -1 draws a 1 px line at any zoom.
            DrawMultiline(points.ToArray(), new Color(0, 0, 0, alpha * fade), -1);
        }
    }
}
