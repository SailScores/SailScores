using Microsoft.Extensions.Logging;
using SailScores.Api.Dtos;
using SailScores.Api.Enumerations;
using SailScores.Core.Model;
using SailScores.Core.Scoring;
using SailScores.Core.Services;
using SailScores.Web.Models.SailScores;
using SailScores.Web.Services.Interfaces;
using System.ComponentModel;
using SailScores.Core.Mapping;
using SailScores.Web.Mapping;
using IRaceService = SailScores.Web.Services.Interfaces.IRaceService;
using IWeatherService = SailScores.Web.Services.Interfaces.IWeatherService;

namespace SailScores.Web.Services;

public class RaceService : IRaceService
{
    private readonly Core.Services.IClubService _coreClubService;
    private readonly Core.Services.IRaceService _coreRaceService;
    private readonly Core.Services.ISeriesService _coreSeriesService;
    private readonly IScoringService _coreScoringService;
    private readonly Core.Services.IRegattaService _coreRegattaService;
    private readonly Core.Services.ISeasonService _coreSeasonService;
    private readonly CoreServices.ICompetitorService _coreCompetitorService;
    private readonly Core.Services.IHandicapService _coreHandicapService;
    private readonly IWeatherService _weatherService;
    private readonly ISpeechService _speechService;
    private readonly ILogger<RaceService> _logger;

    public RaceService(
        Core.Services.IClubService clubService,
        Core.Services.IRaceService coreRaceService,
        Core.Services.ISeriesService coreSeriesService,
        Core.Services.IScoringService coreScoringService,
        Core.Services.IRegattaService coreRegattaService,
        Core.Services.ISeasonService coreSeasonService,
        Core.Services.ICompetitorService coreCompetitorService,
        Core.Services.IHandicapService coreHandicapService,

        IWeatherService weatherService,
        ISpeechService speechService,
        ILogger<RaceService> logger)
    {
        _coreClubService = clubService;
        _coreRaceService = coreRaceService;
        _coreSeriesService = coreSeriesService;
        _coreScoringService = coreScoringService;
        _coreRegattaService = coreRegattaService;
        _coreSeasonService = coreSeasonService;
        _coreCompetitorService = coreCompetitorService;
        _coreHandicapService = coreHandicapService;

        _weatherService = weatherService;
        _speechService = speechService;
        _logger = logger;
    }

    public async Task Delete(Guid id, string userName)
    {
        await _coreRaceService.Delete(id, userName);
    }

    public async Task<RaceSummaryListViewModel> GetAllRaceSummariesAsync(
        string clubInitials,
        string seasonName,
        string month,
        string fleet,
        bool includeScheduled,
        bool includeAbandoned)
    {
        var club = await _coreClubService.GetMinimalClub(clubInitials);
        var seasons = await _coreSeasonService.GetSeasons(club.Id);
        var selectedSeason = seasons
            .FirstOrDefault(s =>
                s.UrlName == seasonName ||
                s.Name == seasonName);
        if (selectedSeason == null)
        {
            return default;
        }
        var facets = await _coreRaceService.GetRaceFacetsAsync(
            club.Id,
            selectedSeason.Start,
            selectedSeason.End,
            includeScheduled,
            includeAbandoned);
        var filters = RaceIndexFilterPolicy.Build(
            facets,
            month,
            fleet,
            selectedSeason.Start,
            selectedSeason.End,
            DateTime.Today);
        if (!filters.IsValid)
        {
            return default;
        }

        var races = (await _coreRaceService.GetRaceSummariesAsync(
                club.Id,
                filters.StartDate,
                filters.EndDate,
                includeScheduled,
                includeAbandoned,
                filters.FleetId));
        races = InListOrder(races);

        // need to get score codes so viewmodel can determine starting boat count.
        var scoreCodes = await _coreScoringService.GetScoreCodesAsync(club.Id);

        var excludedRaces = await _coreRaceService.GetStatsExcludedRaces(club.Id, selectedSeason.Id);

        return new RaceSummaryListViewModel
        {
            Races = races
                .Select(r => ToSummaryViewModel(r, selectedSeason, scoreCodes, excludedRaces))
                .ToList(),
            Seasons = seasons,
            CurrentSeason = selectedSeason,
            Filters = filters
        };
    }

    // By date and fleet, then the order on the day. Heats (starts of a RaceSet) go by their
    // RaceSet's number and then in sailing order, the lowest heat first (HMS 1.2), whatever
    // their Order: heats added later or divided ahead of time get Orders that don't match.
    // A day's single-start races come before its heats.
    public static IList<RaceSummary> InListOrder(IEnumerable<RaceSummary> races) =>
        (races ?? [])
            .OrderBy(r => r.Date)
            .ThenBy(r => r.FleetName)
            .ThenBy(r => r.RaceSetNumber.HasValue ? 1 : 0)
            .ThenBy(r => r.RaceSetNumber ?? r.Order)
            .ThenByDescending(r => r.StartRank ?? 0)
            .ThenBy(r => r.Order)
            .ToList();

