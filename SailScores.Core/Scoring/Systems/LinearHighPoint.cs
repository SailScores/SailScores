using System;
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

// Linear High Point: first scores 100, later places lose the configured step. The optional
// minimum-starter eligibility and VARC's small-fleet reduction apply to event-series mode.
// FIN+, CTS+, STR+ and SER+ score the points for a place behind the last of the boats counted.
public static class LinearHighPoint
{
    // The general system always scores events.
    public static ScoringRecipe Create(ScoringSystem system) => CreateEventSeries(system);

    // VARC's system can also reduce scores for small fleets, and score Boat of the Year from
    // division championships.
    public static ScoringRecipe Varc(ScoringSystem system) =>
        IsBoatOfTheYear(system) ? CreateBoatOfTheYear(system) : CreateEventSeries(system);

    public static bool IsLinear(ScoringCalculatorType? type) =>
        type is ScoringCalculatorType.LinearHighPoint or ScoringCalculatorType.VarcLinearHighPoint;

    // Only VARC Linear High Point reads "Normalize division championships for BOTY".
    public static bool IsBoatOfTheYear(ScoringSystem system) =>
        system?.CalculatorType == ScoringCalculatorType.VarcLinearHighPoint
        && system.EffectiveSettings?.NormalizeDivisionChampionships == true;

    // Only VARC Linear High Point reads "Reduce small-fleet scores": a point for each starter
    // below five (VARC NOR 10.1.6.2). General systems may still have the setting stored.
    public static int SmallFleetReduction(ScoringSystem system, int starters) =>
        system?.CalculatorType == ScoringCalculatorType.VarcLinearHighPoint
        && system.EffectiveSettings?.ReduceForSmallFleets == true
            ? Math.Max(0, 5 - starters)
            : 0;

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
