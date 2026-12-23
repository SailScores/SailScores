using SailScores.Core.Model;
using SailScores.Core.Scoring.Adjustments;
using SailScores.Core.Scoring.Discards;
using SailScores.Core.Scoring.Formulas;
using SailScores.Core.Scoring.Glossary;
using SailScores.Core.Scoring.RacePoints;
using SailScores.Core.Scoring.Tiebreaks;
using SailScores.Core.Scoring.Totals;

namespace SailScores.Core.Scoring.Systems;

// Top X high point, and VARC 2026 built on it.
public static class TopX
{
    // Top X High Point.
    //   - First scores 100, second 99..., less one per starter short of five.
    //   - Codes that came to the start score by their formula: PLC% takes a percentage of the
    //     boats at the start off the points, CTS+ 1 is one place behind those boats. Codes that
    //     didn't score their fixed value or 0, and missing results score 0.
    //   - The total is the boat's best ScoresToCount scores; the others show as discards.
    //   - High total wins; ties go to more races sailed, then A8.1, then A8.2.
    public static ScoringRecipe Create(ScoringSystem system) => new()
    {
        Name = "Top X High Point",
        RacePoints = new TopXPoints(),
        Formulas = FormulaSet.TopX,
        FixedDefaultScore = 0m,
        Adjustments = [new RaiseToDefaultScore(), new NotAtStartScoresFixedOrZero()],
        Discards = [new KeepBestScores()],
        Total = new HighPointSum(),
        Eligibility = [],
        Ranking = Rankings.HighPoint,
        Glossary = new TopXGlossary()
    };

    // VARC 2026 and VARC 2026 Shorthanded: Top X race scores (DNC 0), but the total is each
    // boat's best ScoresToCount scores; the others show as discards and are left out of A8.1.
    //   - Boats racing are every boat with a score but DNC, so a DNS counts. Coded results
    //     score one behind them, except RDG (MAN) with points entered; tied boats score the
    //     better place.
    // VARC 2026 also registers MinimumCompetitors (a race with fewer boats that came to the
    // start doesn't count: its scores are discards and A8.2 skips it) and TiesStandAfterA81.
    //   - High total wins; ties go to A8.1 over the scores that count, then (unless ties
    //     stand after A8.1) A8.2 skipping races that didn't count.
    public static ScoringRecipe Varc2026(ScoringSystem system)
    {
        var ranking = Ranking.By(new HighestTotal()).Then(new CountedScoresBestFirst());
        var tiesStandAfterA81 = system?.EffectiveSettings?.TiesStandAfterA81 ?? false;
        return new()
        {
            Name = "VARC 2026",
            RacePoints = new VarcEventPoints(),
            Formulas = FormulaSet.HighPoint,
            CodedResults = new CodedResultsOneBehindLast(
                TopXPoints.ForPlace, VarcEventPoints.IsRacing, keepManualPoints: true),
            FixedDefaultScore = 0m,
            Adjustments = [new RaiseToDefaultScore(), new NotAtStartScoresFixedOrZero()],
            Discards = [new RacesNeedBoatsAtStart(), new KeepBestScores()],
            Total = new HighPointSum(),
            Eligibility = [],
            Ranking = tiesStandAfterA81 ? ranking : ranking.Then(new LastRaceSkippingUncounted()),
            Glossary = new TopXGlossary(fixedAtZeroIsOneBehindLast: true)
        };
    }
}
