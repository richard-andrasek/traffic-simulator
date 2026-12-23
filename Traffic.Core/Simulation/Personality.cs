namespace Traffic.Core;

public enum Trait { Aggression, Inconsideration, RuleBreaking, Distraction, Intoxication,
                    Inexperience, Impatience, Indecision, Unfamiliarity, SlowReaction }

/// <summary>A driver's ten scores, 0 (perfect) to 100 (worst). Immutable.</summary>
public sealed class Traits
{
    readonly float[] scores;

    public Traits(IEnumerable<float> scores)
    {
        this.scores = [.. scores];
        if (this.scores.Length != Personality.All.Length)
            throw new ArgumentException($"A driver has {Personality.All.Length} scores.", nameof(scores));
    }

    public float this[Trait trait] => scores[(int)trait];
}

public readonly record struct TraitSetting(bool Enabled, float Weight);

/// <summary>The Driver… dialog's values, one per trait. Immutable: With returns a changed copy.</summary>
public sealed class TraitSettings
{
    readonly TraitSetting[] settings;

    public TraitSettings(IEnumerable<TraitSetting> settings)
    {
        this.settings = [.. settings];
        if (this.settings.Length != Personality.All.Length)
            throw new ArgumentException($"There are {Personality.All.Length} traits.", nameof(settings));
    }

    public TraitSetting this[Trait trait] => settings[(int)trait];

    public TraitSettings With(Trait trait, TraitSetting setting)
    {
        var copy = (TraitSetting[])settings.Clone();
        copy[(int)trait] = setting;
        return new(copy);
    }

    /// <summary>MILESTONE_5 section 4.2, in Trait order.</summary>
    public static readonly TraitSettings Default = new(new float[] { 30, 30, 25, 20, 3, 25, 30, 20, 10, 25 }.Select(w => new TraitSetting(true, w)));

    public static readonly TraitSettings Off = new(Personality.All.Select(_ => new TraitSetting(false, 0)));
}

/// <summary>One driver's numbers for this tick (MILESTONE_5 section 4.4). SI units, times in seconds; CornerSpeed
/// multiplies every turn, bend and uncontrolled-crossing speed cap.</summary>
public sealed record DriverParams(
    float SpeedFactor, float SpeedSwing, float TimeGap, float MinGap, float MaxAcceleration, float ComfortableBraking, float MaxBraking,
    float Politeness, float Threshold, float KeepRightBias, float PassRightShare, float SafeBraking, float UrgencyDistance,
    float SecondsBetweenChanges, float LaneChangeHold,
    float ReactionTime, float MissSignChance, float SameTimeSeconds, float Hesitation, float LetInChance, float Weave,
    float GapFactor, float GapError, float StopSpeed, float StopPause,
    float CornerSpeed, float DeadlockWait, float ClearMargin, float ChangeGap, float UrgentExtraBraking,
    float YellowBrake, float RedRunSeconds);

/// <summary>Drawing scores from the Driver… settings, and turning scores into driving parameters.</summary>
public static class Personality
{
    public static readonly Trait[] All = Enum.GetValues<Trait>();

    /// <summary>Either-or traits: the weight is the % of drivers who have it (MILESTONE_5 section 4.1).</summary>
    public static readonly Trait[] EitherOr = [Trait.Intoxication, Trait.Unfamiliarity];

    const float Concentration = 10;   // Beta's k: ±15 points at weight 50
    const float AffectedMean = 0.70f; // either-or traits: score of the drivers who have it

    public static Traits Roll(TraitSettings settings, Random random) => new(All.Select(trait =>
    {
        var (enabled, weight) = settings[trait];
        if (!enabled)
            return 0f;
        if (EitherOr.Contains(trait))
            return random.NextDouble() * 100 < weight ? 100 * Beta(random, AffectedMean) : 0f;
        return 100 * Beta(random, weight / 100);
    }));

    /// <summary>A draw from Beta with the given mean and the global concentration, as X / (X + Y) from two Gamma draws.</summary>
    public static float Beta(Random random, float mean)
    {
        if (mean <= 0 || mean >= 1)
            return Math.Clamp(mean, 0, 1);
        double x = Gamma(random, mean * Concentration), y = Gamma(random, (1 - mean) * Concentration);
        return x + y > 0 ? (float)(x / (x + y)) : mean;
    }

