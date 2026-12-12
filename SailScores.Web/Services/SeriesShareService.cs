using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SailScores.Api.Enumerations;
using Microsoft.Extensions.Localization;
using SailScores.Core.FlatModel;
using SailScores.Core.Model;
using SailScores.Core.Services;
using SailScores.Web.Models.SailScores;
using SailScores.Web.Resources;
using SailScores.Web.Services.Interfaces;
using SailScores.Web.Services.ShareStories;

namespace SailScores.Web.Services;

public class SeriesShareService : ISeriesShareService
{
    private const int LeaderCount = 3;
    private const int MaxDescriptionLength = 200;
    private const int MaxMetaDescriptionLength = 160;
    private const int WideImageRows = 5;
    private const int TallImageRows = 25;

    // Raise this when the image design changes, so previews pick up the new look.
    private const int ImageDesignVersion = 2;

    private readonly IStringLocalizer<SharedResource> _localizer;
    private readonly IShareStoryService _storyService;

    public SeriesShareService(
        IStringLocalizer<SharedResource> localizer,
        IShareStoryService storyService)
    {
        _localizer = localizer;
        _storyService = storyService;
    }

    public SeriesLinkPreview GetLinkPreview(Series series, Club club)
    {
        var title = $"{GetFullName(series)} - {club.Name}";
        var imageVersion = GetImageVersion(series, club);
        return new SeriesLinkPreview(title, GetDescription(series, club), GetMetaDescription(series, club))
        {
            ImageVersion = imageVersion,
            ImageAlt = GetImageAlt(series, club),
            ImageFileName = imageVersion == null ? null : GetImageFileName(series, club)
        };
    }

    // Such as "LSC-2026-ilca4-results.png", keeping only letters, digits and dashes.
    private static string GetImageFileName(Series series, Club club)
    {
        var parts = new[] { club.Initials, series.Season?.UrlName, series.UrlName, "results" }
            .Select(part => new string((part ?? string.Empty)
                .Select(c => char.IsLetterOrDigit(c) ? c : '-')
                .ToArray()).Trim('-'))
            .Where(part => part.Length > 0);
        return $"{string.Join("-", parts)}.png";
    }

    public SeriesShareImageModel GetImageModel(Series series, Club club, SeriesShareImageVariant variant)
    {
        if (!club.ShowResultsInLinkPreviews)
        {
            return null;
        }

        var template = SeriesResultsTemplateHelper.GetResolvedTemplate(
            series.SeriesResultsTemplate, series.Type == SeriesType.Regatta);
        var results = series.FlatResults;
        var model = new SeriesShareImageModel
        {
            Variant = variant,
            ClubName = club.Name,
            SeriesName = GetFullName(series),
            LogoFileId = (club.UseAdvancedFeatures ?? false) && template.ShowClubLogo ? club.LogoFileId : null
        };

        if (!HasResultsToShow(results))
        {
            model.EmptyText = _localizer["No results yet"];
            return model;
        }

        var competitors = results.Competitors.ToList();
        var table = GetResultsTable(series, template);
        var rowLimit = variant == SeriesShareImageVariant.Wide ? WideImageRows : TallImageRows;
        // The tall image is for phones, so it keeps to what the page shows on a phone.
        var alwaysShownOnly = variant == SeriesShareImageVariant.Tall;

        model.Summary = GetImageSummary(series, club);
        model.PreliminaryText = (results.IsPreliminary ?? false) ? _localizer["Preliminary"] : null;
        model.PlaceHeader = _localizer["Place"];
        model.TotalHeader = string.IsNullOrWhiteSpace(table.TotalHeader)
            ? results.TotalHeader ?? _localizer["Total"]
            : table.TotalHeader;
        model.Rows = competitors
            .Take(rowLimit)
            .Select(c => MakeImageRow(c, table, alwaysShownOnly))
            .ToList();
        if (competitors.Count > rowLimit)
        {
            model.CutOffText = _localizer["Top {0} of {1}. See all at SailScores.", rowLimit, competitors.Count];
        }
        return model;
    }

    private static bool HasResultsToShow(FlatResults results) =>
        (results?.NumberOfSailedRaces ?? 0) > 0
        && (results.Competitors?.Any() ?? false)
        && results.CalculatedScores != null;

    private static SeriesShareImageRow MakeImageRow(
        FlatCompetitor competitor,
        ResultsTableViewModel table,
        bool alwaysShownOnly)
    {
        var score = table.Results.GetScore(competitor);
        var labels = table.GetCompetitorLabels(competitor, alwaysShownOnly);
        var total = table.GetTotalDisplay(score);
        return new SeriesShareImageRow
        {
            Rank = score?.Rank?.ToString(CultureInfo.CurrentCulture),
            Name = labels.FirstOrDefault(),
            Detail = labels.Skip(1).FirstOrDefault(),
            Total = total.Text,
            TotalIsMuted = total.IsMuted
        };
    }

