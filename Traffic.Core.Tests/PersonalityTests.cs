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
        Assert.Equal(1.4f * 0.85f * 0.9f, worst.SpeedFactor, 4);
        Assert.Equal((0.6f, 1f, 0f), (worst.TimeGap, worst.MinGap, worst.SameTimeSeconds));
        Assert.Equal(3.3f, worst.ReactionTime, 4);
        Assert.Equal(0.7f, worst.MissSignChance, 4);
        Assert.Equal((1f, 0f), (worst.PassRightShare, worst.LetInChance));
        Assert.Equal(Units.FeetToMeters(4), worst.Weave, 4);
        Assert.Equal(car.MaxAcceleration * 0.85f, worst.MaxAcceleration, 4);
        Assert.Equal(5, worst.SafeBraking, 4); // 3.5 + 3 + 1 − 1.5 − 1
    }

    [Fact]
    public void TheDefaultDriverKeepsTheOldFixedValues()
    {
        // MILESTONE_6_B: a driver at the default weights (sober, familiar) drives as everyone did before.
        var p = Personality.Params(new Traits(Personality.All.Select(t => Personality.EitherOr.Contains(t) ? 0 : TraitSettings.Default[t].Weight)), CarSpecs.Typical, 0);
        Assert.Equal(1, p.CornerSpeed, 0.02f);
        Assert.Equal(5, p.DeadlockWait, 0.3f);
        Assert.Equal(0.5f, p.ClearMargin, 0.05f);
        Assert.Equal(1, p.ChangeGap, 0.05f);
        Assert.Equal(2, p.UrgentExtraBraking, 0.05f);
        DriverParams worst = Personality.Params(AllAt(100), CarSpecs.Typical, 0);
        Assert.Equal((MathF.Sqrt(1.6f), 1.5f, 4.8f), (worst.CornerSpeed, worst.DeadlockWait, worst.UrgentExtraBraking));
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

    [Fact]
    public void JunctionColumnsAtTheEnds()
    {
        DriverParams perfect = Personality.Params(AllAt(0), CarSpecs.Typical, 0), worst = Personality.Params(AllAt(100), CarSpecs.Typical, 0);
        Assert.Equal((1f, 0f), (perfect.GapFactor, perfect.GapError));
        Assert.Equal(0.5f, Units.MetersPerSecondToMph(perfect.StopSpeed), 3);
        Assert.Equal(perfect.ReactionTime, perfect.StopPause, 3);
        Assert.Equal((1.1f, 0.4f), (worst.GapFactor, worst.GapError));
        Assert.Equal(12, Units.MetersPerSecondToMph(worst.StopSpeed), 3); // 0.5 + 3 + 3 + 10 = 16.5, capped
        var bold = Personality.Params(new Traits(Personality.All.Select(t => t == Trait.Aggression ? 100f : 0f)), CarSpecs.Typical, 0);
        Assert.Equal((0.6f, 0.3f), (bold.GapFactor, bold.StopPause));        // both at their floors
    }

    [Fact]
    public void YellowColumns()
    {
        DriverParams With(params (Trait Trait, float Score)[] scores) =>
            Personality.Params(new Traits(Personality.All.Select(t => scores.FirstOrDefault(s => s.Trait == t).Score)), CarSpecs.Typical, 0);
        Assert.Equal((3f, 0f), (With().YellowBrake, With().RedRunSeconds));
        Assert.InRange(Personality.Params(AllAt(100), CarSpecs.Typical, 0).YellowBrake, 1.5f, CarSpecs.Typical.MaxBraking);
        Assert.Equal(1.5f, With((Trait.Aggression, 100), (Trait.RuleBreaking, 100)).YellowBrake); // 0.9, at the floor
        Assert.Equal(0, With((Trait.RuleBreaking, 50)).RedRunSeconds);
        Assert.Equal(2, With((Trait.RuleBreaking, 100)).RedRunSeconds, 3);
    }

    [Fact]
    public void ADefaultDriverNeedsTheBaseGapAndStopsAtAboutOneAndAHalfMph()
    {
        Assert.Equal(1.0f, TestMaps.AverageDriver.GapFactor, 1);
        Assert.InRange(Units.MetersPerSecondToMph(TestMaps.AverageDriver.StopSpeed), 1.3f, 1.6f);
        Assert.InRange(TestMaps.AverageDriver.StopPause, 1.5f, 1.8f);
    }

    /// <summary>A driver with no word (scores 30, sober, familiar) except for the scores given.</summary>
    static Traits Driver(params (Trait Trait, float Score)[] scores)
    {
        var given = scores.ToDictionary(s => s.Trait, s => s.Score);
        return new(Personality.All.Select(t => given.GetValueOrDefault(t, Personality.EitherOr.Contains(t) ? 0f : 30f)));
    }

    static string Describe(params (Trait Trait, float Score)[] scores) => Personality.Describe(Driver(scores), TraitSettings.Default);

    [Fact]
    public void ExtremeScoresGetWords()
    {
        Assert.Equal("Drunk, patient teen", Describe((Trait.Intoxication, 86), (Trait.Inexperience, 71), (Trait.Impatience, 5)));
        Assert.Equal("Angry, texting", Describe((Trait.Aggression, 80), (Trait.Distraction, 70)));
        Assert.Equal("Polite", Describe((Trait.Inconsideration, 3)));
        Assert.Equal("Tourist", Describe((Trait.Unfamiliarity, 60)));
        Assert.Equal("Tipsy", Describe((Trait.Intoxication, 30)));
        Assert.Equal("-", Describe((Trait.Aggression, 11), (Trait.Distraction, 59), (Trait.Intoxication, 0), (Trait.Unfamiliarity, 0)));
    }

    [Fact]
    public void AtMostThreeAdjectivesMostExtremeFirstAndTeenBeatsTourist()
    {
        Assert.Equal("Reckless, angry, rude teen", Describe((Trait.RuleBreaking, 95), (Trait.Aggression, 90), (Trait.Inconsideration, 85),
            (Trait.Distraction, 61), (Trait.Inexperience, 70)));
        Assert.Equal("Lost teen", Describe((Trait.Inexperience, 70), (Trait.Unfamiliarity, 50)));
    }

    [Fact]
    public void ATraitThatIsOffSaysNothing() =>
        Assert.Equal("-", Personality.Describe(Driver((Trait.Aggression, 0)), TraitSettings.Default.With(Trait.Aggression, new(false, 30))));
}
