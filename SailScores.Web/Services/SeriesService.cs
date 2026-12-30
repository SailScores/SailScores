using SailScores.Api.Enumerations;
using SailScores.Core.FlatModel;
using SailScores.Core.Model;
using SailScores.Core.Services;
using SailScores.Web.Models.SailScores;
using ISeriesService = SailScores.Web.Services.Interfaces.ISeriesService;
using Ical.Net;
using Ical.Net.DataTypes;
using Microsoft.AspNetCore.Http;
using System.IO;
using System.Net.Http;
using SailScores.Core.Mapping;
using SailScores.Web.Mapping;

namespace SailScores.Web.Services;

public class SeriesService : ISeriesService
{
    private readonly Core.Services.IClubService _coreClubService;
    private readonly Core.Services.ISeriesService _coreSeriesService;
    private readonly IScoringService _coreScoringService;
    private readonly Core.Services.ISeasonService _coreSeasonService;
    private readonly Core.Services.IFleetService _coreFleetService;
    private readonly Core.Services.IHandicapService _coreHandicapService;
    private readonly Core.Services.Interfaces.ISeriesResultsTemplateService _templateService;
    private readonly Core.Services.IRaceService _coreRaceService;

    public const string CurrentSeason = "current";
    // The club home page counts the same days as recent.
    private const int RecentDays = 9;

    // Validation error messages for date restrictions
    private const string ErrorMissingDates = "Both start date and end date must be provided when date restriction is enabled.";
    private const string ErrorStartDateOutOfRange = "Series start date must fall within the selected season.";
    private const string ErrorEndDateOutOfRange = "Series end date must fall within the selected season.";
    private const string ErrorStartAfterEnd = "Series start date must be before or equal to the end date.";

    public SeriesService(
        Core.Services.IClubService clubService,
        Core.Services.ISeriesService seriesService,
        Core.Services.IScoringService scoringService,
        Core.Services.ISeasonService seasonService,
        Core.Services.IFleetService fleetService,
        Core.Services.IHandicapService handicapService,
        Core.Services.Interfaces.ISeriesResultsTemplateService templateService,
        Core.Services.IRaceService raceService)
    {
        _coreClubService = clubService;
        _coreSeriesService = seriesService;
        _coreScoringService = scoringService;
        _coreSeasonService = seasonService;
        _coreFleetService = fleetService;
        _coreHandicapService = handicapService;
        _templateService = templateService;
        _coreRaceService = raceService;
    }

    public async Task DeleteAsync(Guid id)
    {
        await _coreSeriesService.Delete(id);
    }

    public async Task<IEnumerable<SeriesSummary>> GetSummarySeriesAsync(Guid clubId)
    {
        var coreObject = await _coreSeriesService.GetAllSeriesAsync(clubId, null, false, true);
        var summarySeries = coreObject
            .Where(s => s.Type == SeriesType.Summary);

        var seriesSummaries = summarySeries.MapList(x => x.ToSummary());

        return seriesSummaries.OrderByDescending(s => s.Season.Start)
            .ThenBy(s => s.Name);
    }


    public async Task<IEnumerable<SeriesSummary>> GetSummarySeriesAsync(
        Guid clubId,
        DateTime date)
    {
        if (date == default)
        {
            return await GetSummarySeriesAsync(clubId);
        }

        var coreObject = await _coreSeriesService.GetAllSeriesAsync(clubId, date, false, true);
        var summarySeries = coreObject
            .Where(s => s.Type == SeriesType.Summary);

        var seriesSummaries = summarySeries.MapList(x => x.ToSummary());

        return seriesSummaries.OrderByDescending(s => s.Season.Start)
            .ThenBy(s => s.Name);
    }

    private async Task<IEnumerable<SeriesSummary>> GetSummarySeriesBySeasonAsync(Guid clubId, Guid seasonId)
    {
        var allSummaries = await GetSummarySeriesAsync(clubId);
        return allSummaries
            .Where(s => s.Season?.Id == seasonId)
            .OrderBy(s => s.Name);
    }



