using System.Linq;

namespace SailScores.Core.Scoring.Tiebreaks;

// A8.2 for Linear High Point: after A8.1, compare the latest event counted by both boats,
// then earlier shared counted events. Discards and ineligible races are skipped.
public sealed class LatestHeadToHeadCountedRace : ITieBreak
{
    public int Compare(ScoringWorkspace workspace, SeriesCompetitorResults x, SeriesCompetitorResults y)
    {
        var commonRaces = x.CalculatedScores.Keys
            .Where(r => y.CalculatedScores.ContainsKey(r)
                && !workspace.RacesNotCounted.Contains(r)
                && !x.CalculatedScores[r].Discard
                && !y.CalculatedScores[r].Discard)
            .OrderByDescending(r => r.Date)
            .ThenByDescending(r => r.Order);

        foreach (var race in commonRaces)
        {
            var xScore = x.CalculatedScores[race].ScoreValue ?? 0m;
            var yScore = y.CalculatedScores[race].ScoreValue ?? 0m;
            if (xScore != yScore)
            {
                return yScore.CompareTo(xScore);
            }
        }
        return 0;
    }
}
