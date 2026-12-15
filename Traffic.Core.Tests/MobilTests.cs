using Traffic.Core;

namespace Traffic.Core.Tests;

public class MobilTests
{
    static readonly (float, float) Nobody = (0, 0);

    [Fact]
    public void PassesASlowCarOnTheLeft() =>
        Assert.True(Mobil.ShouldChange((-1.5f, 0.8f), Nobody, Nobody, 0, 0, toRight: false));

    [Fact]
    public void NeverCutsInFrontOfACarThatWouldHaveToBrakeHard() =>
        Assert.False(Mobil.ShouldChange((-1.5f, 1.5f), (0, -4.5f), Nobody, 0, 0, toRight: false));

    [Fact]
    public void KeepsRightWhenNothingIsGained() =>
        Assert.True(Mobil.ShouldChange((0.5f, 0.5f), Nobody, Nobody, 0, 0, toRight: true));

    [Fact]
    public void DoesNotMoveLeftForNothing() =>
        Assert.False(Mobil.ShouldChange((0.5f, 0.5f), Nobody, Nobody, 0, 0, toRight: false));

    [Fact]
    public void DoesNotPassOnTheRight() =>
        Assert.False(Mobil.ShouldChange((-1.5f, 1.5f), (0, -0.5f), (0, -1f), 0, 0, toRight: true));

    [Fact]
    public void UrgencyOverridesASmallLossAndAcceptsSmallerGaps()
    {
        Assert.True(Mobil.ShouldChange((0.5f, -1f), (0, -2f), Nobody, 1, 0, toRight: false));
        Assert.False(Mobil.ShouldChange((0.5f, -1f), (0, -2f), Nobody, 0, 0, toRight: false));
        Assert.True(Mobil.ShouldChange((-3f, 0f), (0, -5f), Nobody, 1, 0, toRight: false));   // a gap needing 5 m/s² braking behind
        Assert.False(Mobil.ShouldChange((-3f, 0f), (0, -5f), Nobody, 0, 0, toRight: false));
    }
}
