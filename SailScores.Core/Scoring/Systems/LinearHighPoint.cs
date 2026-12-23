using SailScores.Api.Enumerations;
using SailScores.Core.Model;
using SailScores.Core.Scoring.Adjustments;
using SailScores.Core.Scoring.Discards;
using SailScores.Core.Scoring.Formulas;
using SailScores.Core.Scoring.Glossary;
using SailScores.Core.Scoring.RacePoints;
using SailScores.Core.Scoring.Tiebreaks;
using SailScores.Core.Scoring.Totals;

namespace SailScores.Core.Scoring.Systems;

// Linear High Point: first scores 100, later places lose the configured step. Optional
// small-fleet reductions and minimum-starter eligibility apply to event-series mode.
// FIN+, CTS+, STR+ and SER+ score the points for a place behind the last of the boats counted.
public static class LinearHighPoint
{
    // The general system always scores events.
    public static ScoringRecipe Create(ScoringSystem system) => CreateEventSeries(system);

    // VARC's system can also score Boat of the Year from division championships.
    public static ScoringRecipe Varc(ScoringSystem system) =>
        IsBoatOfTheYear(system) ? CreateBoatOfTheYear(system) : CreateEventSeries(system);

    public static bool IsLinear(ScoringCalculatorType? type) =>
        type is ScoringCalculatorType.LinearHighPoint or ScoringCalculatorType.VarcLinearHighPoint;

    // Only VARC Linear High Point reads "Normalize division championships for BOTY".
    public static bool IsBoatOfTheYear(ScoringSystem system) =>
        system?.CalculatorType == ScoringCalculatorType.VarcLinearHighPoint
        && system.EffectiveSettings?.NormalizeDivisionChampionships == true;

    private static FormulaSet FormulasFor(ScoringSystem system) =>
        FormulaSet.LinearHighPoint(system?.EffectiveSettings?.LinearPointStep ?? 1);

    private static ScoringRecipe CreateEventSeries(ScoringSystem system) => new()
    {
        Name = "Linear High Point",
        RacePoints = new LinearHighPointPoints(),
        Formulas = FormulasFor(system),
        FixedDefaultScore = 0m,
        Adjustments = [new LinearHighPointAdjustments()],
        Discards = [new RacesNeedMinimumStarters(), new KeepBestScores()],
        Total = new LinearHighPointTotals(),
        Eligibility = [],
        Ranking = Ranking.By(new HighestTotal())
            .Then(new CountedFinishPlaces())
            .Then(new LatestHeadToHeadCountedRace()),
        Glossary = new TopXGlossary()
    };

    private static ScoringRecipe CreateBoatOfTheYear(ScoringSystem system) => new()
    {
        Name = "Linear High Point BOTY",
        RacePoints = new LinearHighPointPoints(),
        Formulas = FormulasFor(system),
        FixedDefaultScore = 0m,
        Adjustments = [],
        Discards = [],
        Total = new LinearBoatOfYearTotal(),
        Eligibility = [],
        Ranking = Ranking.By(new HighestTotal()).Then(new LinearBoatOfYearTieBreak()),
        Glossary = new TopXGlossary()
    };
}
