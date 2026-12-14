using System.Numerics;

namespace Traffic.Core;

/// <summary>Where a drawn road starts or ends, as decided by the view's snapping.</summary>
public abstract record RoadAnchor
{
    public sealed record AtNode(int NodeId) : RoadAnchor;

    /// <summary>A point on an existing road; the road is split there.</summary>
    public sealed record OnRoad(int RoadId, float T) : RoadAnchor;

    /// <summary>Empty ground; a new Node.</summary>
    public sealed record Free(Vector2 Position) : RoadAnchor;
}
