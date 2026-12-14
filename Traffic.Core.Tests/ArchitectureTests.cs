using Traffic.Core;

namespace Traffic.Core.Tests;

public class ArchitectureTests
{
    [Fact]
    public void CoreDoesNotReferenceGodot() =>
        Assert.DoesNotContain(
            typeof(Simulation).Assembly.GetReferencedAssemblies(),
            name => name.Name!.StartsWith("Godot", StringComparison.OrdinalIgnoreCase));
}
