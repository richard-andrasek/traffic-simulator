using Godot;
using Traffic.Core;
using CoreVector = System.Numerics.Vector2;

public enum PickKind { None, Node, Road, CurvePoint }

public readonly record struct Pick(PickKind Kind, int Id = 0, float T = 0);

/// <summary>What's under the cursor, and where a drawn road's end snaps to. Pixel sizes are divided by zoom.</summary>
public static class Picker
{
    const float NodePickRadiusPixels = 12;
    const float RoadPickSlackPixels = 4;
    const float GridSnapFeet = 10;
    const float AngleSnapDegrees = 15;

    /// <summary>Priority: the selected road's Curve point, then Nodes, then roads.</summary>
    public static Pick At(RoadNetwork network, int? selectedRoad, Vector2 world, float pixelsPerMeter)
    {
        CoreVector point = world.ToCore();
        float radius = NodePickRadiusPixels / pixelsPerMeter;
        if (selectedRoad is int id && network.Roads.TryGetValue(id, out Road? selected)
            && CoreVector.Distance(selected.CurvePoint, point) < radius)
            return new(PickKind.CurvePoint, id);

        var node = network.Nodes.Values.MinBy(n => CoreVector.Distance(n.Position, point));
        if (node is not null && CoreVector.Distance(node.Position, point) < radius)
            return new(PickKind.Node, node.Id);

        Pick best = new(PickKind.None);
        float bestDistance = float.MaxValue;
        foreach (Road road in network.Roads.Values)
        {
            var (t, distance) = network.CurveOf(road.Id).Closest(point);
            if (distance < road.Width / 2 + RoadPickSlackPixels / pixelsPerMeter && distance < bestDistance)
                (best, bestDistance) = (new(PickKind.Road, road.Id, t), distance);
        }
        return best;
    }

    /// <summary>A Node or road under the cursor wins; otherwise grid/angle snapping (if on), then the 20° minimum.</summary>
    public static (RoadAnchor Anchor, Vector2 Point) SnapForDrawing(RoadNetwork network, bool snapEnabled, RoadAnchor? from, Vector2 world, float pixelsPerMeter)
    {
        Pick pick = At(network, null, world, pixelsPerMeter);
        if (pick.Kind == PickKind.Node)
            return (new RoadAnchor.AtNode(pick.Id), network.Nodes[pick.Id].Position.ToGodot());
        if (pick.Kind == PickKind.Road)
        {
            RoadAnchor onRoad = NetworkEditor.SnapOntoRoad(network, pick.Id, pick.T);
            return (onRoad, AnchorPoint(network, onRoad).ToGodot());
        }

        CoreVector point = world.ToCore();
        if (snapEnabled)
            point = from is null ? SnapToGrid(point) : SnapAngleAndLength(AnchorPoint(network, from), point);
        if (from is not null)
        {
            point = NetworkEditor.StretchToMinLength(AnchorPoint(network, from), point);
            point = NetworkEditor.ClampToMinAngle(network, from, point) ?? point;
        }
        return (new RoadAnchor.Free(point), point.ToGodot());
    }

    public static CoreVector SnapToGrid(CoreVector point)
    {
        float grid = Units.FeetToMeters(GridSnapFeet);
        return new(MathF.Round(point.X / grid) * grid, MathF.Round(point.Y / grid) * grid);
    }

    public static CoreVector AnchorPoint(RoadNetwork network, RoadAnchor anchor) => anchor switch
    {
        RoadAnchor.AtNode a => network.Nodes[a.NodeId].Position,
        RoadAnchor.OnRoad r => network.CurveOf(r.RoadId).PointAt(r.T),
        RoadAnchor.Free f => f.Position,
        _ => throw new ArgumentOutOfRangeException(nameof(anchor)),
    };

    static CoreVector SnapAngleAndLength(CoreVector origin, CoreVector point)
    {
        CoreVector offset = point - origin;
        float step = AngleSnapDegrees * MathF.PI / 180, grid = Units.FeetToMeters(GridSnapFeet);
        float angle = MathF.Round(MathF.Atan2(offset.Y, offset.X) / step) * step;
        float length = MathF.Max(grid, MathF.Round(offset.Length() / grid) * grid);
        return origin + length * new CoreVector(MathF.Cos(angle), MathF.Sin(angle));
    }
}
