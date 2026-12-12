using Microsoft.Extensions.Localization;
using SailScores.Web.Resources;

namespace SailScores.Web.Services.ShareStories.Checks;

// "Jane Doe never placed worse than 2nd in 8 races": the boat in first finished near the
// front every race. Winning every race is a clean sweep instead. In a small fleet, staying
// near the front is no feat, so each version needs a fleet big enough to make it one.
public class ConsistentFirstCheck : IShareStoryCheck
{
    public const int SecondStrength = 70;
    public const int ThirdStrength = 60;
    private const int MinimumRaces = 5;
    private const int SecondMinimumBoats = 4;
    private const int ThirdMinimumBoats = 6;

    private readonly IStringLocalizer<SharedResource> _localizer;

    public ConsistentFirstCheck(IStringLocalizer<SharedResource> localizer)
    {
        _localizer = localizer;
    }

    public ShareStory Check(ShareStoryContext context)
    {
        var first = context.SoleFirst;
        var races = context.SailedRaces;
        if (first == null || races.Count < MinimumRaces)
        {
            return null;
        }

        var places = races.Select(r => ShareStoryContext.FinishPlace(first, r)).ToList();
        if (places.Any(p => p == null))
        {
            return null;
        }

        var worst = places.Max();
        var label = context.Labels.Label(first.Competitor);
        string text;
        int strength;
        var boats = context.BoatsThatSailed;
        if (worst == 2 && boats >= SecondMinimumBoats)
        {
            strength = SecondStrength;
            text = label == null
                ? _localizer["The boat in first never placed worse than 2nd in {0} races", races.Count]
                : _localizer["{0} never placed worse than 2nd in {1} races", label, races.Count];
        }
        else if (worst == 3 && boats >= ThirdMinimumBoats)
        {
            strength = ThirdStrength;
            text = label == null
                ? _localizer["The boat in first never placed worse than 3rd in {0} races", races.Count]
                : _localizer["{0} never placed worse than 3rd in {1} races", label, races.Count];
        }
        else
        {
            return null;
        }
        return new ShareStory(nameof(ConsistentFirstCheck), strength, text);
    }
}