    private static RaceSummaryViewModel ToSummaryViewModel(
        RaceSummary race,
        Season season,
        IEnumerable<ScoreCode> scoreCodes,
        IList<Guid> excludedRaces)
    {
        return new RaceSummaryViewModel
        {
            Id = race.Id,
            Name = race.Name,
            Date = race.Date,
            Order = race.Order,
            Description = race.Description,
            State = race.State,
            FleetName = race.FleetName,
            FleetShortName = race.FleetShortName,
            Season = season,
            ExcludeFromCompStats = excludedRaces.Contains(race.Id),
            SeriesUrlAndNames = race.Series
                .Select(s => new KeyValuePair<string, string>(s.UrlName, s.Name))
                .ToList(),
            Scores = race.Scores
                .Select(s => new ScoreViewModel
                {
                    Place = s.Place,
                    Code = s.Code,
                    ScoreCode = GetScoreCode(s.Code, scoreCodes)
                })
                .ToList()
        };
    }

    private static ScoreCode GetScoreCode(string code, IEnumerable<ScoreCode> scoreCodes)
    {
        return scoreCodes.FirstOrDefault(sc => sc.Name == code);
    }

    public async Task<RaceWithOptionsViewModel> GetBlankRaceWithOptions(
        string clubInitials,
        Guid? regattaId,
        Guid? seriesId,
        Guid? fleetId = null,
        bool includeInactive = false)
    {
        RaceWithOptionsViewModel returnRace;
        if (regattaId.HasValue)
        {
            returnRace = await CreateRegattaRaceAsync(clubInitials, regattaId, includeInactive);
        }
        else if (seriesId.HasValue)
        {
            returnRace = await CreateSeriesRaceAsync(clubInitials, seriesId.Value, includeInactive);
        }
        else if (fleetId.HasValue)
        {
            returnRace = await CreateClubRaceAsync(clubInitials, false, fleetId, includeInactive);
            if (returnRace.FleetOptions.Any(f => f.Id == fleetId.Value))
            {
                returnRace.FleetId = fleetId.Value;
            }

            returnRace.CompetitorOptions = await _coreCompetitorService.GetCompetitorsAsync(
                returnRace.ClubId,
                fleetId,
                includeInactive);
        }
        else
        {
            returnRace = await CreateClubRaceAsync(clubInitials, false, null, includeInactive);
        }
        if ((returnRace.FleetOptions?.Count ?? 0) == 1)
        {
            returnRace.FleetId = returnRace.FleetOptions.First().Id;
        }
        returnRace.ClubInitials = clubInitials;
        if (!regattaId.HasValue)
        {
            returnRace.RegattaDateOptions = await GetRegattaDateOptionsAsync(returnRace.ClubId);
        }
        return returnRace;

    }

    private async Task<IList<RegattaDateOption>> GetRegattaDateOptionsAsync(Guid clubId)
    {
        var regattas = await _coreRegattaService.GetAllRegattasAsync(clubId)
            ?? new List<Regatta>();
        return regattas
            .Where(r => r.StartDate.HasValue)
            .Select(r => new RegattaDateOption
            {
                Id = r.Id,
                Name = r.Name,
                StartDate = r.StartDate.Value.Date,
                EndDate = (r.EndDate ?? r.StartDate).Value.Date
            })
            .ToList();
    }

    /// <summary>
    /// Builds the form for the race after <paramref name="previousRaceId"/>.
    /// Returns null if that race doesn't exist or belongs to another club.
    /// </summary>
    public async Task<RaceWithOptionsViewModel> GetNextRaceWithOptions(
        string clubInitials,
        Guid previousRaceId,
        bool includeInactive = false)
    {
        var club = await _coreClubService.GetMinimalClub(clubInitials);
        var previousRace = await GetClubRaceAsync(club.Id, previousRaceId);
        if (previousRace == null)
        {
            return null;
        }

        var regatta = await _coreRegattaService.GetRegattaForRace(previousRace.Id);
        var model = await GetBlankRaceWithOptions(
            clubInitials,
            regatta?.Id,
            null,
            previousRace.Fleet?.Id,
            includeInactive);

        if (previousRace.Date.HasValue)
        {
            model.Date = previousRace.Date.Value.Date;
            // The date comes from the previous race, not the club's default offset.
            model.NeedsLocalDate = false;
        }
        if (model.FleetOptions?.Any(f => f.Id == previousRace.Fleet?.Id) ?? false)
        {
            model.FleetId = previousRace.Fleet.Id;
        }
        if (regatta != null)
        {
            model.RegattaId = regatta.Id;
        }
        else
        {
            await CarrySeriesToNextRaceAsync(model, previousRace);
        }

        model.State = previousRace.State == RaceState.Abandoned ? null : previousRace.State;
        model.TrackTimes = previousRace.TrackTimes;
        await CarryWeatherToNextRaceAsync(model, previousRace);

        SetPreviousRace(model, previousRace);
        return model;
    }

    private static void SetPreviousRace(RaceWithOptionsViewModel model, Race previousRace)
    {
        model.PreviousRaceId = previousRace?.Id;
        model.PreviousRaceFleetId = previousRace?.Fleet?.Id;
    }

