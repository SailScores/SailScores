using System.Globalization;
using Microsoft.Extensions.Localization;
using SailScores.Web.Resources;

namespace SailScores.Web.Services.ShareStories.Checks;

// First and second level on points or nearly so:
// "Jane Doe first on the tie-break after 8 races", "Jane Doe first by 1 pt after 8 races".
public class CloseAtTopCheck : IShareStoryCheck
{
    public const int TieBreakStrength = 80;
    public const int CloseStrength = 75;
    private const decimal CloseMargin = 2m;
    private const int MinimumRaces = 3;

    private readonly IStringLocalizer<SharedResource> _localizer;

    public CloseAtTopCheck(IStringLocalizer<SharedResource> localizer)
    {
        _localizer = localizer;
    }

    public ShareStory Check(ShareStoryContext context)
    {
        // Percentages aren't points, and an unranked boat can be close without being second.
        if (context.Results.IsPercentSystem || context.RaceCount < MinimumRaces)
        {
            return null;
        }

        var first = context.First;
        var second = context.Standings.FirstOrDefault(s => s.Score.Rank == 2);
        if (first.Count != 1 || second == null
            || !first[0].Score.TotalScore.HasValue || !second.Score.TotalScore.HasValue)
        {
            return null;
        }

        var margin = Math.Abs(first[0].Score.TotalScore.Value - second.Score.TotalScore.Value);
        var label = context.Labels.Label(first[0].Competitor);
        if (margin == 0)
        {
            string tieBreak = label == null
                ? _localizer["First place decided on a tie-break after {0} races", context.RaceCount]
                : _localizer["{0} first on the tie-break after {1} races", label, context.RaceCount];
            return new ShareStory(nameof(CloseAtTopCheck), TieBreakStrength, tieBreak);
        }
        if (margin > CloseMargin)
        {
            return null;
        }

        var points = margin.ToString("0.##", CultureInfo.CurrentCulture);
        string pointsText = margin == 1 ? _localizer["{0} pt", points] : _localizer["{0} pts", points];
        string close = label == null
            ? _localizer["{0} between first and second after {1} races", pointsText, context.RaceCount]
            : _localizer["{0} first by {1} after {2} races", label, pointsText, context.RaceCount];
        return new ShareStory(nameof(CloseAtTopCheck), CloseStrength, close);
    }
}
