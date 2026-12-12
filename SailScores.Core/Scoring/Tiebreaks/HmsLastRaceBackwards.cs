using System.Linq;
using SailScores.Core.Scoring.RaceSets;

namespace SailScores.Core.Scoring.Tiebreaks;

// HMS 1.5(a), second part: the better score in the last race in which the boats weren't tied,
// so compare the last race, then the race before, and so on, discards included. Race 1, when
// scored in separate heats, is left out (1.5(c)). A tie that remains stands: the rules then
// toss a coin, which the scorer records by hand.
public sealed class HmsLastRaceBackwards : ITieBreak
{
    public int Compare(ScoringWorkspace workspace, SeriesCompetitorResults x, SeriesCompetitorResults y)
    {
        var races = x.CalculatedScores.Keys.ToList();
        foreach (var race in races
            .Where(r => !RaceSetColumn.IsLeftOut(r, races))
            .OrderByDescending(r => r.Date)
            .ThenByDescending(r => r.Order))
        {
            var xScore = x.CalculatedScores[race].ScoreValue ?? decimal.MaxValue;
            var yScore = y.CalculatedScores.TryGetValue(race, out var score)
                ? score.ScoreValue ?? decimal.MaxValue
                : decimal.MaxValue;
            if (xScore != yScore)
            {
                return xScore < yScore ? -1 : 1;
            }
        }
        return 0;
    }
}
