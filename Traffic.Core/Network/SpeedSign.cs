namespace Traffic.Core;

/// <summary>A speed limit sign at curve parameter T on a road, for one direction of travel
/// (Forward = Node A toward B). Limit in m/s.</summary>
public sealed record SpeedSign(int Id, int RoadId, float T, bool Forward, float Limit);
