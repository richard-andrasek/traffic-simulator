using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Traffic.Core;

/// <summary>JSON save/load of a road network and the map's Driver… settings. All values in SI (meters, m/s).
/// Only format 1 is read.</summary>
public static class MapFile
{
    const int Format = 1;

    sealed record MapDto(int Format, List<NodeDto> Nodes, List<RoadDto> Roads, List<SignDto> Signs, List<DriverDto> Drivers);
    sealed record DriverDto(Trait Trait, bool Enabled, float Weight);
    sealed record NodeDto(int Id, float X, float Y, float Elevation, RoadEnd? End, SignalSettings? Signal = null);
    sealed record RoadDto(int Id, int A, int B, float CurveX, float CurveY, RoadType Type, float Width,
        int? OneWayLanes = null, float? BulbDiameter = null, Pockets? PocketsAtA = null, Pockets? PocketsAtB = null, float? PocketLength = null,
        JunctionSign? SignAtA = null, JunctionSign? SignAtB = null);
    sealed record SignDto(int Id, int Road, float T, bool Forward, float Limit);

    static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull, // e.g. only road ends write "end"
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) },
    };

    public static void Save(RoadNetwork network, TraitSettings drivers, Stream stream) => JsonSerializer.Serialize(stream, new MapDto(
        Format,
        [.. network.Nodes.Values.Select(n => new NodeDto(n.Id, n.Position.X, n.Position.Y, n.Elevation, n.End, n.Signal))],
        [.. network.Roads.Values.Select(r => new RoadDto(r.Id, r.NodeA, r.NodeB, r.CurvePoint.X, r.CurvePoint.Y, r.Type, r.Width,
            // Only what the road's type uses is written.
            r.Type == RoadType.OneWay ? r.OneWayLanes : null,
            r.Type == RoadType.CulDeSac ? r.BulbDiameter : null,
            r.PocketsAtA == Pockets.None ? null : r.PocketsAtA,
            r.PocketsAtB == Pockets.None ? null : r.PocketsAtB,
            r.PocketsAtA != Pockets.None || r.PocketsAtB != Pockets.None ? r.PocketLength : null,
            r.SignAtA == JunctionSign.None ? null : r.SignAtA,
            r.SignAtB == JunctionSign.None ? null : r.SignAtB))],
        [.. network.Signs.Values.Select(s => new SignDto(s.Id, s.RoadId, s.T, s.Forward, s.Limit))],
        [.. Personality.All.Select(t => new DriverDto(t, drivers[t].Enabled, drivers[t].Weight))]),
        Options);

    /// <summary>Throws InvalidDataException with a readable message for anything malformed.</summary>
    public static (RoadNetwork Network, TraitSettings Drivers) Load(Stream stream)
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
        if (map is null || map.Nodes is null || map.Roads is null || map.Signs is null || map.Drivers is null)
            throw new InvalidDataException("Not a valid map file: missing nodes, roads, signs or drivers.");
        if (map.Format != Format)
            throw new InvalidDataException($"Unsupported map format {map.Format} (this version reads format {Format}).");

        var network = new RoadNetwork();
        foreach (NodeDto n in map.Nodes)
        {
            Require(n is not null && float.IsFinite(n.X) && float.IsFinite(n.Y) && float.IsFinite(n.Elevation), "a node has a bad position");
            Require(!network.Nodes.ContainsKey(n!.Id), $"node id {n.Id} is used twice");
            Require(n.End?.Problem() is null, $"node {n.Id}: {n.End?.Problem()}");
            Require(n.Signal is null || n.Signal.Greens is not null && n.Signal.Greens.All(SignalSettings.IsValidGreen), $"node {n.Id} has a bad traffic light");
            Node node = network.AddNode(new Vector2(n.X, n.Y), n.Id, n.Elevation);
            (node.End, node.Signal) = (n.End, n.Signal);
        }
        foreach (RoadDto r in map.Roads)
        {
            Require(r is not null && float.IsFinite(r.CurveX) && float.IsFinite(r.CurveY), "a road has a bad curve point");
            Require(!network.Roads.ContainsKey(r!.Id), $"road id {r.Id} is used twice");
            Require(network.Nodes.ContainsKey(r.A) && network.Nodes.ContainsKey(r.B) && r.A != r.B, $"road {r.Id} has bad end nodes");
            Require(r.Width >= NetworkEditor.MinRoadWidthFeet * Units.MetersPerFoot && r.Width <= NetworkEditor.MaxRoadWidthFeet * Units.MetersPerFoot,
                $"road {r.Id} has a bad width");
            Require(Enum.IsDefined(r.Type), $"road {r.Id} has an unknown type");
            Require(r.OneWayLanes is null or (>= 1 and <= RoadTypes.MaxOneWayLanes), $"road {r.Id} has a bad lane count");
            Require(r.BulbDiameter is null || InFeet(r.BulbDiameter.Value, RoadTypes.MinBulbFeet, RoadTypes.MaxBulbFeet), $"road {r.Id} has a bad bulb diameter");
            Require(r.PocketLength is null || InFeet(r.PocketLength.Value, RoadTypes.MinPocketFeet, RoadTypes.MaxPocketFeet), $"road {r.Id} has a bad pocket length");
            Require(r.PocketsAtA is null or (>= Pockets.None and <= (Pockets.Left | Pockets.Right))
                && r.PocketsAtB is null or (>= Pockets.None and <= (Pockets.Left | Pockets.Right)), $"road {r.Id} has bad pockets");
            Require((r.SignAtA is null || Enum.IsDefined(r.SignAtA.Value)) && (r.SignAtB is null || Enum.IsDefined(r.SignAtB.Value)), $"road {r.Id} has a bad stop or yield sign");
            var road = new Road(r.Id, r.A, r.B, new Vector2(r.CurveX, r.CurveY), r.Type, r.Width);
            road.OneWayLanes = r.OneWayLanes ?? road.OneWayLanes;
            road.BulbDiameter = r.BulbDiameter ?? road.BulbDiameter;
            road.PocketLength = r.PocketLength ?? road.PocketLength;
            // Pockets where they aren't allowed (the end isn't an intersection) are dropped by Normalize.
            (road.PocketsAtA, road.PocketsAtB) = (r.PocketsAtA ?? Pockets.None, r.PocketsAtB ?? Pockets.None);
            (road.SignAtA, road.SignAtB) = (r.SignAtA ?? JunctionSign.None, r.SignAtB ?? JunctionSign.None); // likewise

            network.AddRoad(road);
        }
        foreach (SignDto s in map.Signs)
        {
            Require(s is not null && s.T is >= 0 and <= 1 && SpeedLimits.IsValid(s.Limit), "a sign has a bad position or limit");
            Require(s!.Id > 0 && !network.Signs.ContainsKey(s.Id), $"sign id {s.Id} is used twice or invalid");
            Require(network.Roads.ContainsKey(s.Road), $"sign {s.Id} is on a missing road");
            network.SetSign(new SpeedSign(s.Id, s.Road, s.T, s.Forward, s.Limit));
        }
        network.Normalize();

        foreach (DriverDto d in map.Drivers)
            Require(d is not null && Enum.IsDefined(d.Trait) && float.IsFinite(d.Weight) && d.Weight is >= 0 and <= 100, "a driver setting has a bad trait or weight");
        Require(map.Drivers.Select(d => d.Trait).Order().SequenceEqual(Personality.All), "the driver settings need each trait once");
        return (network, new TraitSettings(Personality.All.Select(t => map.Drivers.Single(d => d.Trait == t)).Select(d => new TraitSetting(d.Enabled, d.Weight))));
    }

    static bool InFeet(float meters, float min, float max) =>
        float.IsFinite(meters) && meters >= min * Units.MetersPerFoot - 1e-4f && meters <= max * Units.MetersPerFoot + 1e-4f;

    static void Require(bool condition, string problem)
    {
        if (!condition)
            throw new InvalidDataException($"Not a valid map file: {problem}.");
    }
}
