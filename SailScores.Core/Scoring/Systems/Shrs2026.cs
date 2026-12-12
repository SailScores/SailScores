using SailScores.Api.Enumerations;
using SailScores.Core.Model;
using SailScores.Core.Scoring.Discards;
using SailScores.Core.Scoring.RacePoints;
using SailScores.Core.Scoring.RaceSets;
using SailScores.Core.Scoring.Tiebreaks;
using SailScores.Core.Scoring.Totals;

namespace SailScores.Core.Scoring.Systems;

// Simple Heat Racing System 2026-1 (docs/ScoringSystems/Shrs2026.md). ShrsCalculator scores each
// stage with this recipe, then combines them:
//   - Each SHRS race is a RaceSet whose heats are scored separately, every race (5.1): places
//     score their points; codes by their formulas, HEAT+ 1 the largest heat + 1 (5.2).
//   - Discards by the system's discard pattern (5.4: 1 after 4 races, 2 after 8, one more every
//     8), applied to the Qualifying Series and to each finals fleet on its own.
//   - Redress averages within the stage being scored (5.6).
// The stage ranking here isn't the event's: ShrsCalculator ranks the event (5.5, 5.7).
public static class Shrs2026
{
    public const string QualifyingKey = "shrsQualifying";
    public const string FinalKey = "shrsFinal";

    // Shown once a finals race has results.
    public static readonly ScoringColumnDescriptor QualifyingColumn = new(
        QualifyingKey,
        "Qualifying",
        "Series score in the Qualifying Series, after its discards (SHRS 5.4).",
        ScoringColumnFormat.Decimal,
        ColumnVisibility.Always,
        onlyWhenAnyValue: true);

    public static readonly ScoringColumnDescriptor FinalColumn = new(
        FinalKey,
        "Final",
        "Series score in the Final Series, in the boat's finals fleet, after its discards (SHRS 5.4).",
        ScoringColumnFormat.Decimal,
        ColumnVisibility.Always,
        onlyWhenAnyValue: true);

    public static ScoringRecipe Create(ScoringSystem system) => new()
    {
        Name = "SHRS 2026",
        RaceSets = new RaceSetCombining(),
        RacePoints = LowPointPlaces.AppendixA,
        Adjustments = [],
        Discards = [new WorstScoresByPattern()],
        Total = new SumOfScores(),
        Eligibility = [],
        Ranking = Ranking.By(new LowestTotal(zeroTotalRanksLast: true))
            .Then(new AppendixA81LowPoint())
            .Then(AppendixA82.LowPoint)
    };
}
