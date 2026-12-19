using Traffic.Core;

namespace Traffic.Core.Tests;

public class PersonalityTests
{
    const int Draws = 10_000;

    static TraitSettings Only(Trait trait, float weight) => TraitSettings.Off.With(trait, new(true, weight));

    static float[] Scores(TraitSettings settings, Trait trait)
    {
        var random = new Random(7);
        return [.. Enumerable.Range(0, Draws).Select(_ => Personality.Roll(settings, random)[trait])];
    }

    static Traits AllAt(float score) => new(Personality.All.Select(_ => score));

    [Fact]
    public void ADisabledTraitIsAlwaysZero() =>
        Assert.All(Scores(TraitSettings.Default.With(Trait.Aggression, new(false, 80)), Trait.Aggression), s => Assert.Equal(0, s));

    [Theory]
    [InlineData(0)]
    [InlineData(100)]
    public void WeightsAtTheEndsGiveEveryoneThatScore(float weight) =>
        Assert.All(Scores(Only(Trait.Distraction, weight), Trait.Distraction), s => Assert.Equal(weight, s));

    [Theory]
    [InlineData(3)]
    [InlineData(20)]
    [InlineData(50)]
    [InlineData(90)]
    public void ScoresAverageTheWeight(float weight)
    {
        var scores = Scores(Only(Trait.Aggression, weight), Trait.Aggression);
        Assert.All(scores, s => Assert.InRange(s, 0, 100));
        Assert.InRange(scores.Average(), weight - 1, weight + 1);
        if (weight == 50)
        {
            double sd = Math.Sqrt(scores.Average(s => (s - 50.0) * (s - 50.0)));
            Assert.InRange(sd, 14, 16);
        }
    }

    [Theory]
    [InlineData(Trait.Intoxication, 3, 0.5)]
    [InlineData(Trait.Unfamiliarity, 10, 1)]
    public void EitherOrTraitsAffectTheWeightsShareOfDrivers(Trait trait, float weight, float tolerance)
    {
        var scores = Scores(Only(trait, weight), trait);
        var affected = scores.Where(s => s > 0).ToList();
        Assert.InRange(100.0 * affected.Count / Draws, weight - tolerance, weight + tolerance);
        Assert.InRange(affected.Average(), 68, 72);
    }

    [Fact]
    public void TheTableGivesItsEndValues()
    {
        CarSpecs car = CarSpecs.Typical;
        DriverParams best = Personality.Params(AllAt(0), car, 0), worst = Personality.Params(AllAt(100), car, 0);
        Assert.Equal((1f, 1.8f, 2.5f, 0.7f, 0.5f, 2f), (best.SpeedFactor, best.TimeGap, best.MinGap, best.ReactionTime, best.Politeness, best.SameTimeSeconds));
        Assert.Equal((0, 0, 0), (best.MissSignChance, best.PassRightShare, best.Weave));
        Assert.Equal(1, best.LetInChance);
        Assert.Equal(1.4f * 0.85f, worst.SpeedFactor, 4);
        Assert.Equal((0.6f, 1f, 0f), (worst.TimeGap, worst.MinGap, worst.SameTimeSeconds));
        Assert.Equal(3.3f, worst.ReactionTime, 4);
        Assert.Equal(0.7f, worst.MissSignChance, 4);
        Assert.Equal((1f, 0f), (worst.PassRightShare, worst.LetInChance));
        Assert.Equal(Units.FeetToMeters(4), worst.Weave, 4);
        Assert.Equal(car.MaxAcceleration * 0.85f, worst.MaxAcceleration, 4);
        Assert.Equal(5, worst.SafeBraking, 4); // 3.5 + 3 + 1 − 1.5 − 1
    }

    [Fact]
    public void ImpatienceRaisesAggressionOnlyWhenFrustrated()
    {
        var calm = new Traits(Personality.All.Select(t => t == Trait.Aggression ? 20f : 0f));
        var impatient = new Traits(Personality.All.Select(t => t == Trait.Aggression ? 20f : t == Trait.Impatience ? 80f : 0f));
        Assert.Equal(0.2f, Personality.EffectiveAggression(calm, 1));
        Assert.Equal(0.2f, Personality.EffectiveAggression(impatient, 0));
        Assert.Equal(0.6f, Personality.EffectiveAggression(impatient, 1), 4);
        Assert.True(Personality.Params(impatient, CarSpecs.Typical, 1).TimeGap < Personality.Params(impatient, CarSpecs.Typical, 0).TimeGap);
    }

    [Fact]
    public void SpecsStayInTheirRanges()
    {
        var random = new Random(3);
        for (int i = 0; i < Draws; i++)
        {
            CarSpecs c = CarSpecs.Roll(random);
            Assert.InRange(Units.MetersToFeet(c.Length), 13, 17);
            Assert.InRange(Units.MetersToFeet(c.Width), 5.5f, 6.5f);
            Assert.InRange(c.ZeroToSixtySeconds, 4.99f, 14.01f);
            Assert.InRange(Units.MetersToFeet(c.StoppingDistanceFromSixty), 119.9f, 200.1f);
            Assert.InRange(Units.MetersPerSecondToMph(c.TopSpeed), 94.9f, 155.1f);
        }
    }
}