    public async Task<SeriesWithOptionsViewModel> GetBlankVmForCreate(string clubInitials)
    {
        var clubId = await _coreClubService.GetClubId(clubInitials);

        var seasons = await _coreSeasonService.GetSeasons(clubId);

        var vm = new SeriesWithOptionsViewModel
        {
            ClubId = clubId,
            SeasonOptions = seasons
        };
        var selectedSeason = seasons.FirstOrDefault(s =>
            s.Start < DateTime.Now && s.End > DateTime.Now);
        if (selectedSeason == null && seasons.Count() == 1)
        {
            selectedSeason = seasons[0];
        }
        if (selectedSeason != null)
        {
            vm.SeasonId = selectedSeason.Id;
        }
        var scoringSystemOptions = await _coreScoringService.GetScoringSystemsAsync(clubId, false);
        scoringSystemOptions.Add(new ScoringSystem
        {
            Id = Guid.Empty,
            Name = "<Use Default>"
        });
        vm.ScoringSystemOptions = scoringSystemOptions.OrderBy(s => s.Name).ToList();

        // Get summary series options
        vm.SummarySeriesOptions = (await GetSummarySeriesAsync(clubId)).ToList();

        // Get fleet options - include active fleets and any currently selected fleet
        var allFleets = await _coreFleetService.GetAllFleetsForClub(clubId);
        vm.FleetOptions = allFleets.Where(f => f.IsActive || f.Id == vm.FleetId).OrderBy(f => f.Name).ToList();

        // Only populate handicap options when the club has opted in to handicap scoring.
        var club = await _coreClubService.GetMinimalClub(clubId);
        if (club.EnableHandicapScoring)
        {
            var handicapSystems = await _coreHandicapService.GetHandicapSystemsAsync(clubId);
            var handicapOptions = new List<Core.Model.HandicapSystem>
            {
                new() { Id = Guid.Empty, Name = "<None — One-Design>" }
            };
            handicapOptions.AddRange(handicapSystems.OrderBy(h => h.Name));
            vm.HandicapSystemOptions = handicapOptions;
        }

        // Load available templates for series results display
        vm.TemplateOptions = (await _templateService.GetTemplatesForClubAsync(clubId)).ToList();

        return vm;

    }

    public async Task<MultipleSeriesWithOptionsViewModel> GetBlankVmForCreateMultiple(string clubInitials)
    {
        var blankSingle = await GetBlankVmForCreate(clubInitials);
        var clubId = await _coreClubService.GetClubId(clubInitials);

        var vm = new MultipleSeriesWithOptionsViewModel
        {
            SeasonId = blankSingle.SeasonId,
            SeasonOptions = blankSingle.SeasonOptions,
            ScoringSystemId = blankSingle.ScoringSystemId,
            ScoringSystemOptions = blankSingle.ScoringSystemOptions,
            TrendOption = blankSingle.TrendOption,
            FleetOptions = blankSingle.FleetOptions,
            Series = new List<MultipleSeriesRowViewModel>
            {
                new()
            },
            SummarySummaryOption = "none"
        };

        // Load summary series for the selected season if available
        if (vm.SeasonId != Guid.Empty)
        {
            vm.SummarySeriesOptions = await GetSummarySeriesBySeasonAsync(clubId, vm.SeasonId);
        }

        return vm;
    }

    public async Task<IList<Guid>> CreateMultipleAsync(
        string clubInitials,
        Guid clubId,
        MultipleSeriesWithOptionsViewModel model,
        string updatedBy)
    {
        var createdIds = new List<Guid>();

        var rows = model.Series
            .Where(r => r != null)
            .Where(r => !string.IsNullOrWhiteSpace(r.Name))
            .ToList();

        // Pre-validate all rows
        var seasons = await _coreSeasonService.GetSeasons(clubId);
        var season = seasons.Single(s => s.Id == model.SeasonId);
        PreValidateRows(rows, season);
        if (model.SummarySummaryOption == "create")
        {
            var rollupError = await GetSummaryRollupErrorAsync(
                clubId, model.SeasonId, model.ScoringSystemId, model.SummaryRollupMode);
            if (rollupError != null)
            {
                throw new InvalidOperationException(rollupError);
            }
        }

        // The series for each row's own summary series, by summary
        var rowsWithPerRowSummary = rows.Where(r => PerRowSummaryId(r) != null)
            .GroupBy(r => r.SummarySeriesId.Value)
            .ToDictionary(g => g.Key, g => new List<Guid>());

        foreach (var row in rows)
        {
            var vm = CreateVmFromRow(row, model, clubId, updatedBy);
            var id = await SaveNew(vm);
            createdIds.Add(id);
            if (PerRowSummaryId(row) is Guid summaryId)
            {
                rowsWithPerRowSummary[summaryId].Add(id);
            }
        }

        // Add series to their per-row assigned summary series
        foreach (var kvp in rowsWithPerRowSummary.Where(kvp => kvp.Value.Count > 0))
        {
            await AddSeriesToExistingSummaryAsync(kvp.Key, kvp.Value, updatedBy);
        }

        await AddToBulkSummaryAsync(model, clubId, season, createdIds, updatedBy);
        return createdIds;
    }

    private static Guid? PerRowSummaryId(MultipleSeriesRowViewModel row) =>
        row.SummarySeriesId.HasValue && row.SummarySeriesId != Guid.Empty ? row.SummarySeriesId : null;