    private string GetImageSummary(Series series, Club club)
    {
        var raceCount = series.FlatResults.NumberOfSailedRaces;
        string races = raceCount == 1
            ? _localizer["After {0} race", raceCount]
            : _localizer["After {0} races", raceCount];
        var dates = GetDates(series, club);
        return dates == null ? races : $"{races} \u00b7 {dates}";
    }

    // From the first race sailed to the last, such as "4/12/2026 \u2013 11/1/2026". A summary
    // series' columns are child series, so their own dates count. Null without dates.
    private static string GetDates(Series series, Club club)
    {
        var sailed = (series.FlatResults?.Races ?? Enumerable.Empty<FlatRace>())
            .Where(r => r.State is null or RaceState.Raced or RaceState.Preliminary)
            .ToList();
        var starts = sailed
            .Select(r => r.Date.HasValue ? DateOnly.FromDateTime(r.Date.Value) : r.StartDate)
            .Where(d => d.HasValue);
        var ends = sailed
            .Select(r => r.Date.HasValue ? DateOnly.FromDateTime(r.Date.Value) : r.EndDate ?? r.StartDate)
            .Where(d => d.HasValue);
        return ShareDateText.GetRange(starts.Min(), ends.Max(), club.DefaultDateFormat);
    }

    // Null when the club has turned images off. Hashes what's drawn, not an update time: a
    // change to the results view changes the picture without touching the series.
    private string GetImageVersion(Series series, Club club)
    {
        var wide = GetImageModel(series, club, SeriesShareImageVariant.Wide);
        if (wide == null)
        {
            return null;
        }

        var tall = GetImageModel(series, club, SeriesShareImageVariant.Tall);
        var content = JsonSerializer.SerializeToUtf8Bytes(new { ImageDesignVersion, wide, tall });
        return Convert.ToHexStringLower(SHA256.HashData(content))[..16];
    }

    private string GetImageAlt(Series series, Club club)
    {
        var fullName = GetFullName(series);
        var raceCount = HasResultsToShow(series.FlatResults) ? series.FlatResults.NumberOfSailedRaces : 0;
        return raceCount switch
        {
            0 => _localizer["{0} standings at {1}: no results yet.", fullName, club.Name],
            1 => _localizer["{0} standings at {1} after 1 race.", fullName, club.Name],
            _ => _localizer["{0} standings at {1} after {2} races.", fullName, club.Name, raceCount]
        };
    }

    // For search results. Counts only, so names stay out of it whatever the results view shows.
    private string GetMetaDescription(Series series, Club club)
    {
        var fullName = GetFullName(series);
        var dates = GetDates(series, club);
        if (dates != null)
        {
            fullName = $"{fullName} ({dates})";
        }
        var raceCount = series.FlatResults?.NumberOfSailedRaces ?? 0;
        if (raceCount == 0)
        {
            string noRaces = _localizer["{0} sailing results at {1}. No races sailed yet.", fullName, club.Name];
            return FitMetaDescription(noRaces);
        }

        var competitorCount = series.FlatResults.Competitors?.Count() ?? 0;
        string races = raceCount == 1
            ? _localizer["{0} race sailed", raceCount]
            : _localizer["{0} races sailed", raceCount];
        string competitors = competitorCount == 1
            ? _localizer["{0} competitor", competitorCount]
            : _localizer["{0} competitors", competitorCount];

        return FitMetaDescription(_localizer[
            "{0} sailing results at {1}: {2}, {3}. See full standings and scores.",
            fullName, club.Name, races, competitors]);
    }

    private static string FitMetaDescription(string description) =>
        description.Length <= MaxMetaDescriptionLength
            ? description
            : TruncateText(description, MaxMetaDescriptionLength);

    private static string GetFullName(Series series) => series.Season.PrefixName(series.Name);

    private string GetDescription(Series series, Club club)
    {
        var results = series.FlatResults;
        var raceCount = results?.NumberOfSailedRaces ?? 0;
        if (raceCount == 0)
        {
            return _localizer["{0} results at {1}.", GetFullName(series), club.Name];
        }

        var dates = GetDates(series, club);
        var prefix = dates == null ? string.Empty : $"{dates} · ";
        var leaders = club.ShowResultsInLinkPreviews ? GetLeaders(series) : new List<string>();
        var story = _storyService.GetStory(series, club, ShareStoryKind.Series);
        if (story != null)
        {
            return AddWholeLeaders($"{prefix}{AddPreliminary(story.Text, results)}.", leaders);
        }

        if (leaders.Count == 0)
        {
            return FitDescription(prefix + GetCountsSummary(results));
        }

        string lead = raceCount == 1
            ? _localizer["After {0} race", raceCount]
            : _localizer["After {0} races", raceCount];
        return FitLeaders(prefix + AddPreliminary(lead, results), leaders);
    }

