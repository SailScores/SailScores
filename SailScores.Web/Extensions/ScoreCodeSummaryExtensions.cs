using SailScores.Core.Scoring;

namespace SailScores.Web.Extensions;

public static class ScoreCodeSummaryExtensions
{
    // What a code means in these results. A code the scoring system doesn't define was
    // scored as the default code, so say that rather than show the default code's description.
    public static string DisplayDescription(this ScoreCodeSummary summary)
    {
        if (summary == null)
        {
            return null;
        }
        return summary.NotInScoringSystem ? $"Scored as {summary.Name}" : summary.Description;
    }
}
