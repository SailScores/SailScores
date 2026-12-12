using System.Linq;
using SailScores.Core.Model;
using SailScores.Core.Scoring.Discards;
using SailScores.Core.Scoring.Formulas;
using SailScores.Core.Scoring.RacePoints;
using SailScores.Core.Scoring.RaceSets;
using SailScores.Core.Scoring.Tiebreaks;
using SailScores.Core.Scoring.Totals;

namespace SailScores.Core.Scoring.Systems;

// MYA Heat Management System 2022 (docs/ScoringSystems/Hms2022.md). Each MYA race is a
// RaceSet of heats, scored as one column of the series:
//   - Race 1 (heats scored separately): each heat by place (HMS 2.3); codes by their formulas,
//     the largest heat + 1 (2.4).
//   - Later races (run on): one order of finishing places from heat A down, promoted boats
//     scored in the highest heat they sailed (3.3); codes by their formulas, HEAT+, HEAT+ LOW
//     and EVT+ (3.4). WDN boats aren't scheduled to sail (1.3).
//   - Low point (1.4): places score their points; ties at the line share them (1.5(b)).
//   - Discards by the system's discard pattern (1.6: 1 after 4 races, 2 after 8, 3 after 16,
//     one more every 8), worst first; DNE isn't discardable.
//   - Redress averages leave out Race 1 (1.8(c)).
//   - Lowest total wins; ties by scores best first, then the last race backwards, discards
//     included and Race 1 left out (1.5(a), (c)). A tie that remains stands.
//   - No score cap: HMS sets every code's score.
// Race 1 is left out only when it was scored in more than one heat.
public static class Hms2022
{
    private static readonly FormulaSet HmsFormulas = FormulaSet.Standard.With(
        FormulaSet.Standard.All
            .Where(f => f.Step == FormulaStep.Average)
            .Select(f => (IScoreCodeFormula)new SeparateHeatsLeftOutFormula(f))
            .ToArray());

    public static ScoringRecipe Create(ScoringSystem system) => new()
    {
        Name = "HMS 2022",
        RaceSets = new RaceSetCombining { NotScheduledCodes = ["WDN"] },
        RacePoints = LowPointPlaces.AppendixA,
        Formulas = HmsFormulas,
        Adjustments = [],
        Discards = [new WorstScoresByPattern()],
        Total = new SumOfScores(),
        Eligibility = [],
        Ranking = Ranking.By(new LowestTotal(zeroTotalRanksLast: true))
            .Then(new HmsMostPlaces())
            .Then(new HmsLastRaceBackwards())
    };
}