    // The bulk summary series option: a new summary of all the created series (added to
    // createdIds), or all of them added to an existing one.
    private async Task AddToBulkSummaryAsync(MultipleSeriesWithOptionsViewModel model, Guid clubId,
        Season season, List<Guid> createdIds, string updatedBy)
    {
        if (model.SummarySummaryOption == "create")
        {
            var summaryId = await CreateSummarySeriesAsync(model, clubId, season, createdIds, updatedBy);
            createdIds.Add(summaryId);
        }
        else if (model.SummarySummaryOption == "existing" && model.ExistingSummarySeriesId.HasValue && model.ExistingSummarySeriesId != Guid.Empty)
        {
            await AddSeriesToExistingSummaryAsync(model.ExistingSummarySeriesId.Value, createdIds, updatedBy);
        }
    }

    public async Task<FlatChartData> GetChartData(Guid seriesId)
    {
        return await _coreSeriesService.GetChartData(seriesId);
    }

    public async Task<IEnumerable<SeriesSummary>> GetNonRegattaSeriesSummariesAsync(string clubInitials)
    {
        var clubId = await _coreClubService.GetClubId(clubInitials);
        var coreObject = await _coreSeriesService.GetAllSeriesAsync(clubId, null, false, true);
        var fleets = await _coreFleetService.GetAllFleetsForClub(clubId);

        return ToSummariesWithFleetNames(coreObject, fleets)
            .OrderByDescending(s => s.Season.Start)
            // Put series with no fleet at the end
            .ThenBy(s => s.FleetName == "No Fleet")
            .ThenBy(s => s.FleetName)
            .ThenBy(s => s.Name);
    }

    public async Task<SeriesListViewModel> GetSeasonSeriesListAsync(
        string clubInitials,
        string season,
        string fleet,
        SeriesListFilter show)
    {
        var clubId = await _coreClubService.GetClubId(clubInitials);
        var useCurrent = String.IsNullOrWhiteSpace(season)
            || season.Equals(CurrentSeason, StringComparison.OrdinalIgnoreCase);
        var listSeason = useCurrent
            ? await _coreRaceService.GetMostRecentRacedSeasonAsync(clubId)
            : (await _coreSeasonService.GetSeasons(clubId)).FirstOrDefault(s =>
                String.Equals(s.UrlName, season, StringComparison.OrdinalIgnoreCase));

        var fleets = (await _coreFleetService.GetAllFleetsForClub(clubId)).ToList();
        // Short names aren't always unique in a club.
        var chosenFleets = String.IsNullOrWhiteSpace(fleet)
            ? null
            : fleets.Where(f => String.Equals(f.ShortName, fleet, StringComparison.OrdinalIgnoreCase)).ToList();

        var model = new SeriesListViewModel
        {
            IsFiltered = true,
            SeasonName = listSeason?.Name,
            FleetName = chosenFleets?.FirstOrDefault()?.Name ?? fleet,
            List = new List<SeriesSummary>()
        };
        if (listSeason == null)
        {
            return model;
        }

        var allSeries = await _coreSeriesService.GetSeriesInSeasonAsync(
            clubId, listSeason.Id, show != SeriesListFilter.NoRegattas);
        var listed = allSeries;
        if (chosenFleets != null)
        {
            var fleetIds = chosenFleets.Select(f => f.Id).ToHashSet();
            listed = allSeries.Where(s => IsForFleet(s, allSeries, fleetIds)).ToList();
        }
        // After the fleet filter, which needs a summary series' children.
        var listedIds = listed.Where(s => IsShown(s, show)).Select(s => s.Id).ToHashSet();

        var recentCutoff = DateTime.Now.AddDays(-RecentDays);
        model.List = ToSummariesWithFleetNames(allSeries, fleets)
            .Where(s => listedIds.Contains(s.Id))
            .Select(s => (Series: s, LastRaced: GetLastRaced(s)))
            .OrderByDescending(s => s.LastRaced > recentCutoff ? s.LastRaced : null)
            .ThenByDescending(s => s.Series.IsImportantSeries ?? false)
            .ThenBy(s => s.Series.Name)
            .Select(s => s.Series)
            .ToList();
        return model;
    }

    public async Task<IList<FleetSummary>> GetFleetsForSeriesListAsync(Guid clubId, Guid? alwaysIncludeFleetId)
    {
        return (await _coreFleetService.GetAllFleetsForClub(clubId))
            .Where(f => !String.IsNullOrWhiteSpace(f.ShortName)
                && (f.Id == alwaysIncludeFleetId || f.IsActive))
            .OrderBy(f => f.Name)
            .ToList()
            .MapList(f => f.ToSummary());
    }