    public async Task<SameDayRaceViewModel> GetSameDayRaceAsync(
        string clubInitials,
        Guid fleetId,
        DateTime date,
        Guid? regattaId,
        Guid? raceId,
        int? order)
    {
        var clubId = await _coreClubService.GetClubId(clubInitials);
        if (raceId.HasValue)
        {
            // A saved race's regatta comes from the race; the edit form doesn't post it.
            var race = await GetClubRaceAsync(clubId, raceId.Value);
            if (race == null)
            {
                return null;
            }
            regattaId = (await _coreRegattaService.GetRegattaForRace(race.Id))?.Id;
        }
        var sameDay = await _coreRaceService.GetSameDayRaceAsync(
            clubId, fleetId, date, regattaId, raceId, order);
        return sameDay == null
            ? null
            : new SameDayRaceViewModel
            {
                RaceNumber = sameDay.Order,
                CompetitorIds = sameDay.CompetitorIds
            };
    }

    // Core lookups by race id aren't limited to a club, so callers must check it.
    private async Task<Race> GetClubRaceAsync(Guid clubId, Guid raceId)
    {
        var race = await _coreRaceService.GetRaceAsync(raceId);
        return race?.ClubId == clubId ? race : null;
    }

    // The blank form lists today's series, which may not include a backfilled date's series.
    private async Task<IList<Series>> GetSeriesOptionsForDateAsync(Guid clubId, DateTime? date)
    {
        var seriesForDate = await _coreSeriesService.GetAllSeriesAsync(
            clubId,
            date ?? DateTime.Today,
            false,
            false);
        return seriesForDate
            .Where(s => s.Type != SeriesType.Regatta)
            .ToList();
    }

    private async Task CarrySeriesToNextRaceAsync(RaceWithOptionsViewModel model, Race previousRace)
    {
        model.SeriesOptions = await GetSeriesOptionsForDateAsync(model.ClubId, model.Date);

        var previousSeries = (previousRace.Series ?? new List<Series>())
            .Where(s => model.SeriesOptions.Any(option => option.Id == s.Id))
            .ToList();
        model.SeriesIds = previousSeries.Select(s => s.Id).ToList();
        model.ScoreCodeOptions = await GetScoreCodeOptionsAsync(
            model.ClubId,
            previousSeries.FirstOrDefault()?.ScoringSystemId);
    }

    private async Task CarryWeatherToNextRaceAsync(RaceWithOptionsViewModel model, Race previousRace)
    {
        var previousWeather = await _weatherService.ConvertToLocalizedWeather(
            previousRace.Weather,
            model.ClubId);

        // Saved races usually have a weather row even when every field was left blank. On
        // today's date that keeps the current weather; other dates shouldn't show it.
        var isToday = model.Date?.Date == DateTime.Today;
        if (HasWeatherValues(previousWeather) || !isToday)
        {
            model.Weather = previousWeather;
        }
    }

    private static bool HasWeatherValues(WeatherViewModel weather)
    {
        return weather != null
            && new[]
            {
                weather.Icon,
                weather.Description,
                weather.Temperature,
                weather.WindSpeed,
                weather.WindDirection,
                weather.WindGust
            }.Any(value => !string.IsNullOrWhiteSpace(value));
    }

    // Regatta saves give every fleet member a DNC, so DNC doesn't show a boat was in the race.
    private async Task<IList<ScoreCode>> GetScoreCodeOptionsAsync(Guid clubId, Guid? scoringSystemId)
    {
        if (!scoringSystemId.HasValue)
        {
            return (await _coreScoringService.GetScoreCodesAsync(clubId))
                .OrderBy(s => s.Name).ToList();
        }

        var scoreSystem = await _coreScoringService.GetScoringSystemAsync(scoringSystemId.Value);
        return scoreSystem.ScoreCodes
            .Union(scoreSystem.InheritedScoreCodes)
            .OrderBy(s => s.Name)
            .ToList();
    }

    private IList<KeyValuePair<string, string>> GetWeatherIconOptions()
    {
        return _weatherService.GetWeatherIconOptions();
    }

    private async Task<RaceWithOptionsViewModel> CreateClubRaceAsync(
        string clubInitials,
        bool isRegatta,
        Guid? currentFleetId = null,
        bool includeInactive = false)
    {

        var club = await _coreClubService.GetMinimalClub(clubInitials);
        var allSeries = await _coreSeriesService.GetAllSeriesAsync(club.Id, DateTime.Today, false, false);

        // When creating a race without regatta context, exclude regatta series
        // This should be redundant with GetAllSeries(...,..., false,...)
        var filteredSeries = allSeries
            .Where(s => s.Type != SeriesType.Regatta)
            .ToList();

        var allFleets = await _coreClubService.GetAllFleets(club.Id);
        var fleetOptions = includeInactive
            ? allFleets
            : await _coreClubService.GetActiveFleets(club.Id, isRegatta);
        if (currentFleetId.HasValue && !fleetOptions.Any(f => f.Id == currentFleetId.Value))
        {
            // Keep the race's currently-assigned fleet selectable even if it has since
            // been marked inactive, so re-rendering after a validation error doesn't drop it.
            var currentFleet = allFleets.FirstOrDefault(f => f.Id == currentFleetId.Value);
            if (currentFleet != null)
            {
                fleetOptions = fleetOptions.Append(currentFleet).ToList();
            }
        }

        var model = new RaceWithOptionsViewModel
        {
            ClubId = club.Id,
            FleetOptions = fleetOptions,
            SeriesOptions = filteredSeries,
            ScoreCodeOptions = (await _coreScoringService.GetScoreCodesAsync(club.Id))
                .OrderBy(s => s.Name).ToList(),
            CompetitorOptions = new List<Competitor>(),
            CompetitorBoatClassOptions = (await _coreClubService.GetAllBoatClasses(club.Id)).OrderBy(c => c.Name),
            Weather = await _weatherService.GetCurrentWeatherForClubAsync(club),
            WeatherIconOptions = GetWeatherIconOptions(),
            ClubHasCompetitors = await _coreClubService.DoesClubHaveCompetitors(club.Id),
            NeedsLocalDate = true,
            UseAdvancedFeatures = club.UseAdvancedFeatures ?? false,
            EnableHandicapScoring = club.EnableHandicapScoring
        };
        await AddPhrfTotBOptionsAsync(model);

        switch (club.DefaultRaceDateOffset)
        {
            case null:
                model.Date = null;
                model.DefaultRaceDateOffset = null;
                break;
            case 0:
                model.Date = DateTime.Today;
                model.DefaultRaceDateOffset = 0;
                break;
            case -1:
                model.Date = DateTime.Today.AddDays(-1);
                model.DefaultRaceDateOffset = -1;
                break;
            default:
                model.Date = DateTime.Today.AddDays(club.DefaultRaceDateOffset.Value);
                model.DefaultRaceDateOffset = club.DefaultRaceDateOffset;
                break;
        }

        return model;
    }

