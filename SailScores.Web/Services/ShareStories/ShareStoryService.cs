using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Localization;
using SailScores.Core.Model;
using SailScores.Web.Resources;

namespace SailScores.Web.Services.ShareStories;

public interface IShareStoryService
{
    // The strongest story in the series' results, or null when no check finds one. The same
    // results give the same story, except that stories about recent changes fade with time.
    ShareStory GetStory(Series series, Club club, ShareStoryKind kind);
}

public class ShareStoryService : IShareStoryService
{
    private readonly IEnumerable<IShareStoryCheck> _checks;
    private readonly IStringLocalizer<SharedResource> _localizer;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<ShareStoryService> _logger;

    public ShareStoryService(
        IEnumerable<IShareStoryCheck> checks,
        IStringLocalizer<SharedResource> localizer,
        TimeProvider timeProvider,
        ILogger<ShareStoryService> logger)
    {
        _checks = checks;
        _localizer = localizer;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public ShareStory GetStory(Series series, Club club, ShareStoryKind kind)
    {
        var results = series?.FlatResults;
        if ((results?.NumberOfSailedRaces ?? 0) == 0 || results.CalculatedScores == null)
        {
            return null;
        }

        var labels = new CompetitorLabeler(
            SeriesShareService.GetResultsTable(series),
            !club.ShowResultsInLinkPreviews,
            _localizer);
        var today = DateOnly.FromDateTime(_timeProvider.GetLocalNow().DateTime);
        var context = new ShareStoryContext(results, labels, kind, today);
        if (context.Standings.Count == 0)
        {
            return null;
        }

        ShareStory best = null;
        foreach (var check in _checks)
        {
            var story = RunCheck(check, context);
            // Strictly stronger, so on a tie the check registered first wins.
            if (story != null && !string.IsNullOrWhiteSpace(story.Text) && (best == null || story.Strength > best.Strength))
            {
                best = story;
            }
        }
        return best;
    }

    // A broken check costs its story, not the page.
    private ShareStory RunCheck(IShareStoryCheck check, ShareStoryContext context)
    {
        try
        {
            return check.Check(context);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Share story check {Check} failed", check.GetType().Name);
            return null;
        }
    }
}