    private static bool IsShown(Series series, SeriesListFilter show) => show switch
    {
        SeriesListFilter.Summary => series.Type == SeriesType.Summary,
        SeriesListFilter.Top => series.IsImportantSeries,
        _ => true
    };

    // A series belongs to the fleet it's set to, or else to every fleet that has raced in it. A
    // summary series has no races of its own, so its child series decide.
    private static bool IsForFleet(Series series, IList<Series> allSeries, HashSet<Guid> fleetIds)
    {
        if (series.FleetId.HasValue)
        {
            return fleetIds.Contains(series.FleetId.Value);
        }
        if (series.Type == SeriesType.Summary)
        {
            return allSeries.Any(s => s.Type != SeriesType.Summary
                && (series.ChildrenSeriesIds?.Contains(s.Id) ?? false)
                && IsForFleet(s, allSeries, fleetIds));
        }
        return series.Races?.Any(r => r.Fleet != null && fleetIds.Contains(r.Fleet.Id)) ?? false;
    }

    private static DateTime? GetLastRaced(SeriesSummary series)
    {
        if (series.Type == SeriesType.Summary)
        {
            return series.EndDate?.ToDateTime(TimeOnly.MinValue);
        }
        return series.Races?
            .Where(r => (r.State ?? RaceState.Raced) == RaceState.Raced || r.State == RaceState.Preliminary)
            .Max(r => r.Date);
    }

    private static IList<SeriesSummary> ToSummariesWithFleetNames(
        IList<Series> coreObject,
        IEnumerable<Fleet> clubFleets)
    {
        var seriesSummaries = coreObject.MapList(x => x.ToSummary());

        // For summary series, determine fleet name from child series races
        foreach (var summaryTypeSeries in coreObject.Where(s => s.Type == SeriesType.Summary))
        {
            var races = coreObject.Where(s => summaryTypeSeries.ChildrenSeriesIds.Contains(s.Id)).SelectMany(s => s.Races).ToList();
            seriesSummaries.Single(ss => ss.Id == summaryTypeSeries.Id).FleetName = GetFleetsString(races);
        }

        // If a series explicitly has a FleetId, prefer that fleet's name regardless of races
        var fleets = clubFleets.ToDictionary(f => f.Id, f => f.Name);
        foreach (var s in coreObject)
        {
            if (s.FleetId.HasValue)
            {
                var summary = seriesSummaries.Single(ss => ss.Id == s.Id);
                if (fleets.TryGetValue(s.FleetId.Value, out var fleetName))
                {
                    summary.FleetName = fleetName;
                }
                else
                {
                    summary.FleetName = "No Fleet";
                }
            }
        }

        return seriesSummaries;
    }

    private static String GetFleetsString(IList<Race> races)
    {
        var fleetNames = races.Select(r => r.Fleet).Where(f => f != null)
            .Select(f => f.Name).Distinct();
        switch (fleetNames.Count())
        {
            case 0:
                return "No Fleet";
            case 1:
                return fleetNames.First();
            default:
                return "Multiple Fleets";
        }
    }

    public async Task<IEnumerable<SeriesSummary>> GetChildSeriesSummariesAsync(
        Guid clubId,
        Guid seasonId,
        Guid? scoringSystemId,
        Guid seriesId)
    {
        var system = await ResolveScoringSystemAsync(clubId, seasonId, scoringSystemId);
        var isLinear = Core.Scoring.Systems.LinearHighPoint.IsLinear(system?.CalculatorType);
        var isBoty = Core.Scoring.Systems.LinearHighPoint.IsBoatOfTheYear(system);
        var coreObject = await _coreSeriesService.GetAllSeriesAsync(clubId, null, false, isBoty);
        var eligibleSeries = coreObject.Where(s => s.Id != seriesId
            && (s.Type == default || s.Type == SeriesType.Standard || (isBoty && s.Type == SeriesType.Summary))
            && (isLinear || s.Season.Id == seasonId));

        var seriesSummaries = eligibleSeries.MapList(x => x.ToSummary());

        return seriesSummaries.OrderByDescending(s => s.Season.Start)
            // Put series with no fleet at the end
            .ThenBy(s => s.FleetName == "No Fleet")
            .ThenBy(s => s.FleetName)
            .ThenBy(s => s.Name);
    }

    public async Task<Core.Model.Series> GetSeriesAsync(string clubInitials, string season, string seriesUrlName)
    {
        var series = await _coreSeriesService.GetSeriesDetailsAsync(clubInitials, season, seriesUrlName);

        return series;
    }

    public async Task<Series> GetSeriesAsync(Guid seriesId)
    {
        var series = await _coreSeriesService.GetOneSeriesAsync(seriesId);

        return series;
    }

