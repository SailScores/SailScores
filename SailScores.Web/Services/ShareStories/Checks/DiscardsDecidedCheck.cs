using Microsoft.Extensions.Localization;
using SailScores.Web.Resources;

namespace SailScores.Web.Services.ShareStories.Checks;

// "Discards put Jane Doe first after 8 races": counting every race, another boat would have
// been ahead.
public class DiscardsDecidedCheck : IShareStoryCheck
{
    public const int Strength = 69;

    private readonly IStringLocalizer<SharedResource> _localizer;

    public DiscardsDecidedCheck(IStringLocalizer<SharedResource> localizer)
    {
        _localizer = localizer;
    }

    public ShareStory Check(ShareStoryContext context)
    {
        var first = context.SoleFirst;
        var firstAllRaces = first?.Score.TotalScoreIncludingDiscards;
        // Percentages aren't points, so their totals can't be compared like this.
        if (context.Results.IsPercentSystem || firstAllRaces == null
            || firstAllRaces == first.Score.TotalScore)
        {
            return null;
        }

        var aheadOnAllRaces = context.Standings.Any(s =>
            s != first
            && s.Score.TotalScoreIncludingDiscards.HasValue
            && (context.LowerScoreWins
                ? s.Score.TotalScoreIncludingDiscards < firstAllRaces
                : s.Score.TotalScoreIncludingDiscards > firstAllRaces));
        if (!aheadOnAllRaces)
        {
            return null;
        }

        var label = context.Labels.Label(first.Competitor);
        string text = label == null
            ? _localizer["Discards decided first place after {0} races", context.RaceCount]
            : _localizer["Discards put {0} first after {1} races", label, context.RaceCount];
        return new ShareStory(nameof(DiscardsDecidedCheck), Strength, text);
    }
}
