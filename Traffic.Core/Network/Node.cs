using System.Numerics;

namespace Traffic.Core;

/// <summary>A point where roads end. What it is depends on how many roads touch it (see RoadNetwork.KindOf).</summary>
public sealed class Node(int id, Vector2 position, float elevation)
{
    public int Id { get; } = id;

    public Vector2 Position { get; internal set; } = position;

    /// <summary>Always 0 for now; saved so a 3D view or bridges don't change the file format.</summary>
    public float Elevation { get; } = elevation;
}

public enum NodeKind { RoadEnd, Joint, Intersection }