    public async Task<Guid> SaveNew(SeriesWithOptionsViewModel model)
    {
        var seasons = await _coreSeasonService.GetSeasons(model.ClubId);
        var season = seasons.FirstOrDefault(s => s.Id == model.SeasonId);
        if (season == null)
        {
            throw new InvalidOperationException($"Season with ID {model.SeasonId} not found.");
        }
        model.Season = season;
        if (model.ScoringSystemId == Guid.Empty)
        {
            model.ScoringSystemId = null;
        }
        if (model.HandicapSystemId == Guid.Empty)
        {
            model.HandicapSystemId = null;
        }

        // Handle date restriction logic
        if (model.DateRestricted == true)
        {
            ValidateDateRestriction(model, season);
        }
        else
        {
            // Clear dates when not restricted
            model.EnforcedStartDate = null;
            model.EnforcedEndDate = null;
        }

        return await _coreSeriesService.SaveNewSeries(model);
    }

    public async Task Update(SeriesWithOptionsViewModel model)
    {
        if (model.ScoringSystemId == Guid.Empty)
        {
            model.ScoringSystemId = null;
        }
        if (model.HandicapSystemId == Guid.Empty)
        {
            model.HandicapSystemId = null;
        }

        // Handle date restriction logic
        if (model.DateRestricted == true)
        {
            Season season;

            // Check if SeasonId is available in the model (not default/empty)
            if (model.SeasonId != Guid.Empty)
            {
                // Use the season from the model
                var seasons = await _coreSeasonService.GetSeasons(model.ClubId);
                season = seasons.FirstOrDefault(s => s.Id == model.SeasonId);
                if (season == null)
                {
                    throw new InvalidOperationException($"Season with ID {model.SeasonId} not found.");
                }
            }
            else
            {
                // Get season from database since the season input is disabled on Edit page
                var existingSeries = await _coreSeriesService.GetOneSeriesAsync(model.Id);
                if (existingSeries?.Season == null)
                {
                    throw new InvalidOperationException("Could not retrieve season for series validation.");
                }
                season = existingSeries.Season;
            }

            ValidateDateRestriction(model, season);
        }
        else
        {
            // Clear dates when not restricted
            model.EnforcedStartDate = null;
            model.EnforcedEndDate = null;
        }

        await _coreSeriesService.Update(model);
    }

    private static void ValidateDateRestriction(SeriesWithOptionsViewModel model, Season season)
    {
        if (!model.EnforcedStartDate.HasValue || !model.EnforcedEndDate.HasValue)
        {
            throw new InvalidOperationException(ErrorMissingDates);
        }

        var seasonStart = DateOnly.FromDateTime(season.Start);
        var seasonEnd = DateOnly.FromDateTime(season.End);

        // Validate start date falls within season
        if (model.EnforcedStartDate.Value < seasonStart || model.EnforcedStartDate.Value > seasonEnd)
        {
            throw new InvalidOperationException(ErrorStartDateOutOfRange);
        }

        // Validate end date falls within season
        if (model.EnforcedEndDate.Value < seasonStart || model.EnforcedEndDate.Value > seasonEnd)
        {
            throw new InvalidOperationException(ErrorEndDateOutOfRange);
        }

        // Validate start is before end
        if (model.EnforcedStartDate.Value > model.EnforcedEndDate.Value)
        {
            throw new InvalidOperationException(ErrorStartAfterEnd);
        }
    }

    // A message if a summary series with these settings can't be scored, else null.
    // With no scoring system chosen, uses the season default, then the club default.
    public async Task<string> GetSummaryRollupErrorAsync(
        Guid clubId,
        Guid seasonId,
        Guid? scoringSystemId,
        Api.Enumerations.SummaryRollupMode mode)
    {
        var system = await ResolveScoringSystemAsync(clubId, seasonId, scoringSystemId);
        if (Core.Scoring.Systems.LinearHighPoint.IsBoatOfTheYear(system)
            && mode != Api.Enumerations.SummaryRollupMode.ChildScoreAsRace)
        {
            return "BOTY must be scored using child division series scores.";
        }
        return Core.Scoring.ScoringCalculatorRegistry.GetSummaryRollupError(mode, system);
    }

    private async Task<ScoringSystem> ResolveScoringSystemAsync(Guid clubId, Guid seasonId, Guid? scoringSystemId)
    {
        var systemId = scoringSystemId == Guid.Empty ? null : scoringSystemId;
        if (systemId == null)
        {
            var seasons = await _coreSeasonService.GetSeasons(clubId);
            systemId = seasons.FirstOrDefault(s => s.Id == seasonId)?.DefaultScoringSystemId
                ?? await _coreScoringService.GetClubDefaultScoringSystemId(clubId);
        }
        return systemId.HasValue ? await _coreScoringService.GetScoringSystemAsync(systemId.Value) : null;
    }

