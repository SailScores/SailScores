using Microsoft.Extensions.Localization;
using SailScores.Web.Resources;

namespace SailScores.Web.Services.ShareStories.Checks;

// "Jane Doe won all 6 races"
public class CleanSweepCheck : IShareStoryCheck
{
    public const int Strength = 85;
    private const int MinimumRaces = 3;

    private readonly IStringLocalizer<SharedResource> _localizer;

    public CleanSweepCheck(IStringLocalizer<SharedResource> localizer)
    {
        _localizer = localizer;
    }

    public ShareStory Check(ShareStoryContext context)
    {
        var races = context.SailedRaces;
        if (races.Count < MinimumRaces)
        {
            return null;
        }

        var sweeper = context.Standings
            .Select(s => s.Competitor)
            .FirstOrDefault(c => races.All(r => context.RaceWinners(r).Any(w => w.Id == c.Id)));
        if (sweeper == null)
        {
            return null;
        }

        var label = context.Labels.Label(sweeper);
        string text = label == null
            ? _localizer["One boat won all {0} races", races.Count]
            : _localizer["{0} won all {1} races", label, races.Count];
        return new ShareStory(nameof(CleanSweepCheck), Strength, text);
    }
}