    private async Task<RaceWithOptionsViewModel> CreateRegattaRaceAsync(
        string clubInitials,
        Guid? regattaId,
        bool includeInactive = false)
    {
        var model = await CreateClubRaceAsync(clubInitials, true, null, includeInactive);
        if (!regattaId.HasValue)
        {
            return model;
        }

        var regatta = await _coreRegattaService.GetRegattaAsync(regattaId.Value);

        model.Regatta = regatta.ToSummaryViewModel();
        model.FleetOptions = regatta.Fleets;
        model.ScoreCodeOptions = await GetScoreCodeOptionsAsync(model.ClubId, regatta.ScoringSystemId);
        model.CompetitorOptions = regatta.Fleets?.FirstOrDefault()?.Competitors;
        var date = RegattaRaceDate.For(DateTime.Today, regatta.StartDate, regatta.EndDate,
            await _coreRegattaService.GetLastRaceDateAsync(regatta.Id));
        if (date == DateTime.Today)
        {
            // The browser sets its own today, without the club's offset for ordinary races.
            model.Date = date;
            model.DefaultRaceDateOffset = 0;
        }
        else if (date.HasValue)
        {
            model.Date = date;
            model.NeedsLocalDate = false;
            model.Weather = default;
        } // otherwise use the default date for typical club races, already filled in.
        return model;
    }



    private async Task<RaceWithOptionsViewModel> CreateSeriesRaceAsync(
        string clubInitials,
        Guid seriesId,
        bool includeInactive = false)
    {
        var model = await CreateClubRaceAsync(clubInitials, false, null, includeInactive);
        var series = await _coreSeriesService.GetOneSeriesAsync(seriesId);
        var lastRaceDate = series.Races?.Where(r => r.Date.HasValue).Max(r => r.Date);

        // A date restricted series defaults to its last race date. Without races, it uses
        // the club default if its range includes today, or else the nearest date in range.
        // Series start/end values are not used as a default date limit because they
        // commonly reflect the last race in the series.
        var restrictedDate = series.DateRestricted == true
            ? GetDateRestrictedSeriesRaceDate(series, lastRaceDate ?? DateTime.Today)
            : null;
        if (restrictedDate.HasValue)
        {
            var rangeIncludesToday = restrictedDate == DateTime.Today;
            if (lastRaceDate.HasValue || !rangeIncludesToday)
            {
                model.Date = restrictedDate;
                // The date comes from the series, not the club's default offset.
                model.NeedsLocalDate = false;
            }
        }
        // Season doesn't include now. so use last race date or season start.
        else if (series.Season.Start > DateTime.Now || series.Season.End < DateTime.Now)
        {
            model.Date = lastRaceDate ?? series.Season.Start;
        }

        if (model.Date.HasValue && model.Date.Value.Date != DateTime.Today.Date)
        {
            model.Weather = default;
        }

        // If the series explicitly specifies a fleet, prefer that.
        if (series.FleetId.HasValue)
        {
            model.FleetId = series.FleetId.Value;
        }
        else if (series.Races.Any())
        {
            model.FleetId = series.Races.OrderByDescending(r => r.Date)
                                    .ThenByDescending(r => r.Order).First().Fleet?.Id
                                ?? Guid.Empty;
        }

        model.SeriesIds = new List<Guid>
        {
            seriesId
        };

        // Ensure the SeriesOptions contains the series so it will be shown/selected on the page
        if (model.SeriesOptions == null)
        {
            model.SeriesOptions = new List<Series>();
        }
        if (!model.SeriesOptions.Any(s => s.Id == series.Id))
        {
            // Add the full series object so the option text is available
            model.SeriesOptions.Add(series);
        }

        model.ScoreCodeOptions = await GetScoreCodeOptionsAsync(model.ClubId, series.ScoringSystemId);

        return model;
    }

