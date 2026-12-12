using Microsoft.Extensions.Localization;
using SailScores.Web.Resources;

namespace SailScores.Web.Services.ShareStories.Checks;

// "Sam Lee up to first after 8 races". Uses the place changes the scoring stores when the series
// has a trend option, and fades as the last race gets older: it's news for a week or so.
public class NewFirstPlaceCheck : IShareStoryCheck
{
    public const int FreshStrength = 90;
    public const int FreshDays = 4;
    public const int StrengthLostPerDay = 7;

    private readonly IStringLocalizer<SharedResource> _localizer;

    public NewFirstPlaceCheck(IStringLocalizer<SharedResource> localizer)
    {
        _localizer = localizer;
    }

    public ShareStory Check(ShareStoryContext context)
    {
        if (context.Kind != ShareStoryKind.Series || !context.DaysSinceLastRace.HasValue)
        {
            return null;
        }

        var first = context.First;
        if (first.Count != 1 || (first[0].Score.Trend ?? 0) <= 0)
        {
            return null;
        }

        var strength = FreshStrength
            - Math.Max(0, context.DaysSinceLastRace.Value - FreshDays) * StrengthLostPerDay;
        if (strength <= 0)
        {
            return null;
        }

        var label = context.Labels.Label(first[0].Competitor);
        string text = label == null
            ? _localizer["New first place after {0} races", context.RaceCount]
            : _localizer["{0} up to first after {1} races", label, context.RaceCount];
        return new ShareStory(nameof(NewFirstPlaceCheck), strength, text);
    }
}
