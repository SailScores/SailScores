using Microsoft.Extensions.Localization;
using SailScores.Core.Model;
using SailScores.Web.Models.SailScores;
using SailScores.Web.Resources;
using SailScores.Web.Services.Interfaces;
using SailScores.Web.Services.ShareStories;

namespace SailScores.Web.Services;

public class RegattaShareService : IRegattaShareService
{
    private const int MaxDescriptionLength = 200;
    private const int MaxMetaDescriptionLength = 160;

    private readonly IStringLocalizer<SharedResource> _localizer;
    private readonly ISeriesShareService _seriesShareService;
    private readonly IShareStoryService _storyService;

    public RegattaShareService(
        IStringLocalizer<SharedResource> localizer,
        ISeriesShareService seriesShareService,
        IShareStoryService storyService)
    {
        _localizer = localizer;
        _seriesShareService = seriesShareService;
        _storyService = storyService;
    }

    public RegattaLinkPreview GetLinkPreview(Regatta regatta, Club club)
    {
        var fullName = RegattaViewModel.GetFullRegattaName(regatta);
        var fleets = GetFleets(regatta);
        var lead = GetLead(regatta, club, fleets);

        var preview = new RegattaLinkPreview
        {
            Title = $"{fullName} - {club.Name}",
            Description = GetDescription(fullName, club, fleets, lead),
            MetaDescription = GetMetaDescription(fullName, club, lead)
        };
        AddImage(preview, regatta, club, fleets);
        return preview;
    }

    private record RegattaFleet(string Name, int BoatCount, Series Series);

    // Biggest fleet first, so it's the one named first and pictured.
    private static List<RegattaFleet> GetFleets(Regatta regatta)
    {
        var fleets = (regatta.Fleets ?? new List<Fleet>())
            .Where(f => !string.IsNullOrWhiteSpace(f.NickName ?? f.Name))
            .ToList();
        var names = ShortenFleetNames(fleets.Select(f => (f.NickName ?? f.Name).Trim()).ToList());
        return fleets
            .Select((f, i) => new RegattaFleet(
                names[i],
                f.Competitors?.Count ?? 0,
                regatta.Series?.FirstOrDefault(s => s.FleetId == f.Id)))
            .OrderByDescending(f => f.BoatCount)
            .ThenBy(f => f.Name, StringComparer.Ordinal)
            .ToList();
    }

    private static readonly char[] NameSeparators = { '-', '–', ':', '|', ',' };

    // Regatta fleets are often named "Fall Regatta - Gold Fleet" or "U15 Boys Fin Miami", so the
    // words every fleet shares at the start or end are dropped, leaving "Gold Fleet", "U15 Boys Fin".
    internal static List<string> ShortenFleetNames(List<string> names)
    {
        if (names.Count < 2)
        {
            return names;
        }

        var words = names.Select(n => n.Split(' ', StringSplitOptions.RemoveEmptyEntries)).ToList();
        var shortest = words.Min(w => w.Length);
        var prefix = 0;
        while (prefix < shortest && words.All(w =>
            string.Equals(w[prefix], words[0][prefix], StringComparison.OrdinalIgnoreCase)))
        {
            prefix++;
        }
        var suffix = 0;
        while (suffix < shortest - prefix && words.All(w =>
            string.Equals(w[^(suffix + 1)], words[0][^(suffix + 1)], StringComparison.OrdinalIgnoreCase)))
        {
            suffix++;
        }

        var shortened = words
            .Select(w => string.Join(' ', w.Skip(prefix).Take(w.Length - prefix - suffix)).Trim(NameSeparators).Trim())
            .ToList();
        // Keep the full names rather than leave a fleet unnamed or two fleets alike.
        return shortened.Any(string.IsNullOrWhiteSpace)
            || shortened.Distinct(StringComparer.OrdinalIgnoreCase).Count() < shortened.Count
            ? names
            : shortened;
    }

    // Such as "5/1/2026 – 5/2/2026 · 42 boats in 3 fleets"; null when there's nothing to say.
    private string GetLead(Regatta regatta, Club club, List<RegattaFleet> fleets)
    {
        var parts = new List<string>();
        var dates = ShareDateText.GetRange(
            regatta.StartDate ?? GetRaceDates(regatta).Min(),
            regatta.EndDate ?? GetRaceDates(regatta).Max(),
            club.DefaultDateFormat);
        if (dates != null)
        {
            parts.Add(dates);
        }

        var boatCount = (regatta.Fleets ?? new List<Fleet>())
            .SelectMany(f => f.Competitors ?? new List<Competitor>())
            .Select(c => c.Id)
            .Distinct()
            .Count();
        string boats = boatCount == 1
            ? _localizer["{0} boat", boatCount]
            : _localizer["{0} boats", boatCount];
        if (fleets.Count > 1)
        {
            parts.Add(boatCount > 0
                ? _localizer["{0} in {1} fleets", boats, fleets.Count]
                : _localizer["{0} fleets", fleets.Count]);
        }
        else if (boatCount > 0)
        {
            parts.Add(boats);
        }

        return parts.Count == 0 ? null : string.Join(" · ", parts);
    }

    private static IEnumerable<DateTime?> GetRaceDates(Regatta regatta) =>
        (regatta.Series ?? new List<Series>())
            .SelectMany(s => s.FlatResults?.Races ?? Enumerable.Empty<Core.FlatModel.FlatRace>())
            .Select(r => r.Date)
            .Where(d => d.HasValue)
            .DefaultIfEmpty();

