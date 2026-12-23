using System.Linq;

namespace SailScores.Core.Scoring.Discards;

// Linear High Point: races with fewer than MinimumStarters are ineligible and their scores
// are excluded from best-X selection and tiebreaks.
public sealed class RacesNeedMinimumStarters : IDiscardRule
{
    public void Apply(ScoringWorkspace workspace, SeriesResults results, SeriesCompetitorResults competitor)
    {
        var minimum = workspace.System.EffectiveSettings?.MinimumStarters;
        foreach (var race in results.SailedRaces)
        {
            var eligible = minimum == null
                || workspace.RaceScoresForCounts(race, results).Count(workspace.Host.CountsAsStarted) >= minimum.Value;
            if (eligible)
            {
                workspace.RacesNotCounted.Remove(race);
            }
            else
            {
                workspace.RacesNotCounted.Add(race);
                competitor.CalculatedScores[race].Discard = true;
            }
        }
    }
}