    public async Task<IEnumerable<string>> GetSeriesNamesAsync(Guid clubId, Guid seasonId)
    {
        var allSeries = await _coreSeriesService.GetAllSeriesAsync(clubId, null, true, true);
        return allSeries
            .Where(s => s.Season != null && s.Season.Id == seasonId)
            .Select(s => s.Name)
            .ToList();
    }

    // Does not actually import the calendar events, but prepares them for the CreateMultiple series form.
    public async Task<IcalImportResult> ImportIcalAsync(string clubInitials, Guid seasonId, IFormFile file, string url)
    {
        var clubId = await _coreClubService.GetClubId(clubInitials);
        
        var seasons = await _coreSeasonService.GetSeasons(clubId);
        var season = seasons.FirstOrDefault(s => s.Id == seasonId);
        if (season == null)
        {
            throw new ArgumentException("Invalid season.");
        }

        var icalContent = await GetIcalContentAsync(file, url);
        var calendar = ParseCalendar(icalContent);
        var sortedOccurrences = GetSortedOccurrences(calendar, season);
        
        var (seriesList, outOfRange) = await ProcessOccurrencesAsync(sortedOccurrences, clubId, seasonId, season);

        return new IcalImportResult
        {
            Series = seriesList,
            Warning = outOfRange ? "Some events were outside the season date range and were ignored." : null
        };
    }

    private static async Task<string> GetIcalContentAsync(IFormFile file, string url)
    {
        if (file != null && file.Length > 0)
        {
            using var reader = new StreamReader(file.OpenReadStream());
            return await reader.ReadToEndAsync();
        }
        
        if (!string.IsNullOrEmpty(url))
        {
            using var client = new HttpClient();
            return await client.GetStringAsync(url);
        }

        throw new ArgumentException("No file or URL provided.");
    }

    private static Ical.Net.Calendar ParseCalendar(string content)
    {
        try
        {
            return Ical.Net.Calendar.Load(content);
        }
        catch (Exception ex)
        {
            throw new ArgumentException($"Failed to parse iCal content: {ex.Message}");
        }
    }

    private static List<Occurrence> GetSortedOccurrences(Ical.Net.Calendar calendar, Season season)
    {
        var defaultTzId = calendar.Properties
            .FirstOrDefault(p => p.Name == "X-WR-TIMEZONE")
            ?.Value
            ?.ToString();
        var defaultTimeZone = ResolveTimeZone(defaultTzId);

        var start = new CalDateTime(season.Start);
        var end = new CalDateTime(season.End);

        var occurrences = new List<Occurrence>();
        foreach (var evt in calendar.Events)
        {
            var eventOccurrences = evt.GetOccurrences(start)
                .TakeWhile(o => o.Period.StartTime.Value <= end.Value)
                .ToList();

            foreach (var occurrence in eventOccurrences)
            {
                ApplyDefaultTimeZone(occurrence, defaultTzId, defaultTimeZone);
            }

            occurrences.AddRange(eventOccurrences);
        }

        return occurrences
            .OrderBy(o => o.Period.StartTime.Value)
            .ToList();
    }

    private static void ApplyDefaultTimeZone(
        Occurrence occurrence,
        string? defaultTzId,
        TimeZoneInfo? defaultTimeZone)
    {
        if (string.IsNullOrWhiteSpace(defaultTzId) || defaultTimeZone == null)
        {
            return;
        }

        var start = ConvertDateTimeWithDefaultZone(occurrence.Period?.StartTime, defaultTzId, defaultTimeZone);
        var endSource = occurrence.Period?.EndTime ?? occurrence.Period?.EffectiveEndTime;
        var end = ConvertDateTimeWithDefaultZone(endSource, defaultTzId, defaultTimeZone);

        if (start == null)
        {
            return;
        }

        if (end == null)
        {
            end = start;
        }

        occurrence.Period = new Period(start, end);
    }

    private static CalDateTime? ConvertDateTimeWithDefaultZone(
        CalDateTime? value,
        string defaultTzId,
        TimeZoneInfo defaultTimeZone)
    {
        if (value == null || !value.HasTime)
        {
            return value;
        }

        if (string.IsNullOrWhiteSpace(value.TzId) && !value.IsUtc)
        {
            return new CalDateTime(value.Value, defaultTzId, value.HasTime);
        }

        if (value.IsUtc)
        {
            var utcValue = DateTime.SpecifyKind(value.Value, DateTimeKind.Utc);
            var converted = TimeZoneInfo.ConvertTimeFromUtc(utcValue, defaultTimeZone);
            var localUnspecified = DateTime.SpecifyKind(converted, DateTimeKind.Unspecified);
            return new CalDateTime(localUnspecified, defaultTzId, value.HasTime);
        }

        return value;
    }

