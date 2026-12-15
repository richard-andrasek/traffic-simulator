using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Traffic.Core;

/// <summary>JSON save/load of a road network. All values in SI (meters, m/s). Reads format 1 (milestone 2) too.</summary>
public static class MapFile
{
    const int Format = 2;

    sealed record MapDto(int Format, List<NodeDto> Nodes, List<RoadDto> Roads, List<SignDto>? Signs);
    sealed record NodeDto(int Id, float X, float Y, float Elevation, RoadEnd? End);
    sealed record RoadDto(int Id, int A, int B, float CurveX, float CurveY, RoadType Type, float Width);
    sealed record SignDto(int Id, int Road, float T, bool Forward, float Limit);

    static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull, // only road ends write "end"
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) },
    };

    public static void Save(RoadNetwork network, Stream stream) => JsonSerializer.Serialize(stream, new MapDto(
        Format,
        [.. network.Nodes.Values.Select(n => new NodeDto(n.Id, n.Position.X, n.Position.Y, n.Elevation, n.End))],
        [.. network.Roads.Values.Select(r => new RoadDto(r.Id, r.NodeA, r.NodeB, r.CurvePoint.X, r.CurvePoint.Y, r.Type, r.Width))],
        [.. network.Signs.Values.Select(s => new SignDto(s.Id, s.RoadId, s.T, s.Forward, s.Limit))]),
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
        if (map.Format is not (1 or Format))
            throw new InvalidDataException($"Unsupported map format {map.Format} (this version reads formats 1 and {Format}).");

        var network = new RoadNetwork();
        foreach (NodeDto n in map.Nodes)
        {
            Require(n is not null && float.IsFinite(n.X) && float.IsFinite(n.Y) && float.IsFinite(n.Elevation), "a node has a bad position");
            Require(!network.Nodes.ContainsKey(n!.Id), $"node id {n.Id} is used twice");
            Require(n.End?.Problem() is null, $"node {n.Id}: {n.End?.Problem()}");
            network.AddNode(new Vector2(n.X, n.Y), n.Id, n.Elevation).End = n.End;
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
        foreach (SignDto s in map.Signs ?? [])
        {
            Require(s is not null && s.T is >= 0 and <= 1 && SpeedLimits.IsValid(s.Limit), "a sign has a bad position or limit");
            Require(s!.Id > 0 && !network.Signs.ContainsKey(s.Id), $"sign id {s.Id} is used twice or invalid");
            Require(network.Roads.ContainsKey(s.Road), $"sign {s.Id} is on a missing road");
            network.SetSign(new SpeedSign(s.Id, s.Road, s.T, s.Forward, s.Limit));
        }
        network.NormalizeRoadEnds();
        return network;
    }

    static void Require(bool condition, string problem)
    {
        if (!condition)
            throw new InvalidDataException($"Not a valid map file: {problem}.");
    }
}
