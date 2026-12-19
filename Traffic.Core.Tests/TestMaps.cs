using System.Numerics;
using Traffic.Core;

namespace Traffic.Core.Tests;

static class TestMaps
{
    /// <summary>A driver scoring exactly the default weights, in a typical car.</summary>
    public static readonly DriverParams AverageDriver = Personality.Params(
        new Traits(Personality.All.Select(t => TraitSettings.Default[t].Weight)), CarSpecs.Typical, 0);

    public static RoadAnchor Free(float x, float y) => new RoadAnchor.Free(new Vector2(x, y));

    public static int NodeAt(RoadNetwork net, float x, float y) =>
        net.Nodes.Values.Single(n => Vector2.Distance(n.Position, new(x, y)) < 0.01f).Id;

    /// <summary>One straight road from (0,0) to (length,0).</summary>
    public static RoadNetwork Straight(float length = 300)
    {
        var net = new RoadNetwork();
        Assert.Null(NetworkEditor.AddRoad(net, Free(0, 0), Free(length, 0), out _));
        return net;
    }

    /// <summary>Two roads crossing at the origin: a 4-way intersection with road ends 200 m out on each side.</summary>
    public static RoadNetwork Cross()
    {
        var net = new RoadNetwork();
        Assert.Null(NetworkEditor.AddRoad(net, Free(-200, 0), Free(200, 0), out _));
        Assert.Null(NetworkEditor.AddRoad(net, Free(0, -200), Free(0, 200), out _));
        return net;
    }

    public static void SetEnd(RoadNetwork net, int node, float generator, float sink, float limitMph = 35) =>
        Assert.Null(NetworkEditor.SetRoadEnd(net, node, new RoadEnd(generator, sink, Units.MphToMetersPerSecond(limitMph))));

    public static Simulation Run(RoadNetwork net, double seconds, Action<Simulation>? eachTick = null, TraitSettings? drivers = null)
    {
        var sim = new Simulation();
        sim.Reset(net);
        sim.Drivers = drivers ?? TraitSettings.Default;
        for (int i = 0; i < seconds / SimulationClock.StepSeconds; i++)
        {
            sim.Step();
            eachTick?.Invoke(sim);
        }
        return sim;
    }
}