    private string GetDescription(string fullName, Club club, List<RegattaFleet> fleets, string lead)
    {
        var (storyFleet, story) = GetStory(fleets, club);
        if (club.ShowResultsInLinkPreviews)
        {
            var head = story == null ? lead : AfterLead(lead, story);
            var leaders = GetLeaders(fleets, head, storyFleet, story);
            if (!string.IsNullOrEmpty(leaders))
            {
                return Fit(AfterLead(head, leaders), MaxDescriptionLength);
            }
            if (story != null)
            {
                return Fit($"{head}.", MaxDescriptionLength);
            }
        }

        string description;
        if (lead == null)
        {
            description = _localizer["{0} results at {1}.", fullName, club.Name];
        }
        else if (fleets.Count > 1)
        {
            description = $"{lead}: {JoinNames(fleets.Select(f => f.Name).ToList())}.";
        }
        else
        {
            description = $"{lead}.";
        }
        // The story is extra here, so it's left out rather than cut short.
        var withStory = story == null ? description : $"{description} {story}.";
        return withStory.Length <= MaxDescriptionLength ? withStory : Fit(description, MaxDescriptionLength);
    }

    // The strongest story of any fleet, named by fleet when there's more than one. Regatta
    // stories leave out place changes: a regatta is usually shared once it's over.
    private (RegattaFleet Fleet, string Text) GetStory(List<RegattaFleet> fleets, Club club)
    {
        (RegattaFleet Fleet, ShareStory Story) best = default;
        foreach (var fleet in fleets.Where(f => f.Series != null))
        {
            var story = _storyService.GetStory(fleet.Series, club, ShareStoryKind.Regatta);
            if (story != null && (best.Story == null || story.Strength > best.Story.Strength))
            {
                best = (fleet, story);
            }
        }
        if (best.Story == null)
        {
            return (null, null);
        }
        return (best.Fleet, fleets.Count > 1
            ? _localizer["{0}: {1}", best.Fleet.Name, best.Story.Text]
            : best.Story.Text);
    }

    // One fleet gets the series' top three; more get each fleet's first place, as many as fit,
    // leaving out a fleet whose first place the story already names. Worded so it stays true
    // after the regatta ends: "First", not "Leading". Null when there's no one to list.
    private string GetLeaders(List<RegattaFleet> fleets, string lead, RegattaFleet storyFleet, string story)
    {
        var withResults = fleets
            .Where(f => (f.Series?.FlatResults?.NumberOfSailedRaces ?? 0) > 0)
            .Select(f => (Fleet: f, Ranked: SeriesShareService.GetRankedLabels(f.Series)))
            .Where(f => f.Ranked.Count > 0)
            .ToList();
        if (withResults.Count == 0)
        {
            return null;
        }

        string label;
        List<string> entries;
        string separator;
        if (fleets.Count == 1)
        {
            var (fleet, ranked) = withResults[0];
            var raceCount = fleet.Series.FlatResults.NumberOfSailedRaces;
            label = raceCount == 1
                ? _localizer["After {0} race", raceCount]
                : _localizer["After {0} races", raceCount];
            entries = ranked.Take(3).Select(r => $"{r.Rank}. {r.Label}").ToList();
            separator = entries.Any(e => e.Contains(',')) ? "; " : ", ";
        }
        else
        {
            label = _localizer["First"];
            entries = withResults
                .Where(f => f.Fleet != storyFleet || !story.Contains(f.Ranked[0].Label, StringComparison.Ordinal))
                .Select(f => _localizer["{0} ({1})", f.Ranked[0].Label, f.Fleet.Name].Value)
                .ToList();
            separator = "; ";
        }
        if (entries.Count == 0)
        {
            return null;
        }

        var description = $"{label}: {entries[0]}.";
        for (var count = 2; count <= entries.Count; count++)
        {
            var longer = $"{label}: {string.Join(separator, entries.Take(count))}.";
            if (AfterLead(lead, longer).Length > MaxDescriptionLength)
            {
                break;
            }
            description = longer;
        }
        return description;
    }

    private string GetMetaDescription(string fullName, Club club, string lead)
    {
        string text = lead == null
            ? _localizer["{0} results at {1}. See full standings and scores.", fullName, club.Name]
            : _localizer["{0} results at {1}: {2}. See full standings and scores.", fullName, club.Name, lead];
        return Fit(text, MaxMetaDescriptionLength);
    }

    // The biggest fleet's results image, the same one its series page shares.
    private void AddImage(RegattaLinkPreview preview, Regatta regatta, Club club, List<RegattaFleet> fleets)
    {
        var fleet = fleets.FirstOrDefault(f => (f.Series?.FlatResults?.NumberOfSailedRaces ?? 0) > 0)
            ?? fleets.FirstOrDefault(f => f.Series != null);
        var series = fleet?.Series;
        var seasonUrlName = series?.Season?.UrlName ?? regatta.Season?.UrlName;
        if (series == null || string.IsNullOrWhiteSpace(series.UrlName) || string.IsNullOrWhiteSpace(seasonUrlName))
        {
            return;
        }

        var seriesPreview = _seriesShareService.GetLinkPreview(series, club);
        if (seriesPreview.ImageVersion == null)
        {
            return;
        }
        preview.ImageSeasonUrlName = seasonUrlName;
        preview.ImageSeriesUrlName = series.UrlName;
        preview.ImageVersion = seriesPreview.ImageVersion;
        preview.ImageAlt = seriesPreview.ImageAlt;
    }

    private static string AfterLead(string lead, string text) => lead == null ? text : $"{lead}. {text}";

    // "A", "A and B", "A, B and C".
    private string JoinNames(List<string> names) =>
        names.Count == 1
            ? names[0]
            : _localizer["{0} and {1}", string.Join(", ", names.Take(names.Count - 1)), names[^1]];

    private static string Fit(string text, int maxLength) =>
        text.Length <= maxLength ? text : SeriesShareService.TruncateText(text, maxLength);
}