    /// <summary>Marsaglia–Tsang, with the U^(1/α) boost for α &lt; 1.</summary>
    static double Gamma(Random random, double alpha)
    {
        if (alpha < 1)
            return Gamma(random, alpha + 1) * Math.Pow(Uniform(random), 1 / alpha);
        double d = alpha - 1.0 / 3, c = 1 / Math.Sqrt(9 * d);
        while (true)
        {
            double x, v;
            do
            {
                x = Math.Sqrt(-2 * Math.Log(Uniform(random))) * Math.Cos(2 * Math.PI * random.NextDouble()); // Box–Muller
                v = 1 + c * x;
            } while (v <= 0);
            v = v * v * v;
            if (Math.Log(Uniform(random)) < x * x / 2 + d - d * v + d * Math.Log(v))
                return d * v;
        }
    }

    static double Uniform(Random random) => 1 - random.NextDouble(); // (0, 1]: safe to take the log of

    /// <summary>0–1: aggression raised by impatience while frustrated (section 4.6).</summary>
    public static float EffectiveAggression(Traits traits, float frustration) =>
        MathF.Min(1, traits[Trait.Aggression] / 100 + 0.5f * traits[Trait.Impatience] / 100 * frustration);

    /// <summary>The tables of MILESTONE_5 section 4.4, MILESTONE_6 section 4.6 and MILESTONE_6_B. Every value is a
    /// straight line in the scores (read as 0–1), kept within limits.</summary>
    public static DriverParams Params(Traits traits, CarSpecs car, float frustration)
    {
        float aggression = EffectiveAggression(traits, frustration);
        float inconsideration = traits[Trait.Inconsideration] / 100, rules = traits[Trait.RuleBreaking] / 100,
            distraction = traits[Trait.Distraction] / 100, intoxication = traits[Trait.Intoxication] / 100,
            inexperience = traits[Trait.Inexperience] / 100, indecision = traits[Trait.Indecision] / 100,
            slow = traits[Trait.SlowReaction] / 100, unfamiliar = traits[Trait.Unfamiliarity] / 100;
        float reaction = 0.7f + 1.3f * slow + 0.5f * distraction + 0.8f * intoxication;
        return new DriverParams(
            SpeedFactor: (1 + 0.15f * aggression + 0.25f * rules) * (1 - 0.15f * inexperience) * (1 - 0.1f * unfamiliar),
            SpeedSwing: 0.15f * intoxication,
            TimeGap: MathF.Max(0.6f, 1.8f - 0.9f * aggression - 0.3f * inconsideration),
            MinGap: 2.5f - 1.5f * aggression,
            MaxAcceleration: car.MaxAcceleration * (0.35f + 0.5f * aggression),
            ComfortableBraking: MathF.Max(1, car.MaxBraking * (0.2f + 0.3f * aggression + 0.15f * inexperience)),
            MaxBraking: car.MaxBraking,
            Politeness: 0.5f * (1 - inconsideration) + 0.1f * inexperience,
            Threshold: MathF.Max(0.05f, 0.3f - 0.25f * aggression),
            KeepRightBias: 0.4f - 0.2f * aggression - 0.2f * rules,
            PassRightShare: MathF.Max(0, 2 * (rules - 0.5f)),
            SafeBraking: Math.Clamp(3.5f + 3 * aggression + intoxication - 1.5f * inexperience - slow, 1, car.MaxBraking),
            UrgencyDistance: MathF.Max(100, 300 * (1 + 0.5f * inexperience - 0.5f * aggression - 0.4f * distraction - 0.3f * indecision) * (1 - 0.3f * unfamiliar)),
            SecondsBetweenChanges: 5 - 3 * aggression,
            LaneChangeHold: reaction + 1.5f * indecision,
            ReactionTime: reaction,
            MissSignChance: 0.4f * distraction + 0.3f * intoxication,
            SameTimeSeconds: 2 * (1 - inconsideration),
            Hesitation: reaction + 2 * indecision + unfamiliar,
            LetInChance: (1 - inconsideration) * (1 - 0.5f * aggression),
            Weave: Units.FeetToMeters(MathF.Min(4, 4 * intoxication + 0.8f * distraction + 0.4f * slow)),
            GapFactor: MathF.Max(0.6f, 1 - 0.4f * aggression + 0.3f * inexperience + 0.2f * slow),
            GapError: 0.4f * intoxication,
            StopSpeed: Units.MphToMetersPerSecond(MathF.Min(12, 0.5f + 3 * aggression + 3 * intoxication + 20 * MathF.Max(0, rules - 0.5f))),
            StopPause: MathF.Max(0.3f, reaction + 2 * indecision + inexperience - 0.5f * aggression),
            // MILESTONE_6_B (Richard, 2026-12-20): the default driver gets today's fixed values.
            CornerSpeed: MathF.Sqrt(Math.Clamp(0.8f + 0.6f * aggression + 0.3f * rules + 0.3f * intoxication - 0.2f * inexperience, 0.6f, 1.6f)),
            DeadlockWait: MathF.Max(1.5f, 8 - 6 * traits[Trait.Impatience] / 100 - 4 * aggression),
            ClearMargin: Math.Clamp(0.5f + 0.6f * inexperience + 0.3f * indecision - 0.5f * aggression - 0.3f * inconsideration, 0.1f, 1.25f),
            ChangeGap: Math.Clamp(1.35f + 0.6f * inexperience + 0.4f * indecision - 1.2f * aggression - 0.8f * inconsideration, 0.3f, 2),
            UrgentExtraBraking: 2 * (0.4f + aggression + inconsideration),
            // MILESTONE_7A section 4.4: brakes at most this hard for a yellow; runs reds at most this old.
            YellowBrake: Math.Clamp(3 * (1 - 0.3f * aggression - 0.4f * rules + 0.3f * inexperience + 0.2f * indecision), 1.5f, car.MaxBraking),
            RedRunSeconds: 4 * MathF.Max(0, rules - 0.5f));
    }

