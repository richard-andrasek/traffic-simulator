using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Traffic.Core;

/// <summary>JSON save/load of a road network. All values in SI (meters).</summary>
public static class MapFile
{
    const int Format = 1;

    sealed record MapDto(int Format, List<NodeDto> Nodes, List<RoadDto> Roads);
    sealed record NodeDto(int Id, float X, float Y, float Elevation);
    sealed record RoadDto(int Id, int A, int B, float CurveX, float CurveY, RoadType Type, float Width);

    static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) },
    };

    public static void Save(RoadNetwork network, Stream stream) => JsonSerializer.Serialize(stream, new MapDto(
        Format,
        [.. network.Nodes.Values.Select(n => new NodeDto(n.Id, n.Position.X, n.Position.Y, n.Elevation))],
        [.. network.Roads.Values.Select(r => new RoadDto(r.Id, r.NodeA, r.NodeB, r.CurvePoint.X, r.CurvePoint.Y, r.Type, r.Width))]),
        Options);

    /// <summary>Throws InvalidDataException with a readable message for anything malformed.</summary>
    public static RoadNetwork Load(Stream stream)
    {
        MapDto? map;
        try
        {
            map = JsonSerializer.Deserialize<MapDto>(stream, Options);
        }
        catch (JsonException e)
        {
            throw new InvalidDataException($"Not a valid map file: {e.Message}", e);
        }
        if (map is null || map.Nodes is null || map.Roads is null)
            throw new InvalidDataException("Not a valid map file: missing nodes or roads.");
        if (map.Format != Format)
            throw new InvalidDataException($"Unsupported map format {map.Format} (this version reads format {Format}).");

        var network = new RoadNetwork();
        foreach (NodeDto n in map.Nodes)
        {
            Require(n is not null && float.IsFinite(n.X) && float.IsFinite(n.Y) && float.IsFinite(n.Elevation), "a node has a bad position");
            Require(!network.Nodes.ContainsKey(n!.Id), $"node id {n.Id} is used twice");
            network.AddNode(new Vector2(n.X, n.Y), n.Id, n.Elevation);
        }
        foreach (RoadDto r in map.Roads)
        {
            Require(r is not null && float.IsFinite(r.CurveX) && float.IsFinite(r.CurveY), "a road has a bad curve point");
            Require(!network.Roads.ContainsKey(r!.Id), $"road id {r.Id} is used twice");
            Require(network.Nodes.ContainsKey(r.A) && network.Nodes.ContainsKey(r.B) && r.A != r.B, $"road {r.Id} has bad end nodes");
            Require(r.Width >= NetworkEditor.MinRoadWidthFeet * Units.MetersPerFoot && r.Width <= NetworkEditor.MaxRoadWidthFeet * Units.MetersPerFoot,
                $"road {r.Id} has a bad width");
            Require(Enum.IsDefined(r.Type), $"road {r.Id} has an unknown type");
            network.AddRoad(r.A, r.B, new Vector2(r.CurveX, r.CurveY), r.Type, r.Width, r.Id);
        }
        return network;
    }

    static void Require(bool condition, string problem)
    {
        if (!condition)
            throw new InvalidDataException($"Not a valid map file: {problem}.");
    }
}
