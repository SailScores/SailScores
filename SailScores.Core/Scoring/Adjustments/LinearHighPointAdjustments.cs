using System;
using System.Linq;
using SailScores.Core.Model;
using SailScores.Core.Scoring.Formulas;
using SailScores.Core.Scoring.Systems;

namespace SailScores.Core.Scoring.Adjustments;

// Applies Linear High Point's minimum score, and VARC's small-fleet reduction, after code formulas.
// FIX scores are not reduced; the minimum applies to all results except DNC/DNS.
public sealed class LinearHighPointAdjustments : IScoreAdjustment
{
    public void Apply(ScoringWorkspace workspace, SeriesResults results, SeriesCompetitorResults competitor)
    {
        var settings = workspace.System.EffectiveSettings;
        foreach (var race in results.SailedRaces)
        {
            var score = competitor.CalculatedScores[race];
            if (score.IsPresetScore)
            {
                continue;
            }

            var scoreCode = workspace.Host.GetScoreCode(score.RawScore);
            if (IsNoStartScore(scoreCode))
            {
                score.ScoreValue = workspace.Host.FixedOrManualValue(score, scoreCode) ?? 0m;
                continue;
            }

            if (score.ScoreValue == null)
            {
                continue;
            }

            var isFixed = scoreCode?.Formula?.Equals(
                FixedFormula.FormulaName, StringComparison.OrdinalIgnoreCase) == true;
            if (!isFixed)
            {
                var starters = workspace.RaceScoresForCounts(race, results)
                    .Count(workspace.Host.CountsAsStarted);
                score.ScoreValue -= LinearHighPoint.SmallFleetReduction(workspace.System, starters);
            }

            if (settings?.MinimumScore is int minimum)
            {
                score.ScoreValue = Math.Max(score.ScoreValue.Value, minimum);
            }
        }
    }

    private static bool IsNoStartScore(ScoreCode scoreCode) =>
        scoreCode?.Name?.Equals("DNC", StringComparison.OrdinalIgnoreCase) == true
        || scoreCode?.Name?.Equals("DNS", StringComparison.OrdinalIgnoreCase) == true;
}