    public const float HighWordAt = 60, LowWordAt = 10; // MILESTONE_6_A: scores in between get no word (Richard, 2026-12-20)
    const int MostAdjectives = 3;

    /// <summary>Each trait's adjective for a high and a low score (null: none). Inexperience and unfamiliarity are nouns.</summary>
    static readonly (Trait Trait, string High, string? Low)[] Adjectives =
    [
        (Trait.Aggression, "angry", "calm"), (Trait.Inconsideration, "rude", "polite"), (Trait.RuleBreaking, "reckless", null),
        (Trait.Distraction, "texting", null), (Trait.Intoxication, "drunk", null), (Trait.Impatience, "impatient", "patient"),
        (Trait.Indecision, "hesitant", null), (Trait.SlowReaction, "sleepy", null),
    ];

    /// <summary>MILESTONE_6_A: the driver in a few words ("Drunk, patient teen"), or "-". Adjectives go most extreme
    /// first (furthest past their cut-off), at most three; a trait that is off says nothing.</summary>
    public static string Describe(Traits traits, TraitSettings settings)
    {
        float? Score(Trait trait) => settings[trait].Enabled ? traits[trait] : null;
        var adjectives = new List<(float Extremity, string Word)>();
        foreach (var (trait, high, low) in Adjectives)
        {
            if (Score(trait) is not float s)
                continue;
            if (s >= HighWordAt)
                adjectives.Add((s - HighWordAt, high));
            else if (low is not null && s <= LowWordAt)
                adjectives.Add((LowWordAt - s, low));
            else if (trait == Trait.Intoxication && s > LowWordAt)
                adjectives.Add((s - LowWordAt, "tipsy"));
        }
        bool teen = Score(Trait.Inexperience) >= HighWordAt, tourist = Score(Trait.Unfamiliarity) > LowWordAt;
        if (teen && tourist)
            adjectives.Add((traits[Trait.Unfamiliarity] - LowWordAt, "lost"));
        string list = string.Join(", ", adjectives.OrderByDescending(a => a.Extremity).Take(MostAdjectives).Select(a => a.Word));
        string? noun = teen ? "teen" : tourist ? "tourist" : null;
        string phrase = noun is null ? list : list == "" ? noun : $"{list} {noun}";
        return phrase == "" ? "-" : char.ToUpper(phrase[0]) + phrase[1..];
    }
}
