# Milestone 6A: Personality in words

**Status: built 2026-12-20 (all assumptions confirmed by Richard).** Asked for on 2026-12-20, after a "drunk teen" in Car Properties was only visible as two numbers (Intoxication 86, Inexperience 71).

## 1. Goal
Car Properties says who is driving in a few words, such as **"Drunk teen"** or **"Angry, texting"**, on its own line just under **CAR**. A driver at neither extreme on any trait gets **"-"**.

## 2. The words
Scores run 0 (perfect) to 100 (worst). A trait gives a word only at an extreme: **high** at 60 or more, **low** at 10 or less (Richard, 2026-12-20). Scores from 11 to 59 get no word, except Tipsy below. Only some traits have a low word: for the others, a low score is just normal.

| Trait | High (60+) | Low (10 or less) | Kind |
|---|---|---|---|
| Aggression | Angry | Calm | adjective |
| Inconsideration | Rude | Polite | adjective |
| Rule breaking | Reckless | — | adjective |
| Distraction | Texting | — | adjective |
| Intoxication | Drunk (Tipsy below 60, any score above 10) | — | adjective |
| Inexperience | **teen** | — | noun |
| Impatience | Impatient | Patient | adjective |
| Indecision | Hesitant | — | adjective |
| Unfamiliarity | **tourist** (any score above 10) | — | noun |
| Slow reaction | Sleepy | — | adjective |

Intoxication and unfamiliarity are either-or traits (a driver has them or doesn't), so they get a word whenever they are above 10.

## 3. Building the phrase
- Adjectives first, most extreme first (furthest from 50), joined with commas; then a noun if the driver has one.
- The noun is **teen** or **tourist** if the driver has one (teen wins if both, and "tourist" turns into the adjective "lost"). Otherwise there is no noun: just the adjectives (Richard, 2026-12-20).
- At most **3** adjectives, so the line stays short. The full scores are still in the DRIVER section below.
- First letter capitalised. No words at all gives **"-"**.

Examples:
- Intoxication 86, Inexperience 71, Impatience 5 → **"Drunk, patient teen"**
- Aggression 80, Distraction 70 → **"Angry, texting"**
- Inconsideration 3 → **"Polite"**
- Unfamiliarity 60 → **"Tourist"**
- All scores between 11 and 59, intoxication and unfamiliarity 0 → **"-"**

## 4. How often (default Driver… settings)
Words stand out because most drivers have none. At the defaults:
- A high word turns up on about 1 driver in 40 for a trait set to 30, 1 in 100 for 25 and 1 in 250 for 20. About 11% of drivers have at least one.
- A low word (Calm, Polite, Patient; all set to 30) turns up on about 1 driver in 20 each. About 15% of drivers have at least one.
- Intoxicated drivers (3%) and tourists (10%) always get their word. About 1 drinker in 4 scores under 60 and is Tipsy.
- About two thirds of drivers show "-".
- Raising a slider in Driver… makes its word common: at 50, about 1 driver in 4 gets it.

## 5. Code
- **Core**: `Personality.Describe(Traits traits)` returns the phrase. The words and the two thresholds live next to it, as named values (they will be tuned).
- **Godot**: `LeftToolbar` adds one label after "CAR" in Car Properties, filled from `Personality.Describe(car.Traits)`.
- A disabled trait (off in Driver…) gives no word; its score is already 0.
- **Tests** (`PersonalityTests`): the examples in section 3, the "-" case, the three-adjective cap and teen-before-tourist.

## 6. Not in this milestone
- Any change to how traits affect driving (that is Milestone 6B).
- Showing the phrase anywhere other than Car Properties (on the map, in a tooltip).
- Fixing the Car Properties panel running off the bottom of the screen (asked separately).

## 7. Assumptions (all confirmed, 2026-12-20)
1. ~~Thresholds~~ Decided (Richard, 2026-12-20): 60 or more for a high word, 10 or less for a low word, nothing from 11 to 59. Tipsy is any intoxication above 10 and below 60 (Richard changed it from 5 in section 2).
2. Low words only for Calm, Polite and Patient.
3. The words in section 2, especially Reckless, Hesitant, Sleepy, Tipsy, Lost and Tourist.
4. At most 3 adjectives, most extreme first.
5. ~~Nouns~~ Decided (Richard, 2026-12-20): teen and tourist are the only nouns; adjectives stand alone otherwise ("Polite", not "Polite driver").
6. The phrase goes on its own line straight under "CAR", above Size.

## 8. As built (2026-12-20)

Built as planned, with these differences. 166 Core tests pass (163 before), no build warnings; checked in the running game (a "Polite" driver shows the word under CAR).
- **"Most extreme first"** is measured past each word's own cut-off (60 for high words, 10 for low words, Tipsy and Lost), not from 50. Measured from 50, "Patient" (5) would come before "Drunk" (86), and section 3's example says "Drunk, patient teen".
- **A trait that is off says nothing**, so `Describe` takes the Driver… settings too: `Personality.Describe(traits, settings)`. A disabled trait scores 0, which would otherwise read as Calm, Polite or Patient. (Section 5 said its score of 0 was enough.)
- The phrase is the first line of the existing Size / 0–60 label rather than a label of its own. It looks the same.
- Tests: `ExtremeScoresGetWords` (section 3's examples, Tipsy and "-"), `AtMostThreeAdjectivesMostExtremeFirstAndTeenBeatsTourist`, `ATraitThatIsOffSaysNothing`.
- Car Properties is one line taller, so it runs off the bottom of a short window a line sooner (that fix is still separate).