    private DateTime? GetDateRestrictedSeriesRaceDate(
        Series series,
        DateTime candidateDate)
    {
        if(series.EnforcedStartDate == null || series.EnforcedEndDate == null)
        {
            return null;
        }
        var enforcedStart = series.EnforcedStartDate.Value.ToDateTime(TimeOnly.MinValue);
        var enforcedEnd = series.EnforcedEndDate.Value.ToDateTime(TimeOnly.MinValue);
        if (candidateDate > enforcedEnd)
        {
            return enforcedEnd;
        }
        else if (candidateDate < enforcedStart)
        {
            return enforcedStart;
        }
        return candidateDate.Date;
    }

    public async Task AddOptionsToRace(RaceWithOptionsViewModel raceWithOptions, bool includeInactive = false)
       {
           var club = await _coreClubService.GetMinimalClub(raceWithOptions.ClubId);
           raceWithOptions.EnableHandicapScoring = club.EnableHandicapScoring;
           await AddPhrfTotBOptionsAsync(raceWithOptions);

           if (raceWithOptions.RegattaId.HasValue)
           {
               raceWithOptions.FleetOptions = await _coreClubService.GetAllFleets(raceWithOptions.ClubId);
           }
           else
           {
               // Keep the race's currently-assigned fleet selectable even if it has since
               // been marked inactive, so editing the race doesn't silently drop it.
               var allFleets = await _coreClubService.GetAllFleets(raceWithOptions.ClubId);
               raceWithOptions.FleetOptions = includeInactive
                   ? allFleets.ToList()
                   : allFleets
                       .Where(f => f.IsActive || f.Id == raceWithOptions.FleetId)
                       .ToList();
           }
           raceWithOptions.FleetOptions = raceWithOptions.FleetOptions.OrderBy(f => f.ShortName).ToList();

           var allSeries = await _coreSeriesService.GetAllSeriesAsync(
               raceWithOptions.ClubId,
               raceWithOptions.Date ?? DateTime.Today,
               true,
               false);

           // Filter series based on regatta context
           if (raceWithOptions.RegattaId.HasValue)
           {
               // Show only series that belong to this regatta
               var regatta = await _coreRegattaService.GetRegattaAsync(raceWithOptions.RegattaId.Value);
               if (regatta?.Series != null)
               {
                   var regattaSeriesIds = regatta.Series.Select(s => s.Id).ToHashSet();
                   raceWithOptions.SeriesOptions = allSeries
                       .Where(s => regattaSeriesIds.Contains(s.Id))
                       .ToList();
               }
               else
               {
                   raceWithOptions.SeriesOptions = new List<Series>();
               }
           }
           else
           {
               // Hide any series that belong to regattas (Type == Regatta)
               raceWithOptions.SeriesOptions = allSeries
                   .Where(s => s.Type != SeriesType.Regatta)
                   .ToList();
           }

           raceWithOptions.ScoreCodeOptions = (await _coreScoringService.GetScoreCodesAsync(raceWithOptions.ClubId))
               .OrderBy(s => s.Name).ToList();
           // CompetitorOptions should be set by the JS on the page at edit time.
           raceWithOptions.CompetitorBoatClassOptions =
               (await _coreClubService.GetAllBoatClasses(raceWithOptions.ClubId)).OrderBy(c => c.Name);
           raceWithOptions.WeatherIconOptions = _weatherService.GetWeatherIconOptions();

       }

    // The form asks for a PHRF Time-on-Time B when the club has a system that uses one. Series
    // are chosen on the form, so the club's systems stand in for the race's.
    private async Task AddPhrfTotBOptionsAsync(RaceWithOptionsViewModel model)
    {
        if (!model.EnableHandicapScoring)
        {
            return;
        }

        var phrfTotSystems = (await _coreHandicapService.GetHandicapSystemsAsync(model.ClubId)
            ?? new List<HandicapSystem>())
            .Where(h => h.SystemType == HandicapSystemType.PhrfToT)
            .ToList();
        model.ShowPhrfTotB = phrfTotSystems.Count > 0;
        model.DefaultPhrfTotB = PhrfTotFactors.CommonDefaultB(phrfTotSystems);
    }