    private static TimeZoneInfo? ResolveTimeZone(string? timeZoneId)
    {
        if (string.IsNullOrWhiteSpace(timeZoneId))
        {
            return null;
        }

        if (TryFindTimeZone(timeZoneId, out var zone))
        {
            return zone;
        }

        if (TimeZoneInfo.TryConvertIanaIdToWindowsId(timeZoneId, out var windowsId)
            && TryFindTimeZone(windowsId, out zone))
        {
            return zone;
        }

        if (TimeZoneInfo.TryConvertWindowsIdToIanaId(timeZoneId, out var ianaId)
            && TryFindTimeZone(ianaId, out zone))
        {
            return zone;
        }

        return null;
    }

    private static bool TryFindTimeZone(string timeZoneId, out TimeZoneInfo? timeZone)
    {
        try
        {
            timeZone = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
            return true;
        }
        catch (TimeZoneNotFoundException)
        {
            timeZone = null;
            return false;
        }
        catch (InvalidTimeZoneException)
        {
            timeZone = null;
            return false;
        }
    }

    private async Task<(List<ImportedSeries> Series, bool OutOfRange)> ProcessOccurrencesAsync(
        List<Occurrence> occurrences, 
        Guid clubId, 
        Guid seasonId, 
        Season season)
    {
        var seriesList = new List<ImportedSeries>();
        bool outOfRange = false;

        var existingNames = new HashSet<string>(
            await GetSeriesNamesAsync(clubId, seasonId),
            StringComparer.OrdinalIgnoreCase);
        var currentBatchNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var occurrence in occurrences)
        {
            var evt = occurrence.Source as Ical.Net.CalendarComponents.CalendarEvent;
            if (evt == null) continue;

            var (startDate, endDate) = GetDatesFromOccurrence(occurrence);

            if (!IsWithinSeason(startDate, endDate, season))
            {
                outOfRange = true;
                continue;
            }

            var name = GenerateUniqueName(evt.Summary, startDate, existingNames, currentBatchNames);
            
            currentBatchNames.Add(name);

            seriesList.Add(new ImportedSeries
            {
                Name = name,
                StartDate = startDate.ToString("yyyy-MM-dd"),
                EndDate = endDate.ToString("yyyy-MM-dd")
            });
        }