    // The story, then as many whole leaders as fit after it.
    private static string AddWholeLeaders(string story, List<string> leaders)
    {
        var separator = LeaderSeparator(leaders);
        var description = story;
        foreach (var leaderCount in Enumerable.Range(1, leaders.Count))
        {
            var longer = $"{story} {string.Join(separator, leaders.Take(leaderCount))}.";
            if (longer.Length > MaxDescriptionLength)
            {
                break;
            }
            description = longer;
        }
        return FitDescription(description);
    }

    // Some clubs enter "Last, First", where commas can't also separate the leaders.
    private static string LeaderSeparator(List<string> leaders) =>
        leaders.Any(l => l.Contains(',')) ? "; " : ", ";

    private static string FitDescription(string description) =>
        description.Length <= MaxDescriptionLength
            ? description
            : TruncateText(description, MaxDescriptionLength);

    private string AddPreliminary(string text, FlatResults results) =>
        (results.IsPreliminary ?? false) ? $"{text} ({_localizer["preliminary"]})" : text;

    // The description when no leaders can be named, such as "55 races, 11 discards, 33 competitors."
    private string GetCountsSummary(FlatResults results)
    {
        var raceCount = results.NumberOfSailedRaces;
        string races = raceCount == 1
            ? _localizer["{0} race", raceCount]
            : _localizer["{0} races", raceCount];
        var counts = new List<string> { AddPreliminary(races, results) };

        var discards = GetDiscards(results);
        if (discards != null)
        {
            counts.Add(discards);
        }

        var competitorCount = results.Competitors?.Count() ?? 0;
        if (competitorCount > 0)
        {
            counts.Add(competitorCount == 1
                ? _localizer["{0} competitor", competitorCount]
                : _localizer["{0} competitors", competitorCount]);
        }

        return $"{string.Join(", ", counts)}.";
    }

    private string GetDiscards(FlatResults results)
    {
        var discardCount = results.NumberOfDiscards;
        if (discardCount <= 0)
        {
            return null;
        }
        if (results.DiscardMethod == DiscardMethod.PreserveChildSeriesDiscards)
        {
            return _localizer["up to {0} discards", discardCount];
        }
        return discardCount == 1
            ? _localizer["{0} discard", discardCount]
            : _localizer["{0} discards", discardCount];
    }

    private static List<string> GetLeaders(Series series) =>
        GetRankedLabels(series)
            .Take(LeaderCount)
            .Select(c => $"{c.Rank}. {c.Label}")
            .ToList();

    // The ranked competitors in results order, labeled as the public page shows them, so the
    // template's hidden columns stay hidden. Check the club allows names before using these.
    internal static List<(int Rank, string Label)> GetRankedLabels(Series series)
    {
        var results = series.FlatResults;
        if (results?.CalculatedScores == null)
        {
            return new List<(int, string)>();
        }

        var table = GetResultsTable(series, SeriesResultsTemplateHelper.GetResolvedTemplate(
            series.SeriesResultsTemplate, series.Type == SeriesType.Regatta));

        return (results.Competitors ?? Enumerable.Empty<FlatCompetitor>())
            .Select(c => (Rank: results.GetScore(c)?.Rank, Label: table.GetCompetitorLabel(c)))
            .Where(c => c.Rank.HasValue && !string.IsNullOrWhiteSpace(c.Label))
            .Select(c => (c.Rank.Value, c.Label.Trim()))
            .ToList();
    }

    internal static ResultsTableViewModel GetResultsTable(Series series) =>
        GetResultsTable(series, SeriesResultsTemplateHelper.GetResolvedTemplate(
            series.SeriesResultsTemplate, series.Type == SeriesType.Regatta));

    private static ResultsTableViewModel GetResultsTable(Series series, ResolvedTemplate template) =>
        new ResultsTableViewModel
        {
            Results = series.FlatResults,
            PreferAlternativeSailNumbers = series.PreferAlternativeSailNumbers ?? false
        }.WithTemplate(template);

    // Keeps as many whole leaders as fit, and cuts only a first leader too long to fit alone.
    private static string FitLeaders(string lead, List<string> leaders)
    {
        var separator = LeaderSeparator(leaders);
        var description = $"{lead}: {leaders[0]}.";
        foreach (var leaderCount in Enumerable.Range(2, leaders.Count - 1))
        {
            var longer = $"{lead}: {string.Join(separator, leaders.Take(leaderCount))}.";
            if (longer.Length > MaxDescriptionLength)
            {
                break;
            }
            description = longer;
        }
        return FitDescription(description);
    }

    // Cuts between displayed characters, so an accent or emoji is never split.
    internal static string TruncateText(string text, int maxLength)
    {
        var truncated = new StringBuilder();
        var elements = StringInfo.GetTextElementEnumerator(text);
        while (elements.MoveNext())
        {
            var element = elements.GetTextElement();
            if (truncated.Length + element.Length >= maxLength)
            {
                break;
            }
            truncated.Append(element);
        }
        return truncated.ToString().TrimEnd() + "…";
    }
}
