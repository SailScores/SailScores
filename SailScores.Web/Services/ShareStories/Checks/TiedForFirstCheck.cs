using Microsoft.Extensions.Localization;
using SailScores.Web.Resources;

namespace SailScores.Web.Services.ShareStories.Checks;

// "Jane Doe and Sam Lee tied for first after 6 races": two or more ranked first. After two
// races a small fleet ties at the top too easily for it to be news.
public class TiedForFirstCheck : IShareStoryCheck
{
    public const int Strength = 95;
    private const int SmallFleetMinimumRaces = 3;
    private const int SmallFleetMaximumBoats = 4;

    private readonly IStringLocalizer<SharedResource> _localizer;

    public TiedForFirstCheck(IStringLocalizer<SharedResource> localizer)
    {
        _localizer = localizer;
    }

    public ShareStory Check(ShareStoryContext context)
    {
        var first = context.First;
        if (first.Count < 2
            || (context.RaceCount < SmallFleetMinimumRaces && context.BoatsThatSailed <= SmallFleetMaximumBoats))
        {
            return null;
        }

        var labels = context.Labels.Join(first.Select(s => s.Competitor));
        string text = labels == null
            ? _localizer["{0} boats tied for first after {1} races", first.Count, context.RaceCount]
            : _localizer["{0} tied for first after {1} races", labels, context.RaceCount];
        return new ShareStory(nameof(TiedForFirstCheck), Strength, text);
    }
}
