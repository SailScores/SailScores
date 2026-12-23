using SailScores.Core.Scoring.Totals;

namespace SailScores.Core.Scoring.Tiebreaks;

// BOTY ties: more eligible events sailed, then the best counted event score.
public sealed class LinearBoatOfYearTieBreak : ITieBreak
{
    public int Compare(ScoringWorkspace workspace, SeriesCompetitorResults x, SeriesCompetitorResults y)
    {
        var participation = Value(y, LinearBoatOfYearTotal.ParticipationKey)
            .CompareTo(Value(x, LinearBoatOfYearTotal.ParticipationKey));
        return participation != 0
            ? participation
            : Value(y, LinearBoatOfYearTotal.PeakScoreKey).CompareTo(Value(x, LinearBoatOfYearTotal.PeakScoreKey));
    }

    private static decimal Value(SeriesCompetitorResults result, string key) =>
        result.ColumnValues.TryGetValue(key, out var value) ? value.Value ?? 0m : 0m;
}
