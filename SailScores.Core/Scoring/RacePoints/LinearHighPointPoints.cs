using System.Collections.Generic;
using System.Linq;
using SailScores.Core.Model;
using SailScores.Core.Scoring.Formulas;

namespace SailScores.Core.Scoring.RacePoints;

// First scores 100; each finish place loses the configured number of points. Tied places
// share the average of their provisional points (the points for each occupied place).
public sealed class LinearHighPointPoints : IRacePointsRule
{
    public decimal? Score(ScoringWorkspace workspace, IEnumerable<Score> allScores, Score score)
    {
        if (!score.Place.HasValue || workspace.Host.AdjustsOtherScores(score))
        {
            return null;
        }

        var raceScores = RaceScoresFor(workspace, allScores, score).ToList();
        var place = TiedPlace(workspace.Host, raceScores, score);
        if (!place.HasValue)
        {
            return null;
        }

        var finishingScores = raceScores.Where(s => !workspace.Host.AdjustsOtherScores(s)).ToList();
        var placeInRace = workspace.UseOriginalPlace
            ? place.Value
            : 1 + finishingScores.Count(s => TiedPlace(workspace.Host, raceScores, s) < place);
        var tiedCount = finishingScores.Count(s => TiedPlace(workspace.Host, raceScores, s) == place);
        var averagePlace = placeInRace + (tiedCount - 1) / 2m;
        var step = workspace.System.EffectiveSettings?.LinearPointStep ?? 1;
        return 100m - ((averagePlace - 1m) * step);
    }

    public decimal? PerfectScore(ScoringWorkspace workspace, IEnumerable<Score> allScores, Score score)
    {
        var starters = RaceScoresFor(workspace, allScores, score).Count(workspace.Host.CountsAsStarted);
        var reduction = workspace.System.EffectiveSettings?.ReduceForSmallFleets == true
            ? System.Math.Max(0, 5 - starters)
            : 0;
        return 100m - reduction;
    }

    private static IEnumerable<Score> RaceScoresFor(
        ScoringWorkspace workspace,
        IEnumerable<Score> allScores,
        Score score) =>
        workspace.UseOriginalPlace && score.Place.HasValue && string.IsNullOrEmpty(score.Code)
            ? workspace.ScoresIn(score.Race)
            : allScores.Where(s => s.Race == score.Race);

    private static int? TiedPlace(IScoringHost host, IList<Score> raceScores, Score score)
    {
        var current = score;
        while (current.Place.HasValue && TieFormula.IsTie(host.GetScoreCode(current)))
        {
            var ahead = raceScores
                .Where(s => s.Place < current.Place && !host.AdjustsOtherScores(s))
                .OrderByDescending(s => s.Place)
                .FirstOrDefault();
            if (ahead == null)
            {
                break;
            }
            current = ahead;
        }
        return current.Place;
    }
}
