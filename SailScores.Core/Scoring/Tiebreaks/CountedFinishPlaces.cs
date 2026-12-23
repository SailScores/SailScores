using System.Collections.Generic;
using System.Linq;
using SailScores.Core.Model;
using SailScores.Core.Scoring.Formulas;

namespace SailScores.Core.Scoring.Tiebreaks;

// A8.1 for Linear High Point: compare counted finishes by number of firsts, then seconds,
// and so on. More finishes at the first differing place rank ahead.
public sealed class CountedFinishPlaces : ITieBreak
{
    public int Compare(ScoringWorkspace workspace, SeriesCompetitorResults x, SeriesCompetitorResults y)
    {
        var xPlaces = Places(workspace, x).ToList();
        var yPlaces = Places(workspace, y).ToList();
        var places = xPlaces.Concat(yPlaces).Distinct().OrderBy(place => place);

        foreach (var place in places)
        {
            var xCount = xPlaces.Count(p => p == place);
            var yCount = yPlaces.Count(p => p == place);
            if (xCount != yCount)
            {
                return yCount.CompareTo(xCount);
            }
        }
        return 0;
    }

    private static IEnumerable<int> Places(ScoringWorkspace workspace, SeriesCompetitorResults results) =>
        results.CalculatedScores
            .Where(s => !s.Value.Discard && !workspace.RacesNotCounted.Contains(s.Key)
                && s.Value.RawScore.Place.HasValue && !workspace.Host.AdjustsOtherScores(s.Value.RawScore))
            .Select(s => EffectivePlace(workspace, s.Value.RawScore));

    private static int EffectivePlace(ScoringWorkspace workspace, Score score)
    {
        var raceScores = workspace.ScoresIn(score.Race);
        var current = score;
        while (current.Place.HasValue && TieFormula.IsTie(workspace.Host.GetScoreCode(current)))
        {
            var ahead = raceScores
                .Where(s => s.Place < current.Place && !workspace.Host.AdjustsOtherScores(s))
                .OrderByDescending(s => s.Place)
                .FirstOrDefault();
            if (ahead == null)
            {
                break;
            }
            current = ahead;
        }
        return current.Place ?? 0;
    }
}