    public async Task<RaceViewModel> GetSingleRaceDetailsAsync(string clubInitials, Guid id)
    {

        var coreRace = await _coreRaceService.GetRaceAsync(id);
        if (coreRace == null)
        {
            return null;
        }
        var retRace = coreRace.ToViewModel();
        retRace.Scores = retRace.Scores
            .OrderBy(s => (s.Place == null || s.Place == 0) ? int.MaxValue : s.Place)
            .ThenBy(s => s.Code)
            .ToList();

        var scoreCodes = await _coreScoringService.GetScoreCodesAsync(coreRace.ClubId);
        foreach (var score in retRace.Scores)
        {
            score.ScoreCode = GetScoreCode(score.Code, scoreCodes);
        }

        if (retRace.TrackTimes)
        {
            var handicapSystems = await _coreRaceService.GetRaceHandicapSystemsAsync(retRace.Id);
            retRace.ShownPhrfTotB = PhrfTotFactors.ShownB(retRace.PhrfTotB, handicapSystems);
            if (handicapSystems.Count == 1)
            {
                retRace.ShowCorrectedTime = true;
                var handicapSystem = handicapSystems.Single();
                var phrfTotFactors = PhrfTotFactors.For(handicapSystem, retRace.PhrfTotB);
                IReadOnlyDictionary<(Guid competitorId, DateTime raceDate), decimal> lookup =
                    new Dictionary<(Guid competitorId, DateTime raceDate), decimal>();

                var raceDate = retRace.Date?.Date;
                var competitorIdsForLookup = retRace.Scores
                    .Select(s => s.CompetitorId)
                    .Where(id => id != Guid.Empty)
                    .Distinct()
                    .ToArray();

                if (raceDate.HasValue && competitorIdsForLookup.Length > 0)
                {
                    lookup = await _coreHandicapService.BuildHandicapLookupAsync(
                        handicapSystem.Id,
                        competitorIdsForLookup,
                        new[] { raceDate.Value });
                }

                foreach (var score in retRace.Scores)
                {
                    if (!score.ElapsedTime.HasValue || !string.IsNullOrWhiteSpace(score.Code) || !raceDate.HasValue)
                    {
                        continue;
                    }

                    decimal? handicap = score.HandicapValue;
                    if (!handicap.HasValue
                        && lookup.TryGetValue((score.CompetitorId, raceDate.Value), out var lookedUpValue))
                    {
                        handicap = lookedUpValue;
                    }

                    if (!handicap.HasValue)
                    {
                        continue;
                    }

                    score.HandicapValue = handicap;
                    try
                    {
                        score.CorrectedTime = HandicapScoringCalculator.ComputeCorrectedTime(
                            score.ElapsedTime.Value,
                            handicap.Value,
                            handicapSystem.SystemType,
                            retRace.CourseDistance,
                            phrfTotFactors);
                    }
                    catch (InvalidOperationException ex)
                    {
                        _logger.LogInformation(ex,
                            "Skipping corrected time for race {RaceId}, competitor {CompetitorId}: {Message}",
                            retRace.Id,
                            score.CompetitorId,
                            ex.Message);
                    }
                }
            }
            else if (handicapSystems.Count > 1)
            {
                retRace.CorrectedTimeNote =
                    "Corrected times are not shown because this race is used by multiple handicap systems.";
            }
        }

        retRace.Weather = await _weatherService.ConvertToLocalizedWeather(coreRace.Weather, coreRace.ClubId);
        retRace.Regatta = await GetRegatta(retRace);

        return retRace;
    }

    private async Task<RegattaViewModel> GetRegatta(RaceViewModel retRace)
    {
        var regatta = await _coreRegattaService.GetRegattaForRace(retRace.Id);

        return regatta.ToViewModel();
    }

    private static void CleanUpRaceTimes(RaceWithOptionsViewModel race)
    {
        // Clean up StartTime to be on the Race Date
        if (race.Date.HasValue && race.StartTime.HasValue)
        {
            var timeOfDay = race.StartTime.Value.TimeOfDay;
            race.StartTime = race.Date.Value.Date + timeOfDay;
        }


        // Clean up FinishTimes to be in the 24 hours after StartTime
        // of, if TrackTimes is not set, clear Finish and elapsed times
        if (race.Scores != null && race.Scores.Count > 0)
        {
            foreach (var score in race.Scores)
            {
                if (!race.TrackTimes)
                {
                    score.FinishTime = null;
                    score.ElapsedTime = null;
                }
                else if (score.FinishTime.HasValue)
                {
                    TimeSpan finishTimeOfDay = score.FinishTime.Value.TimeOfDay;
                    if (race.StartTime.HasValue)
                    {
                        var startDate = race.StartTime.Value.Date;
                        var newFinish = startDate + finishTimeOfDay;
                        // If finish is before start, assume it's next day
                        if (newFinish < race.StartTime.Value)
                        {
                            newFinish = newFinish.AddDays(1);
                        }
                        score.FinishTime = newFinish;
                    }
                    else if (race.Date.HasValue)
                    {
                        score.FinishTime = race.Date.Value.Date + finishTimeOfDay;
                    }
                }
            }
        }
    }

