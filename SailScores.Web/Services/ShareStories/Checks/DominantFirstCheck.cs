using Microsoft.Extensions.Localization;
using SailScores.Web.Resources;

namespace SailScores.Web.Services.ShareStories.Checks;

// "Jane Doe won 28 of 40 races": the boat in first won more than half the races. Winning them
// all is a clean sweep instead. Short series and small fleets are left to the other stories,
// since winning most of a handful of races, or against one or two boats, is no feat.
public class DominantFirstCheck : IShareStoryCheck
{
    // Just over half the races is the weakest story; nearly all of them, the strongest. Kept
    // below a close finish at the top, which is the better story when both are true.
    public const int MinimumStrength = 62;
    public const int MaximumStrength = 68;

    private const int MinimumRaces = 8;
    private const int MinimumBoats = 4;
    private const decimal MinimumWinShare = 0.5m;

    private readonly IStringLocalizer<SharedResource> _localizer;

    public DominantFirstCheck(IStringLocalizer<SharedResource> localizer)
    {
        _localizer = localizer;
    }

    public ShareStory Check(ShareStoryContext context)
    {
        var first = context.SoleFirst;
        var races = context.SailedRaces;
        if (first == null || races.Count < MinimumRaces || context.BoatsThatSailed < MinimumBoats)
        {
            return null;
        }

        var wins = races.Count(r => ShareStoryContext.FinishPlace(first, r) == 1);
        var share = (decimal)wins / races.Count;
        if (share <= MinimumWinShare || wins == races.Count)
        {
            return null;
        }

        var strength = MinimumStrength + (int)Math.Round(
            (MaximumStrength - MinimumStrength) * (share - MinimumWinShare) / (1m - MinimumWinShare),
            MidpointRounding.AwayFromZero);

        var label = context.Labels.Label(first.Competitor);
        string text = label == null
            ? _localizer["The boat in first won {0} of {1} races", wins, races.Count]
            : _localizer["{0} won {1} of {2} races", label, wins, races.Count];
        return new ShareStory(nameof(DominantFirstCheck), strength, text);
    }
}
