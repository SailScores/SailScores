using System.Collections.Generic;
using System.Linq;
using SailScores.Core.Model;

namespace SailScores.Core.Scoring.Totals;

// Linear High Point totals the scores that count, highest total first. BOTY metadata is
// retained on the competitor result for flattening without changing the series total.
public sealed class LinearHighPointTotals : ITotalRule
{
    public const string ParticipationCountKey = "linearParticipationCount";
    public const string PeakScoreKey = "linearPeakScore";

    public void Apply(ScoringWorkspace workspace, SeriesResults results, IEnumerable<Score> scores)
    {
        results.IsPercentSystem = true;
        results.LowerScoreWins = false;

        var pointsPossible = results.Results.Values
            .SelectMany(compResults => compResults.CalculatedScores)
            .Where(score => !workspace.RacesNotCounted.Contains(score.Key)
                && score.Value.PerfectScoreValue.HasValue)
            .GroupBy(score => score.Key)
            .Select(raceScores => raceScores.Max(score => score.Value.PerfectScoreValue.Value))
            .OrderByDescending(score => score)
            .Take(workspace.System.EffectiveSettings?.ScoresToCount ?? int.MaxValue)
            .Sum();

        foreach (var compResults in results.Results.Values)
        {
            var eligibleScores = compResults.CalculatedScores
                .Where(s => !workspace.RacesNotCounted.Contains(s.Key))
                .ToList();
            var countedScores = eligibleScores.Where(s => !s.Value.Discard).ToList();
            var total = countedScores.Sum(s => s.Value.ScoreValue ?? 0m);
            var participated = eligibleScores.Count(s =>
                workspace.Host.CountsAsStarted(s.Value.RawScore)
                || workspace.Host.CountsAsParticipation(s.Value.RawScore));
            var peak = countedScores
                .Select(s => s.Value.ScoreValue ?? 0m)
                .DefaultIfEmpty(0m)
                .Max();

            compResults.TotalScore = total;
            compResults.TotalScoreIncludingDiscards = compResults.CalculatedScores.Values
                .Sum(s => s.ScoreValue ?? 0m);
            compResults.PointsEarned = total;
            compResults.PointsPossible = pointsPossible;
            compResults.ColumnValues[ParticipationCountKey] = new ScoringColumnValue { Value = participated };
            compResults.ColumnValues[PeakScoreKey] = new ScoringColumnValue { Value = peak };
        }

        results.NumberOfDiscards = results.Results.Values
            .Select(r => r.CalculatedScores.Values.Count(s => s.Discard))
            .DefaultIfEmpty(0)
            .Max();
    }
}