        return (seriesList, outOfRange);
    }

    private static (DateOnly Start, DateOnly End) GetDatesFromOccurrence(Occurrence occurrence)
    {
        var evt = occurrence.Source as Ical.Net.CalendarComponents.CalendarEvent;
        var dtStart = occurrence.Period.StartTime.Value;
        var dtEnd = occurrence.Period?.EndTime?.Value ?? dtStart;

        DateOnly startDate;
        DateOnly endDate;

        if (evt != null && evt.IsAllDay)
        {
            startDate = DateOnly.FromDateTime(dtStart);
            endDate = DateOnly.FromDateTime(dtEnd.AddDays(-1));
            if (endDate < startDate) endDate = startDate;
        }
        else
        {
            startDate = DateOnly.FromDateTime(dtStart);
            endDate = DateOnly.FromDateTime(dtEnd);
            if (endDate < startDate) endDate = startDate;
        }
        return (startDate, endDate);
    }

    private static bool IsWithinSeason(DateOnly startDate, DateOnly endDate, Season season)
    {
        var seasonStart = DateOnly.FromDateTime(season.Start);
        var seasonEnd = DateOnly.FromDateTime(season.End);

        return !(startDate < seasonStart || endDate > seasonEnd);
    }

    private static string GenerateUniqueName(
        string baseName,
        DateOnly startDate,
        HashSet<string> existingNames,
        HashSet<string> currentBatchNames)
    {
        if (string.IsNullOrWhiteSpace(baseName))
        {
            baseName = "Untitled Series";
        }
        var name = baseName;

        if (existingNames.Contains(name) || currentBatchNames.Contains(name))
        {
            name = $"{baseName} {startDate:MMM dd}";
            if (existingNames.Contains(name) || currentBatchNames.Contains(name))
            {
                int counter = 1;
                var nameWithDate = name;
                do
                {
                    name = $"{nameWithDate} {counter}";
                    counter++;
                } while (existingNames.Contains(name) || currentBatchNames.Contains(name));
            }
        }
        return name;
    }

    private void PreValidateRows(List<MultipleSeriesRowViewModel> rows, Season season)
    {
        foreach (var row in rows)
        {
            if (row.EnforcedStartDate.HasValue || row.EnforcedEndDate.HasValue)
            {
                var vm = new SeriesWithOptionsViewModel
                {
                    EnforcedStartDate = row.EnforcedStartDate,
                    EnforcedEndDate = row.EnforcedEndDate,
                    DateRestricted = true
                };
                ValidateDateRestriction(vm, season);
            }
        }
    }

    private SeriesWithOptionsViewModel CreateVmFromRow(MultipleSeriesRowViewModel row, MultipleSeriesWithOptionsViewModel model, Guid clubId, string updatedBy)
    {
        var dateRestricted = row.EnforcedStartDate.HasValue || row.EnforcedEndDate.HasValue;

        return new SeriesWithOptionsViewModel
        {
            ClubId = clubId,
            Name = row.Name.Trim(),
            SeasonId = model.SeasonId,
            ScoringSystemId = model.ScoringSystemId,
            FleetId = model.FleetId,
            UseFullRaceScores = model.UseFullRaceScores,
            TrendOption = model.TrendOption,

            Type = SeriesType.Standard,
            ExcludeFromCompetitorStats = false,
            Description = string.Empty,
            IsImportantSeries = false,
            ParentSeriesIds = null,

            DateRestricted = dateRestricted,
            EnforcedStartDate = row.EnforcedStartDate,
            EnforcedEndDate = row.EnforcedEndDate,

            UpdatedBy = updatedBy
        };
    }

    private async Task<Guid> CreateSummarySeriesAsync(MultipleSeriesWithOptionsViewModel model, Guid clubId, Season season, List<Guid> createdIds, string updatedBy)
    {
        if (string.IsNullOrWhiteSpace(model.SummarySeriesName))
        {
            throw new InvalidOperationException("To create a summary series, a summary series name is required.");
        }
        if (createdIds.Count == 0)
        {
            throw new InvalidOperationException("No series were created to include in the summary series.");
        }

        var summaryVm = new SeriesWithOptionsViewModel
        {
            ClubId = clubId,
            Name = model.SummarySeriesName.Trim(),
            SeasonId = model.SeasonId,
            Season = season,
            ScoringSystemId = model.ScoringSystemId == Guid.Empty ? null : model.ScoringSystemId,
            TrendOption = model.TrendOption,

            Type = SeriesType.Summary,
            ExcludeFromCompetitorStats = false,
            Description = string.Empty,
            IsImportantSeries = false,
            ParentSeriesIds = null,

            SummaryRollupMode = model.SummaryRollupMode,
            IncludeUnrankedChildScores = model.SummaryIncludeUnrankedChildScores,
            ChildrenSeriesIds = createdIds,

            DateRestricted = false,
            EnforcedStartDate = null,
            EnforcedEndDate = null,

            UpdatedBy = updatedBy
        };

        return await _coreSeriesService.SaveNewSeries(summaryVm);
    }

    private async Task AddSeriesToExistingSummaryAsync(Guid summarySeriesId, List<Guid> newSeriesIds, string updatedBy)
    {
        var summarySeries = await _coreSeriesService.GetOneSeriesAsync(summarySeriesId);
        if (summarySeries == null)
        {
            throw new InvalidOperationException("The selected summary series was not found.");
        }

        if (summarySeries.Type != SeriesType.Summary)
        {
            throw new InvalidOperationException("The selected series is not a summary series.");
        }

        // Add new series to existing children
        var existingChildren = summarySeries.ChildrenSeriesIds?.ToList() ?? new List<Guid>();
        existingChildren.AddRange(newSeriesIds);

        var vmToUpdate = new SeriesWithOptionsViewModel
        {
            Id = summarySeries.Id,
            ClubId = summarySeries.ClubId,
            Name = summarySeries.Name,
            SeasonId = summarySeries.Season.Id,
            Season = summarySeries.Season,
            Description = summarySeries.Description,
            Type = SeriesType.Summary,
            ScoringSystemId = summarySeries.ScoringSystemId,
            TrendOption = summarySeries.TrendOption,
            ExcludeFromCompetitorStats = summarySeries.ExcludeFromCompetitorStats,
            IsImportantSeries = summarySeries.IsImportantSeries,
            ParentSeriesIds = null,
            SummaryRollupMode = summarySeries.SummaryRollupMode,
            IncludeUnrankedChildScores = summarySeries.IncludeUnrankedChildScores,
            ChildrenSeriesIds = existingChildren,
            DateRestricted = false,
            EnforcedStartDate = null,
            EnforcedEndDate = null,
            UpdatedBy = updatedBy
        };

        await Update(vmToUpdate);
    }
}