    public async Task SaveAsync(RaceWithOptionsViewModel race)
    {
        race.Date = race.Date?.Date;
        // Before anything is saved: the race goes into the regatta after its own save.
        if (race.RegattaId.HasValue
            && await _coreRegattaService.GetRegattaAsync(race.RegattaId.Value) is { } regatta
            && regatta.ClubId != race.ClubId)
        {
            throw new UnauthorizedAccessException("The race's regatta isn't the club's.");
        }
        CleanUpRaceTimes(race);
        await EnsureSeasonExists(race.ClubId, race.Date);
        var fleets = await _coreClubService.GetAllFleets(race.ClubId);
        var series = await _coreSeriesService.GetAllSeriesAsync(race.ClubId, race.Date, false, false);

        // fill in series and fleets
        if (race.SeriesIds != null)
        {
            race.Series = series.Where(s => race.SeriesIds.Contains(s.Id)).ToList();
        }
        if (race.FleetId != default)
        {
            race.Fleet = fleets.Single(f => f.Id == race.FleetId);
            // if a regatta race, give everyone in the fleet a result; a heat, or a team race, has
            // only its own boats
            if (race.RegattaId.HasValue && !race.RaceSetId.HasValue && race.TeamRace == null)
            {
                foreach (var competitor in race.Fleet.Competitors)
                {
                    if (!race.Scores?.Any(s => s.CompetitorId == competitor.Id) ?? false)
                    {
                        race.Scores.Add(new ScoreViewModel
                        {
                            CompetitorId = competitor.Id,
                            Code = "DNC",
                            Race = race.ToModel()
                        });
                    }
                }
            }
        }
        // A scheduled race saved with results has been sailed: a heat is Preliminary until the
        // scorer makes the race final (RaceSet Details); a team race is Raced. Any other state is
        // the scorer's choice and stays.
        if (race.State == RaceState.Scheduled && race.Scores?.Count > 0)
        {
            if (race.RaceSetId.HasValue)
            {
                race.State = RaceState.Preliminary;
            }
            else if (race.TeamRace != null)
            {
                race.State = RaceState.Raced;
            }
        }
        if (race.Order == 0)
        {
            if (race.InitialOrder.HasValue && race.InitialOrder.Value != 0)
            {
                race.Order = race.InitialOrder.Value;
            }
            else
            {
                race.Order = await _coreRaceService.GetNewRaceNumberAsync(
                    race.ClubId,
                    race.FleetId,
                    race.Date,
                    race.RegattaId
                    );
            }
        }
        var raceDto = race.ToDto();
        if ((raceDto.SeriesIds?.Count ?? 0) != (race?.SeriesIds?.Count ?? 0))
        {
            raceDto.SeriesIds = race.SeriesIds;
        }
        if (race.Weather != null)
        {
            var weatherSettings = (await _coreClubService.GetMinimalClub(race.ClubId)).WeatherSettings;
            if (String.IsNullOrWhiteSpace(race.Weather.WindSpeedUnits))
            {
                race.Weather.WindSpeedUnits = weatherSettings?.WindSpeedUnits;
            }
            if (String.IsNullOrWhiteSpace(race.Weather.TemperatureUnits))
            {
                race.Weather.TemperatureUnits = weatherSettings?.TemperatureUnits;
            }
        }

        var weather = _weatherService.GetStandardWeather(race.Weather);

        raceDto.Weather = weather.ToDto();

        var raceId = await _coreRaceService.SaveAsync(raceDto);

        race.Id = raceId;
        if (race.RegattaId.HasValue)
        {
            await _coreRegattaService.AddRaceToRegattaAsync(
                race.ToModel(), race.RegattaId.Value, race.StageSeriesId);
        }
    }

    // Uses race.Series, which SaveAsync fills in. Saving scored those series, which cached
    // their scoring systems, so this normally makes no database queries.
    public async Task<IList<RaceScoreCodeWarning>> GetScoreCodeWarningsAsync(RaceWithOptionsViewModel race)
    {
        var codes = race?.Scores?
            .Select(s => s.Code?.Trim())
            .Where(c => !String.IsNullOrWhiteSpace(c))
            .Distinct(StringComparer.InvariantCultureIgnoreCase)
            .OrderBy(c => c, StringComparer.InvariantCultureIgnoreCase)
            .ToList();
        if (codes == null || codes.Count == 0 || race.Series == null || race.Series.Count == 0)
        {
            return [];
        }

        var systems = await _coreScoringService.GetScoringSystemsFromCacheAsync(race.Series);
        var warnings = new List<RaceScoreCodeWarning>();
        foreach (var series in race.Series.OrderBy(s => s.Name))
        {
            if (!systems.TryGetValue(series.Id, out var system))
            {
                continue;
            }
            var missing = codes.Where(c => !ScoreCodeDefinitions.IsDefined(system, c)).ToList();
            if (missing.Count == 0)
            {
                continue;
            }
            warnings.Add(new RaceScoreCodeWarning
            {
                SeriesId = series.Id,
                SeriesName = series.Name,
                ScoringSystemName = system.Name,
                Codes = missing
            });
        }
        return warnings;
    }


    private async Task EnsureSeasonExists(
        Guid clubId,
        DateTime? raceDate)
    {
        // raceDate should not be null, but creating a season for today
        // shouldn't cause much trouble.

        var dateToUse = raceDate ?? DateTime.UtcNow;
        var seasons = await _coreSeasonService.GetSeasons(clubId);

        if (!seasons.Any(s => s.Start <= raceDate && s.End >= raceDate))
        {
            await CreateSeasonForDate(clubId, dateToUse, seasons);
        }
    }

    private async Task CreateSeasonForDate(
        Guid clubId,
        DateTime dateToUse,
        IEnumerable<Season> existingSeasons)
    {
        var lastSeason = existingSeasons.OrderByDescending(s => s.Start).FirstOrDefault();

        Season newSeason = null;
        //if no seasons exist
        if (lastSeason == null)
        {
            newSeason = new Season
            {
                Start = new DateTime(dateToUse.Year, 1, 1),
                End = new DateTime(dateToUse.Year, 12, 31),
                Name = dateToUse.Year.ToString(CultureInfo.InvariantCulture),
                ClubId = clubId
            };
        }
        else
        {
            int direction = lastSeason.Start < dateToUse ? 1 : -1;
            int yearCounter = direction;
            while (newSeason == null)
            {
                if (lastSeason.Start.AddYears(yearCounter) <= dateToUse
                    && lastSeason.End.AddYears(yearCounter) >= dateToUse)
                {
                    newSeason = new Season
                    {
                        Start = lastSeason.Start.AddYears(yearCounter),
                        End = lastSeason.End.AddYears(yearCounter),
                        ClubId = clubId
                    };
                }

                // move one more, future or past. 
                yearCounter += direction;
            }

            yearCounter -= direction;
            // now, starting at the same place, look for a name. hopefully first try finds it.
            while (string.IsNullOrWhiteSpace(newSeason.Name))
            {
                var proposedName = lastSeason.Start.AddYears(yearCounter).Year
                    .ToString(CultureInfo.InvariantCulture);
                if (!existingSeasons.Any(s => s.Name == proposedName))
                {
                    newSeason.Name = proposedName;
                }
             
                // move one more, future or past. 
                yearCounter += direction;
            }
        }

        EnsureSeasonDatesDoNotOverlap(newSeason, existingSeasons, dateToUse);

        await _coreSeasonService.SaveNew(newSeason);

    }

    private void EnsureSeasonDatesDoNotOverlap(
        Season newSeason,
        IEnumerable<Season> existingSeasons,
        DateTime mustIncludeDate)
    {
        var seasonBefore = existingSeasons.OrderByDescending(s => s.End)
            .FirstOrDefault(s => s.End < mustIncludeDate);
        if (seasonBefore != null)
        {
            newSeason.Start = seasonBefore.End > newSeason.Start ? seasonBefore.End.AddDays(1) : newSeason.Start;
        }

        var seasonAfter = existingSeasons.OrderBy(s => s.Start)
            .FirstOrDefault(s => s.Start > mustIncludeDate);
        if (seasonAfter != null)
        {
            newSeason.End = seasonAfter.Start < newSeason.End ? seasonAfter.Start.AddDays(-1) : newSeason.End;
        }
    }

    public async Task<Season> GetCurrentSeasonAsync(string clubInitials)
    {
        var clubId = await _coreClubService.GetClubId(clubInitials);
        return await _coreRaceService.GetMostRecentRaceSeasonAsync(clubId);
    }

    public async Task<RaceWithOptionsViewModel> FixupRaceWithOptions(
        string clubInitials,
        RaceWithOptionsViewModel race,
        bool includeInactive = false)
    {
        var blankRace = await GetBlankRaceWithOptions(
            clubInitials,
            race.RegattaId,
            race.SeriesIds?.Select(id => (Guid?)id).FirstOrDefault(),
            race.FleetId,
            includeInactive);
        race.ClubId = blankRace.ClubId;
        race.ClubInitials = clubInitials;
        race.Regatta = blankRace.Regatta;
        race.RegattaDateOptions = blankRace.RegattaDateOptions;
        race.ScoreCodeOptions = blankRace.ScoreCodeOptions;
        race.FleetOptions = blankRace.FleetOptions;
        race.CompetitorBoatClassOptions = blankRace.CompetitorBoatClassOptions;
        race.CompetitorOptions = blankRace.CompetitorOptions;
        race.SeriesOptions = race.RegattaId.HasValue
            ? blankRace.SeriesOptions
            : (await GetSeriesOptionsForDateAsync(race.ClubId, race.Date))
                .UnionBy(blankRace.SeriesOptions ?? new List<Series>(), s => s.Id)
                .ToList();
        race.WeatherIconOptions = blankRace.WeatherIconOptions;
        race.UseAdvancedFeatures = blankRace.UseAdvancedFeatures;
        race.EnableHandicapScoring = blankRace.EnableHandicapScoring;
        race.ShowPhrfTotB = blankRace.ShowPhrfTotB;
        race.DefaultPhrfTotB = blankRace.DefaultPhrfTotB;
        await AddCompetitorsToScoresAsync(race);
        await RestorePreviousRaceAsync(race);

        return race;
    }

    // Posted scores only carry ids. The list for the form may be empty, and a race can include
    // a competitor who has since left the fleet, so look them up across the whole club.
    private async Task AddCompetitorsToScoresAsync(RaceWithOptionsViewModel race)
    {
        if (race.Scores == null || race.Scores.Count == 0)
        {
            return;
        }

        var clubCompetitors = (await _coreCompetitorService.GetCompetitorsAsync(race.ClubId, null, true))
            .ToDictionary(c => c.Id);
        race.Scores = race.Scores
            .Where(s => clubCompetitors.ContainsKey(s.CompetitorId))
            .ToList();
        foreach (var score in race.Scores)
        {
            score.Competitor = clubCompetitors[score.CompetitorId];
            score.CodePoints ??= ParseCodePoints(score.CodePointsString);
        }
    }

    private static decimal? ParseCodePoints(string codePoints)
    {
        if (decimal.TryParse(codePoints, out var parsed)
            || decimal.TryParse(codePoints, NumberStyles.Any, CultureInfo.InvariantCulture, out parsed))
        {
            return parsed;
        }
        return null;
    }

    private async Task RestorePreviousRaceAsync(RaceWithOptionsViewModel race)
    {
        if (!race.PreviousRaceId.HasValue)
        {
            return;
        }

        SetPreviousRace(race, await GetClubRaceAsync(race.ClubId, race.PreviousRaceId.Value));
    }
}
