using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using SailScores.Api.Enumerations;
using SailScores.Core.FlatModel;
using SailScores.Core.Model;
using SailScores.Core.Scoring;
using SailScores.Core.Scoring.RaceSets;
using SailScores.Core.Scoring.Systems;
using SailScores.Core.Scoring.TeamRacing;
using SailScores.Core.Utility;
using SailScores.Database;
using SailScores.Core.Mapping;
using dbObj = SailScores.Database.Entities;

namespace SailScores.Core.Services
{
    public class SeriesService : ISeriesService
    {
        private readonly IScoringCalculatorFactory _scoringCalculatorFactory;
        private readonly IScoringService _scoringService;
        private readonly IHandicapService _handicapService;
        private readonly IConversionService _converter;
        // One of the club settings' speed unit options.
        private const string DefaultWindSpeedUnits = "knots";
        private readonly IForwarderService _forwarderService;
        private readonly IDbObjectBuilder _dbObjectBuilder;
        private readonly ISailScoresContext _dbContext;
        private readonly IMemoryCache _cache;
        private readonly IIndexNowService _indexNowService;
        private readonly ILogger<SeriesService> _logger;

        public SeriesService(
            IScoringCalculatorFactory scoringCalculatorFactory,
            IScoringService scoringService,
            IHandicapService handicapService,
            IForwarderService forwarderService,
            IConversionService converter,
            IDbObjectBuilder dbObjBuilder,
            ISailScoresContext dbContext,
            IMemoryCache cache,
            IIndexNowService indexNowService,
            ILogger<SeriesService> logger = null)
        {
            _scoringCalculatorFactory = scoringCalculatorFactory;
            _scoringService = scoringService;
            _handicapService = handicapService;
            _forwarderService = forwarderService;
            _converter = converter;
            _dbObjectBuilder = dbObjBuilder;
            _dbContext = dbContext;
            _cache = cache;
            _indexNowService = indexNowService;
            _logger = logger;
        }

        public async Task<IList<Series>> GetAllSeriesAsync(
            Guid clubId,
            DateTime? date,
            bool includeRegatta,
            bool includeSummary)
        {
            var seriesQuery = SeriesWithRaces(clubId, includeRegatta)
                .Where(s => date == null ||
                    (s.Season.Start <= date && s.Season.End >= date));

            // Apply date restriction filtering
            if (date.HasValue)
            {
                var dateOnly = DateOnly.FromDateTime(date.Value);
                seriesQuery = seriesQuery.Where(s =>
                    // Either not date restricted
                    (s.DateRestricted != true) ||
                    // Or date restricted and date falls within enforced range
                    (s.DateRestricted == true && 
                     s.EnforcedStartDate != null && 
                     s.EnforcedEndDate != null &&
                     s.EnforcedStartDate <= dateOnly && 
                     s.EnforcedEndDate >= dateOnly));
            }

            if (!includeSummary) {
                seriesQuery = seriesQuery.Where(s => s.Type != dbObj.SeriesType.Summary);
            }
                
            var series = await seriesQuery
                .OrderBy(s => s.Name)
                .AsSplitQuery()
                .ToListAsync().ConfigureAwait(false);

            var returnObj = series.ToModelGraph();
            return returnObj;
        }

        public async Task<IList<Series>> GetSeriesInSeasonAsync(
            Guid clubId,
            Guid seasonId,
            bool includeRegatta)
        {
            var series = await SeriesWithRaces(clubId, includeRegatta)
                .Where(s => s.Season.Id == seasonId)
                .OrderBy(s => s.Name)
                .AsSplitQuery()
                .ToListAsync().ConfigureAwait(false);

            return series.ToModelGraph();
        }

        private IQueryable<dbObj.Series> SeriesWithRaces(Guid clubId, bool includeRegatta)
        {
            IQueryable<dbObj.Series> seriesQuery = _dbContext
                .Clubs
                .Where(c => c.Id == clubId)
                .SelectMany(c => c.Series)
                .Include(s => s.Season)
                .Include(s => s.RaceSeries)
                    .ThenInclude(rs => rs.Race)
                    .ThenInclude(r => r.Fleet)
                .Include(s => s.ChildLinks);

            if (!includeRegatta)
            {
                var regattaSeriesIds = _dbContext.Regattas
                    .Where(r => r.ClubId == clubId)
                    .SelectMany(r => r.RegattaSeries)
                    .Select(rs => rs.SeriesId);
                seriesQuery = seriesQuery.Where(s => !regattaSeriesIds.Contains(s.Id));
            }
            return seriesQuery;
        }

        public async Task<Series> GetOneSeriesAsync(Guid seriesId)
        {
            var seriesDb = await _dbContext
                .Series
                .Include(s => s.Season)
                .Include(s => s.ChildLinks)
                .Include(s => s.SeriesResultsTemplate)
                    .ThenInclude(t => t.CustomFields)
                .Include(s => s.SeriesResultsTemplate)
                    .ThenInclude(t => t.ScoreCodes)
                .AsSingleQuery()
                .FirstOrDefaultAsync(c => c.Id == seriesId)
                .ConfigureAwait(false);

            var fullSeries = seriesDb.ToModelGraph();
            if (fullSeries != null)
            {
                // If series doesn't have a template, load the club's default template
                if (fullSeries.SeriesResultsTemplateId == null)
                {
                    var club = await _dbContext.Clubs
                        .FirstOrDefaultAsync(c => c.Id == seriesDb.ClubId)
                        .ConfigureAwait(false);

                    // Determine if this series is part of a regatta
                    bool isRegattaSeries = seriesDb.Type.HasValue && seriesDb.Type.Value == dbObj.SeriesType.Regatta;
                    if (!isRegattaSeries)
                    {
                        // Also check if series is linked to a regatta via RegattaSeries
                        isRegattaSeries = await _dbContext.RegattaSeries
                            .AnyAsync(rs => rs.SeriesId == seriesDb.Id)
                            .ConfigureAwait(false);
                    }

                    Guid? defaultTemplateId = isRegattaSeries
                        ? club?.DefaultRegattaSeriesResultsTemplateId
                        : seriesDb.Type == dbObj.SeriesType.Summary
                            ? club?.DefaultSummarySeriesResultsTemplateId ?? club?.DefaultSeriesResultsTemplateId
                            : club?.DefaultSeriesResultsTemplateId;

                    if (defaultTemplateId.HasValue)
                    {
                        var defaultTemplate = await _dbContext.SeriesResultsTemplates
                            .Include(t => t.CustomFields)
                            .Include(t => t.ScoreCodes)
                            .AsSplitQuery()
                            .FirstOrDefaultAsync(t => t.Id == defaultTemplateId.Value)
                            .ConfigureAwait(false);
                        fullSeries.SeriesResultsTemplate = defaultTemplate.ToModel();
                    }
                }

                // populate parentSeriesIds and ParentSeries
                var parentSeriesDb = await _dbContext.Series
                    .Include(s => s.Season)
                    .Where(s => s.ChildLinks.Any(l => l.ChildSeriesId == seriesDb.Id))
                    .ToListAsync()
                    .ConfigureAwait(false);
                fullSeries.ParentSeriesIds = parentSeriesDb.Select(s => s.Id).ToList();
                fullSeries.ParentSeries = parentSeriesDb.ToModelGraph();

                var flatResults = await GetHistoricalResults(fullSeries)
                    .ConfigureAwait(false);
                if (flatResults == null)
                {
                    await UpdateSeriesResults(seriesDb.Id, seriesDb.UpdatedBy)
                        .ConfigureAwait(false);
                    flatResults = await GetHistoricalResults(fullSeries)
                        .ConfigureAwait(false);
                }
                fullSeries.FlatResults = flatResults;

                if (flatResults.NumberOfSailedRaces == 0)
                {
                    flatResults.NumberOfSailedRaces = flatResults.Races
                        .Count(r => (r.State ?? RaceState.Raced) == RaceState.Raced
                                     || r.State == RaceState.Preliminary);
                }

                if (await IsPartOfRegatta(seriesDb.Id))
                {
                    fullSeries.PreferAlternativeSailNumbers = await DoesRegattaPrefersAltSailNumbers(seriesDb.Id);
                }
            }
            return fullSeries;
        }

        private async Task<bool> IsPartOfRegatta(Guid seriesId)
        {
            return await _dbContext.Regattas
                .SelectMany(r => r.RegattaSeries)
                .AnyAsync(rs => rs.SeriesId == seriesId);
        }

        private async Task<bool> DoesRegattaPrefersAltSailNumbers(Guid seriesId)
        {
            return await _dbContext.Regattas
                .Where(r => r.RegattaSeries.Any( rs => rs.SeriesId == seriesId))
                .Select(r => r.PreferAlternateSailNumbers)
                .FirstOrDefaultAsync() ?? false;
        }

        public async Task UpdateSeriesResults(
            Guid seriesId,
            String updatedBy,
            bool calculateParents = true)
        {
            var dbSeries = await _dbContext
                .Series
                .Include(s => s.ChildLinks)
                .Include(s => s.RaceSeries)
                    .ThenInclude(rs => rs.Race)
                        .ThenInclude(r => r.Weather)
                .Include(s => s.RaceSeries)
                    .ThenInclude(rs => rs.Race)
                        .ThenInclude(r => r.Scores)
                    .Include(s => s.Season)
                    .AsSplitQuery()
                .SingleAsync(s => s.Id == seriesId)
                .ConfigureAwait(false);

            if (dbSeries.ResultsLocked ?? false)
            {
                return;
            }

            await PopulateSummaryValues(dbSeries);
            var fullSeries = dbSeries.ToModelGraph();
            fullSeries.UpdatedBy = updatedBy;
            try
            {
                await CalculateScoresAsync(fullSeries)
                    .ConfigureAwait(false);
            }
            catch (UnsupportedScoringCalculatorException ex)
            {
                // The scoring system comes from a newer build sharing this database. Keep the
                // results it saved rather than replacing them with something wrong.
                _logger?.LogWarning(ex,
                    "Series {SeriesId} not recalculated: its scoring system's calculator is unsupported.",
                    seriesId);
                return;
            }
            dbSeries.UpdatedDate = DateTime.UtcNow;
            SetRaceSetPlaces(dbSeries, fullSeries);

            var teamSetup = await GetTeamSetupAsync(fullSeries)
                .ConfigureAwait(false);
            await SaveHistoricalResults(fullSeries, teamSetup)
                .ConfigureAwait(false);

            await SaveChartData(fullSeries)
                .ConfigureAwait(false);

            if (teamSetup != null)
            {
                await UpdateStagesCarryingForward(seriesId, updatedBy)
                    .ConfigureAwait(false);
            }

            // Notify search engines about the series update
            await NotifyIndexNow(dbSeries.ClubId, seriesId)
                .ConfigureAwait(false);

            if(calculateParents)
            {
                var parentSeries = await _dbContext.Series
                    .Include(s => s.ChildLinks)
                    .Where(s => s.ChildLinks.Any(l => l.ChildSeriesId == dbSeries.Id))
                    .ToListAsync()
                    .ConfigureAwait(false);
                if (parentSeries != null)
                {
                    foreach (var parent in parentSeries)
                    {
                        await UpdateSeriesResults(parent.Id, updatedBy)
                            .ConfigureAwait(false);
                    }
                }

            }
        }

        public async Task UpdateParentSeriesResults(
            Guid seriesId,
            String updatedBy)
        {

            var parentSeries = await _dbContext.Series
                .Include(s => s.ChildLinks)
                .Where(s => s.ChildLinks.Any(l => l.ChildSeriesId == seriesId))
                .ToListAsync()
                .ConfigureAwait(false);
            if (parentSeries != null)
            {
                foreach (var parent in parentSeries)
                {
                    await UpdateSeriesResults(parent.Id, updatedBy)
                        .ConfigureAwait(false);
                }
            }
        }

        private async Task PopulateSummaryValues(
            dbObj.Series dbSeries,
            int level = 0)
        {
            if (dbSeries.Type == dbObj.SeriesType.Summary)
            {
                await PopulateSummaryForSummarySeries(dbSeries, level).ConfigureAwait(false);
            }
            else
            {
                await PopulateSummaryForRegularSeries(dbSeries).ConfigureAwait(false);
            }
        }

        private async Task PopulateSummaryForSummarySeries(dbObj.Series dbSeries, int level)
        {
            if (dbSeries.ChildLinks == null || !dbSeries.ChildLinks.Any())
            {
                dbSeries.RaceCount = null;
                dbSeries.StartDate = null;
                dbSeries.EndDate = null;
                return;
            }

            var childIds = dbSeries.ChildLinks.Select(l => l.ChildSeriesId).ToList();
            var allChildSeries = await _dbContext.Series
                .Include(s => s.ChildLinks)
                .Include(s => s.RaceSeries)
                .ThenInclude(rs => rs.Race)
                .Where(s => childIds.Contains(s.Id))
                .AsSplitQuery()
                .ToListAsync()
                .ConfigureAwait(false);

            foreach (var childSeries in allChildSeries)
            {
                await PopulateChildSummaryValues(childSeries, level).ConfigureAwait(false);
            }

            dbSeries.RaceCount = allChildSeries.Sum(s => s.RaceCount);
            dbSeries.StartDate = allChildSeries.Min(s => s.StartDate);
            dbSeries.EndDate = allChildSeries.Max(s => s.EndDate);
        }

        private async Task PopulateChildSummaryValues(dbObj.Series childSeries, int level)
        {
            if (childSeries.Type == dbObj.SeriesType.Summary && level < 10)
            {
                await PopulateSummaryValues(childSeries, level + 1).ConfigureAwait(false);
            }
            if (childSeries.Type != dbObj.SeriesType.Summary &&
                (childSeries.RaceCount == null || childSeries.StartDate == null || childSeries.EndDate == null))
            {
                childSeries.RaceCount = childSeries.RaceSeries.Count();
                var minDate = childSeries.RaceSeries.Select(rs => rs.Race).Min(r => r.Date);
                var maxDate = childSeries.RaceSeries.Select(rs => rs.Race).Max(r => r.Date);
                childSeries.StartDate = GetDateOnlyFromNullableDate(minDate);
                childSeries.EndDate = GetDateOnlyFromNullableDate(maxDate);

                // If the series is date restricted, prefer the enforced dates
                if (childSeries.DateRestricted == true)
                {
                    if (childSeries.EnforcedStartDate.HasValue)
                    {
                        childSeries.StartDate = childSeries.EnforcedStartDate;
                    }
                    if (childSeries.EnforcedEndDate.HasValue)
                    {
                        childSeries.EndDate = childSeries.EnforcedEndDate;
                    }
                }
            }
        }

        private DateOnly? GetDateOnlyFromNullableDate(DateTime? nullableDateTime)
        {
            return nullableDateTime.HasValue ?
                DateOnly.FromDateTime(nullableDateTime.Value) :
                (DateOnly?)null;
        }

        private async Task PopulateSummaryForRegularSeries(dbObj.Series dbSeries)
        {
            var raceIds = dbSeries.RaceSeries.Select(rs => rs.RaceId);
            var races = _dbContext.Races.Where(r => raceIds.Any(r2 => r2 == r.Id));
            dbSeries.RaceCount = await races.CountAsync().ConfigureAwait(false);
            dbSeries.StartDate = await races.MinAsync(r => r.Date.HasValue ? DateOnly.FromDateTime(r.Date.Value) : (DateOnly?)null).ConfigureAwait(false);
            dbSeries.EndDate = await races.MaxAsync(r => r.Date.HasValue ? DateOnly.FromDateTime(r.Date.Value) : (DateOnly?)null).ConfigureAwait(false);

            // If the series has date restrictions, use the enforced dates instead of calculated ones
            if (dbSeries.DateRestricted == true)
            {
                if (dbSeries.EnforcedStartDate.HasValue)
                {
                    dbSeries.StartDate = dbSeries.EnforcedStartDate;
                }
                if (dbSeries.EnforcedEndDate.HasValue)
                {
                    dbSeries.EndDate = dbSeries.EnforcedEndDate;
                }
            }
        }

        private async Task CalculateScoresAsync(Series fullSeries)
        {
            await CalculateScoresAsync(fullSeries, true)
                .ConfigureAwait(false);
        }

        private async Task CalculateScoresAsync(Series fullSeries,
            bool initial)
        {
            fullSeries.ScoringSystem = await _scoringService.GetScoringSystemFromCacheAsync(
                fullSeries)
                .ConfigureAwait(false);

            if (LinearHighPoint.IsBoatOfTheYear(fullSeries.ScoringSystem)
                && (fullSeries.Type != SeriesType.Summary
                    || fullSeries.SummaryRollupMode != SummaryRollupMode.ChildScoreAsRace))
            {
                throw new InvalidOperationException("BOTY must be a summary scored by child division series scores.");
            }

            // For import-mode summary series, populate races BEFORE building handicap lookup
            if (initial && fullSeries.Type == SeriesType.Summary
                && fullSeries.SummaryRollupMode == SummaryRollupMode.ChildRaces)
            {
                await AddChildSeriesAsSeries(fullSeries).ConfigureAwait(false);
            }

            var handicapSystem = await _handicapService
                .GetEffectiveHandicapSystemAsync(fullSeries)
                .ConfigureAwait(false);

            IScoringCalculator calculator;
            if (handicapSystem != null)
            {
                fullSeries.HandicapSystem = handicapSystem;
                var handicapLookup = await _handicapService
                    .BuildHandicapLookupAsync(fullSeries, handicapSystem.Id)
                    .ConfigureAwait(false);
                calculator = await _scoringCalculatorFactory
                    .CreateScoringCalculatorAsync(fullSeries.ScoringSystem, handicapSystem, handicapLookup)
                    .ConfigureAwait(false);
            }
            else
            {
                calculator = await _scoringCalculatorFactory
                    .CreateScoringCalculatorAsync(fullSeries.ScoringSystem)
                    .ConfigureAwait(false);
            }

            if (initial)
            {

                if (fullSeries.Type == SeriesType.Summary)
                {
                    if (fullSeries.SummaryRollupMode != SummaryRollupMode.ChildRaces)
                    {
                        await AddChildSeriesAsRaces(fullSeries).ConfigureAwait(false);
                    }
                    // else: AddChildSeriesAsSeries already called above before handicap lookup
                }
                else  // non-summary series.
                {
                    fullSeries.Races = fullSeries.Races.Where(r => r != null).ToList();
                }
            }
            await PopulateCompetitorsAsync(fullSeries)
                .ConfigureAwait(false);
            await PopulateRaceSetsAsync(fullSeries)
                .ConfigureAwait(false);

            var results = calculator.CalculateResults(fullSeries);
            fullSeries.Results = results;

            // saw one instance when results weren't sorted. Having trouble reproducing that.
        }

        // Stores each boat's RaceSet place on the score it was scored on, for competitor stats,
        // in the heats of this series' own RaceSets (a summary's RaceSets belong to its child
        // series, which write them). A boat scored by place in its RaceSet's column gets its
        // RaceSet place; a calculator that scores heats as races gives each heat place. Every
        // other heat score is cleared: a promoted boat's lower heat, codes and redress.
        private static void SetRaceSetPlaces(dbObj.Series dbSeries, Series series)
        {
            var ownRaceSetIds = (series.RaceSets ?? [])
                .Where(rs => rs.SeriesId == dbSeries.Id)
                .Select(rs => rs.Id)
                .ToHashSet();
            if (ownRaceSetIds.Count == 0)
            {
                return;
            }
            var columns = (series.Results?.Races ?? [])
                .OfType<RaceSetColumn>()
                .ToDictionary(c => c.RaceSetId.Value);
            var placesByScoreId = columns.Values
                .SelectMany(c => c.Scores)
                .Where(s => s.PresetScoreValue.HasValue && s.Place > 0)
                .ToDictionary(s => s.Id, s => s.Place);

            foreach (var race in dbSeries.RaceSeries.Select(rs => rs.Race))
            {
                if (race?.RaceSetId is not Guid raceSetId || !ownRaceSetIds.Contains(raceSetId))
                {
                    continue;
                }
                bool hasColumn = columns.ContainsKey(raceSetId);
                foreach (var score in race.Scores ?? [])
                {
                    var place = RaceSetPlace(score, hasColumn, placesByScoreId);
                    if (score.RaceSetPlace != place)
                    {
                        score.RaceSetPlace = place;
                    }
                }
            }
        }

        // The place from the RaceSet's column when it has one; otherwise (heats scored as races)
        // the heat place of a result without a code.
        private static int? RaceSetPlace(dbObj.Score score, bool hasColumn, Dictionary<Guid, int?> placesByScoreId)
        {
            if (hasColumn)
            {
                return placesByScoreId.GetValueOrDefault(score.Id);
            }
            return String.IsNullOrWhiteSpace(score.Code) && score.Place > 0 ? score.Place : null;
        }

        // The RaceSets of the series' races (a summary's come from its child series), so
        // scoring knows how each RaceSet's heats are scored.
        private async Task PopulateRaceSetsAsync(Series series)
        {
            var raceSetIds = (series.Races ?? new List<Race>())
                .Where(r => r?.RaceSetId != null)
                .Select(r => r.RaceSetId.Value)
                .Distinct()
                .ToList();
            if (raceSetIds.Count == 0)
            {
                series.RaceSets = new List<RaceSet>();
                return;
            }
            var dbRaceSets = await _dbContext.RaceSets
                .Where(rs => raceSetIds.Contains(rs.Id))
                .OrderBy(rs => rs.Number)
                .AsNoTracking()
                .ToListAsync()
                .ConfigureAwait(false);
            series.RaceSets = dbRaceSets.Select(RaceSetService.ToModelWithoutRaces).ToList();
        }

        private async Task AddChildSeriesAsSeries(Series fullSeries)
        {
            // Child discards are only needed to keep them; they come from each child's saved
            // results, so children must be scored before the summary (as they already are).
            var discardMethod = fullSeries.ScoringSystem?.EffectiveDiscardMethod;
            var keepChildDiscards = discardMethod == DiscardMethod.PreserveChildSeriesDiscards
                || discardMethod == DiscardMethod.ChildSeriesDiscardsOrPattern;

            var childIds = fullSeries.ChildrenSeriesIds.ToList();
            var dbChildren = await LoadChildSeriesAsync(childIds).ConfigureAwait(false);
            var childResults = keepChildDiscards
                ? await GetHistoricalResultsAsync(fullSeries.ClubId, childIds).ConfigureAwait(false)
                : null;

            // Get all the races in any child series
            var tempRaceList = new List<Race>();
            foreach (var childSeries in dbChildren)
            {
                var childRaces = childSeries.RaceSeries.Select(rs => rs.Race).ToModelGraph();
                var childDiscards = keepChildDiscards
                    ? GetDiscardedCompetitorIdsByRace(childResults.GetValueOrDefault(childSeries.Id))
                    : null;
                foreach (var race in childRaces)
                {
                    race.SourceChildSeriesId = childSeries.Id;
                    if (childDiscards != null)
                    {
                        race.CompetitorIdsDiscardedInChild =
                            childDiscards.TryGetValue(race.Id, out var competitorIds)
                                ? competitorIds
                                : new HashSet<Guid>();
                    }
                }
                tempRaceList.AddRange(childRaces);
            }

            fullSeries.Races = tempRaceList;
        }

        // Child series with their races, scores and weather, in childIds order, in one
        // (split) query. Ids with no series are skipped.
        private async Task<List<dbObj.Series>> LoadChildSeriesAsync(IList<Guid> childIds)
        {
            var children = await _dbContext
                .Series
                .Include(s => s.Season)
                .Include(s => s.RaceSeries)
                    .ThenInclude(rs => rs.Race)
                        .ThenInclude(r => r.Scores)
                .Include(s => s.RaceSeries)
                    .ThenInclude(rs => rs.Race)
                        .ThenInclude(r => r.Weather)
                .AsSplitQuery()
                .Where(s => childIds.Contains(s.Id))
                .ToListAsync()
                .ConfigureAwait(false);
            var byId = children.ToDictionary(s => s.Id);
            return childIds
                .Where(byId.ContainsKey)
                .Select(id => byId[id])
                .ToList();
        }

        // Race id => ids of competitors whose score in that race the series discarded.
        private static Dictionary<Guid, ISet<Guid>> GetDiscardedCompetitorIdsByRace(
            FlatResults results)
        {
            var returnValue = new Dictionary<Guid, ISet<Guid>>();
            foreach (var competitorScores in results?.CalculatedScores ?? Enumerable.Empty<FlatSeriesScore>())
            {
                foreach (var score in competitorScores.Scores?.Where(s => s.Discard)
                    ?? Enumerable.Empty<FlatCalculatedScore>())
                {
                    if (!returnValue.TryGetValue(score.RaceId, out var competitorIds))
                    {
                        competitorIds = new HashSet<Guid>();
                        returnValue[score.RaceId] = competitorIds;
                    }
                    competitorIds.Add(competitorScores.CompetitorId);
                }
            }
            return returnValue;
        }

        private async Task AddChildSeriesAsRaces(Series fullSeries)
        {
            // Get the results of each child series as a race.
            var childIds = fullSeries.ChildrenSeriesIds.ToList();
            var dbChildren = await LoadChildSeriesAsync(childIds).ConfigureAwait(false);
            var childResults = await GetHistoricalResultsAsync(fullSeries.ClubId, childIds)
                .ConfigureAwait(false);

            var tempRaceList = new List<Race>();
            var children = new List<(SeriesAsRace Race, Series Child)>();
            foreach (var childSeries in dbChildren)
            {
                var domainObject = childSeries.ToModelGraph();
                var race = new SeriesAsRace(
                    domainObject,
                    childResults.GetValueOrDefault(childSeries.Id),
                    fullSeries.SummaryRollupMode,
                    fullSeries.IncludeUnrankedChildScores);
                tempRaceList.Add(race);
                children.Add((race, domainObject));
            }

            if (fullSeries.SummaryRollupMode == SummaryRollupMode.ChildScoreAsRace)
            {
                await AddAbsentCompetitorScoresAsync(children).ConfigureAwait(false);
            }

            fullSeries.Races = tempRaceList;
        }

        // Competitors with no score from a child series get the score they would have had
        // there for missing every race, from the child's own scoring system and competitors.
        // Without one, the summary's own default (DNC) applies. Recalculates the children
        // without saving anything, loading their systems and competitors for all at once.
        private async Task AddAbsentCompetitorScoresAsync(
            IList<(SeriesAsRace Race, Series Child)> children)
        {
            var competitorIds = children
                .SelectMany(c => c.Race.Scores)
                .Select(s => s.CompetitorId)
                .Distinct()
                .ToList();

            // A summary child's races aren't loaded here.
            var regularChildren = children
                .Where(c => c.Child.Type != SeriesType.Summary)
                .ToList();
            if (regularChildren.Count == 0)
            {
                return;
            }
            var systems = await _scoringService
                .GetScoringSystemsFromCacheAsync(regularChildren.Select(c => c.Child).ToList())
                .ConfigureAwait(false);
            var scorable = regularChildren
                .Where(c => systems.ContainsKey(c.Child.Id))
                .ToList();
            foreach (var (_, child) in scorable)
            {
                child.ScoringSystem = systems[child.Id];
                child.Races = child.Races.Where(r => r != null).ToList();
            }
            await PopulateCompetitorsAsync(scorable.Select(c => c.Child).ToList())
                .ConfigureAwait(false);

            foreach (var (race, child) in scorable)
            {
                // Handicaps don't matter: the absent competitor has no times, and the other
                // competitors' counts are the same either way.
                var calculator = await _scoringCalculatorFactory
                    .CreateScoringCalculatorAsync(child.ScoringSystem)
                    .ConfigureAwait(false);
                if (calculator.CalculateAbsentCompetitorScore(child) is decimal absentScore)
                {
                    race.AddAbsentCompetitorScores(competitorIds, absentScore);
                }
            }
        }

        public async Task<Series> CalculateWhatIfScoresAsync(
            Guid seriesId,
            Guid scoringSystemId,
            int discards,
            Decimal? participationPercent)
        {
            var dbSeries = await _dbContext
                .Series
                .Include(s => s.RaceSeries)
                    .ThenInclude(rs => rs.Race)
                        .ThenInclude(r => r.Weather)
                .Include(s => s.RaceSeries)
                    .ThenInclude(rs => rs.Race)
                        .ThenInclude(r => r.Scores)
                    .Include(s => s.Season)
                    .AsSplitQuery()
                .SingleAsync(s => s.Id == seriesId)

                .ConfigureAwait(false);

            var fullSeries = dbSeries.ToModelGraph();
            // if a non-default scoring system is specified, use it.
            fullSeries.ScoringSystemId = scoringSystemId != default ? scoringSystemId : fullSeries.ScoringSystemId;
            fullSeries.ScoringSystem = await _scoringService.GetScoringSystemAsync(
                fullSeries.ScoringSystemId.Value)
                .ConfigureAwait(false);

            var discardsToUse = discards > 0 ? discards : 0;
            // upper bound on discards for safety.
            discardsToUse = Math.Min(discardsToUse, 100);

            // if down to one race, then no discards.
            var sb = new System.Text.StringBuilder();
            sb.Append("0,");
            for (int i = 1; i <= discardsToUse; i++)
            {
                sb.Append(i);
                sb.Append(",");
            }
            fullSeries.ScoringSystem.EffectiveDiscardPattern = sb.ToString();
            // The chosen discard count is for the whole series.
            fullSeries.ScoringSystem.EffectiveDiscardMethod = DiscardMethod.RaceCountPattern;
            fullSeries.ScoringSystem.EffectiveParticipationPercent = participationPercent ??
                fullSeries.ScoringSystem.EffectiveParticipationPercent;
            var calculator = await _scoringCalculatorFactory
                .CreateScoringCalculatorAsync(fullSeries.ScoringSystem)
                .ConfigureAwait(false);

            fullSeries.Races = fullSeries.Races.Where(r => r != null).ToList();
            await PopulateCompetitorsAsync(fullSeries)
                .ConfigureAwait(false);
            await PopulateRaceSetsAsync(fullSeries)
                .ConfigureAwait(false);

            var results = calculator.CalculateResults(fullSeries);
            fullSeries.Results = results;
            fullSeries.FlatResults = FlattenResults(fullSeries);
            return fullSeries;
        }

        public async Task<Series> GetSeriesDetailsAsync(
            string clubInitials,
            string seasonName,
            string seriesUrlName)
        {
            var club = await _dbContext.Clubs
                .Where(c =>
                   c.Initials == clubInitials
                ).SingleAsync()
                .ConfigureAwait(false);
            var clubId = club.Id;
            var seriesId = await _dbContext
                .Series
                .Where(s =>
                    s.ClubId == clubId
                        && s.UrlName == seriesUrlName
                        && s.Season.UrlName == seasonName)
                .Select(s => s.Id)
                .FirstOrDefaultAsync()
                .ConfigureAwait(false);
            if(seriesId == default)
            {
                return null;
            }

            var fullSeries = await GetOneSeriesAsync(seriesId)
                .ConfigureAwait(false);

            // get the current version of the competitors, so we can get current sail number.
            var competitorUrlNamesById = await _dbContext.Competitors
                .Where(c => c.ClubId == clubId
                    && c.UrlName != null)
                .ToDictionaryAsync(c => c.Id, c => c.UrlName)
                .ConfigureAwait(false);
            foreach (var comp in fullSeries.FlatResults.Competitors)
            {
                comp.UrlName = competitorUrlNamesById.ContainsKey(comp.Id) 
                    ? competitorUrlNamesById[comp.Id]
                    : UrlUtility.GetUrlName(comp.SailNumber);
            }
            return fullSeries;
        }

        private async Task LocalizeFlatResults(FlatResults flatResults, Guid clubId)
        {
            LocalizeFlatResults(flatResults, await GetWeatherSettingsAsync(clubId)
                .ConfigureAwait(false));
        }

        private Task<dbObj.WeatherSettings> GetWeatherSettingsAsync(Guid clubId)
        {
            return _dbContext.Clubs
                .Where(c => c.Id == clubId)
                .Select(c => c.WeatherSettings)
                .SingleOrDefaultAsync();
        }

        private void LocalizeFlatResults(FlatResults flatResults, dbObj.WeatherSettings settings)
        {
            if (settings == null)
            {
                return;
            }
            // Clubs that never chose units have settings with none; knots, as competitor pages assume.
            var windSpeedUnits = String.IsNullOrWhiteSpace(settings.WindSpeedUnits)
                ? DefaultWindSpeedUnits
                : settings.WindSpeedUnits;
            foreach (var race in flatResults.Races)
            {
                race.WindSpeed =
                    _converter.Convert(
                     race.WindSpeedMeterPerSecond,
                     _converter.MeterPerSecond,
                     windSpeedUnits)?.ToString("N0");
                race.WindGust =
                     _converter.Convert(
                         race.WindGustMeterPerSecond,
                         _converter.MeterPerSecond,
                         windSpeedUnits)?.ToString("N0");
                race.WindSpeedUnits = windSpeedUnits;
            }
        }

        // The team racing stages being rescored because a stage they carry results from
        // changed, so a loop of stages carrying from each other stops.
        private readonly HashSet<Guid> _rescoringCarried = new();

        // Team racing: a stage whose results carry forward into later stages rescores them.
        private async Task UpdateStagesCarryingForward(Guid seriesId, string updatedBy)
        {
            var carrying = await _dbContext.TeamStages
                .Where(s => s.CarryForwardFromSeriesId == seriesId && s.SeriesId != seriesId)
                .Select(s => s.SeriesId)
                .ToListAsync()
                .ConfigureAwait(false);
            _rescoringCarried.Add(seriesId);
            try
            {
                foreach (var stageId in carrying.Where(id => !_rescoringCarried.Contains(id)))
                {
                    await UpdateSeriesResults(stageId, updatedBy).ConfigureAwait(false);
                }
            }
            finally
            {
                _rescoringCarried.Remove(seriesId);
            }
        }

        // Team racing: the teams, each race's sides and flight, and the boats with a result in
        // each race, for the team step. Null for a system that doesn't score matches.
        private async Task<TeamSetup> GetTeamSetupAsync(Series series)
        {
            if (ScoringCalculatorRegistry.Get(series.ScoringSystem?.CalculatorType).RaceStructure
                != RaceStructure.Matches)
            {
                return null;
            }
            var races = (series.Races ?? []).Where(r => r != null).ToList();
            var raceIds = races.Select(r => r.Id).ToList();
            var raceTeams = await _dbContext.RaceTeams
                .Where(rt => raceIds.Contains(rt.RaceId))
                .AsNoTracking()
                .ToListAsync()
                .ConfigureAwait(false);
            var flights = await _dbContext.Races
                .Where(r => raceIds.Contains(r.Id))
                .Select(r => new { r.Id, r.Flight })
                .ToDictionaryAsync(r => r.Id, r => r.Flight)
                .ConfigureAwait(false);

            var regattaIds = await _dbContext.RegattaSeries
                .Where(rs => rs.SeriesId == series.Id)
                .Select(rs => rs.RegattaId)
                .ToListAsync()
                .ConfigureAwait(false);
            var sideTeamIds = raceTeams.Select(rt => rt.TeamId).Distinct().ToList();
            var teams = await _dbContext.Teams
                .Where(t => regattaIds.Contains(t.RegattaId) || sideTeamIds.Contains(t.Id))
                .Include(t => t.Members)
                .AsNoTracking()
                .ToListAsync()
                .ConfigureAwait(false);

            // The stage's settings, penalties, and the earlier stage's saved races when results
            // carry forward.
            var stage = await _dbContext.TeamStages
                .AsNoTracking()
                .SingleOrDefaultAsync(s => s.SeriesId == series.Id)
                .ConfigureAwait(false);
            var penalties = await _dbContext.TeamPenalties
                .Where(p => p.SeriesId == series.Id)
                .AsNoTracking()
                .ToListAsync()
                .ConfigureAwait(false);
            Guid? carriedFromId = null;
            string carriedFromName = null;
            IReadOnlyList<FlatTeamRace> carriedRaces = [];
            if (stage?.CarryForwardFromSeriesId is Guid sourceId && sourceId != series.Id)
            {
                carriedFromId = sourceId;
                carriedFromName = await _dbContext.Series
                    .Where(s => s.Id == sourceId)
                    .Select(s => s.Name)
                    .SingleOrDefaultAsync()
                    .ConfigureAwait(false);
                var saved = await _dbContext.HistoricalResults
                    .Where(r => r.SeriesId == sourceId && r.IsCurrent)
                    .Select(r => r.Results)
                    .FirstOrDefaultAsync()
                    .ConfigureAwait(false);
                if (!String.IsNullOrWhiteSpace(saved))
                {
                    carriedRaces = Newtonsoft.Json.JsonConvert.DeserializeObject<FlatResults>(saved)?
                        .Teams?.Races?.ToList() ?? [];
                }
            }

            var sides = new Dictionary<Guid, RaceSides>();
            foreach (var group in raceTeams.GroupBy(rt => rt.RaceId))
            {
                sides[group.Key] = new RaceSides(
                    group.FirstOrDefault(rt => rt.Side == TeamSide.Port)?.TeamId,
                    group.FirstOrDefault(rt => rt.Side == TeamSide.Starboard)?.TeamId,
                    flights.GetValueOrDefault(group.Key));
            }

            return new TeamSetup
            {
                Teams = teams.Select(t => new Team
                {
                    Id = t.Id,
                    ClubId = t.ClubId,
                    RegattaId = t.RegattaId,
                    Name = t.Name,
                    ShortName = t.ShortName,
                    Order = t.Order,
                    MemberIds = (t.Members ?? []).Select(m => m.CompetitorId).ToList()
                }).ToList(),
                Sides = sides,
                Entries = races.ToDictionary(
                    r => r.Id,
                    r => (IReadOnlyCollection<Guid>)(r.Scores ?? [])
                        .Select(s => s.CompetitorId)
                        .Distinct()
                        .ToList()),
                BoatsPerTeam = TeamRacingAppendixD.BoatsPerTeam(series.ScoringSystem),
                IsCompleted = stage?.IsCompleted ?? false,
                DisplayOrder = stage?.DisplayOrder,
                Penalties = penalties.Select(p => new FlatTeamPenalty
                {
                    TeamId = p.TeamId,
                    WinsDeducted = p.WinsDeducted,
                    Reason = p.Reason
                }).ToList(),
                CarriedFromSeriesId = carriedFromId,
                CarriedFromName = carriedFromName,
                CarriedRaces = carriedRaces
            };
        }

        private async Task SaveHistoricalResults(Series series, TeamSetup teamSetup = null)
        {
            DateTime currentDate = DateTime.Today;
            FlatModel.FlatResults results = FlattenResults(series);
            if (teamSetup != null)
            {
                results.Teams = TeamResultsBuilder.Build(results, teamSetup);
            }

            var oldResults = await _dbContext
                .HistoricalResults
                .Where(r => r.SeriesId == series.Id).ToListAsync()
                .ConfigureAwait(false);
            oldResults.ForEach(r => r.IsCurrent = false);

            var todayPrevious = oldResults
                .Where(r => r.Created >= currentDate)
                .ToList();
            todayPrevious.ForEach(r => _dbContext.HistoricalResults.Remove(r));

            var older = oldResults
                .Where(r => r.Created < currentDate)
                .OrderByDescending(r => r.Created)
                .Skip(1)
                .ToList();
            older.ForEach(r => _dbContext.HistoricalResults.Remove(r));

            _dbContext.HistoricalResults.Add(new dbObj.HistoricalResults
            {
                SeriesId = series.Id,
                Results = Newtonsoft.Json.JsonConvert.SerializeObject(results),
                IsCurrent = true,
                Created = DateTime.Now
            });

            await _dbContext.SaveChangesAsync()
                .ConfigureAwait(false);
        }

        private FlatResults FlattenResults(Series series)
        {
            if (series?.Results?.Results != null)
            {
                decimal GetSecondarySortValue(Competitor c)
                {
                    if (!series.Results.Results.Keys.Contains(c))
                    {
                        return 0m;
                    }
                    var average = series.Results.Results[c].Average ?? 0m;
                    return (series.Results.LowerScoreWins ?? true) ? average : 0 - average;
                }

                series.Competitors =
                    series.Competitors.OrderBy(c => series.Results.Results.Keys.Contains(c) ?
                        (series.Results.Results[c].Rank ?? int.MaxValue)
                        : (int.MaxValue))
                    .ThenByDescending(c => series.Results.Results.Keys.Contains(c) ?
                                           (series.Results.Results[c].ParticipationPercent ?? 0m)
                                                                  : 0m)
                    .ThenBy(c => GetSecondarySortValue(c))
                    .ToList();

            }
            var races = FlattenRaces(series);
            var scores = FlattenSeriesScores(series);
            var flatResults = new FlatResults
            {
                SeriesId = series.Id,
                Competitors = FlattenCompetitors(series),
                Races = races,
                CalculatedScores = scores,
                Columns = ScoringColumns.Resolve(
                    ScoringCalculatorRegistry.GetColumns(series.ScoringSystem?.CalculatorType),
                    series.ScoringSystem?.EffectiveSettings,
                    scores),
                TotalHeader = LinearHighPoint.IsBoatOfTheYear(series.ScoringSystem)
                    ? "Percentage"
                    : ScoringCalculatorRegistry.Get(series.ScoringSystem?.CalculatorType).TotalHeader,
                UnrankedShowsPoints = ScoringCalculatorRegistry.Get(series.ScoringSystem?.CalculatorType).UnrankedShowsPoints,
                NumberOfDiscards = series.Results.NumberOfDiscards,
                DiscardMethod = series.Results.DiscardMethod,
                NumberOfSailedRaces = series.Results.SailedRaces.Count(),
                IsPercentSystem = series.Results.IsPercentSystem,
                LowerScoreWins = series.Results.LowerScoreWins,
                DncCountsWhenNotDiscarded =
                    ScoringCalculatorRegistry.Get(series.ScoringSystem?.CalculatorType).DncCountsWhenNotDiscarded
                    && !LinearHighPoint.IsBoatOfTheYear(series.ScoringSystem),
                PercentRequired = series.Results.PercentRequired,
                RacesRequired = series.Results.RacesRequired,
                ScoringSystemName = series.ScoringSystem?.Name,
                CalculatorType = series.ScoringSystem?.CalculatorType,
                ScoreCodesUsed = series.Results.ScoreCodesUsed,
                AppliedScoreCodeGroupSummaries = series.Results.AppliedScoreCodeGroupSummaries,
                IsPreliminary = series.Races.Any(r => r.State == RaceState.Preliminary),
                UpdatedBy =series.UpdatedBy
            };
            return flatResults;
        }

        private List<FlatSeriesScore> FlattenSeriesScores(Series series)
        {
            if (series?.Results?.Results == null)
            {
                return new List<FlatSeriesScore>();
            }
            return series.Results.Results.Select(
                kvp => new FlatSeriesScore
                {
                    CompetitorId = kvp.Key.Id,
                    Rank = kvp.Value.Rank,
                    TotalScore = kvp.Value.TotalScore,
                    TotalScoreIncludingDiscards = kvp.Value.TotalScoreIncludingDiscards,
                    Average = kvp.Value.Average,
                    PointsEarned = kvp.Value.PointsEarned,
                    PointsPossible = kvp.Value.PointsPossible,
                    ParticipationPercent = kvp.Value.ParticipationPercent,
                    ColumnValues = kvp.Value.ColumnValues?.Count > 0
                        ? new Dictionary<string, ScoringColumnValue>(kvp.Value.ColumnValues)
                        : null,
                    Scores = FlattenScores(kvp.Value),
                    Trend = kvp.Value.Trend,
                    Group = kvp.Value.Group
                }).ToList();
        }

        private IEnumerable<FlatCalculatedScore> FlattenScores(SeriesCompetitorResults results)
        {
            return results.CalculatedScores.Select(
                s => new FlatCalculatedScore
                {
                    RaceId = s.Key.Id,
                    Place = s.Value.Place,
                    Code = s.Value.Code,
                    StartName = s.Value.StartName,
                    ScoreValue = s.Value.ScoreValue,
                    PerfectScoreValue = s.Value.PerfectScoreValue,
                    Discard = s.Value.Discard,
                    ElapsedTime = s.Value.RawScore.ElapsedTime
                });
        }

        // columns: the races to list, by default the results' columns.
        private List<FlatRace> FlattenRaces(Series series, IEnumerable<Race> columns = null)
        {
            var flatRaces = new List<FlatRace>();
            // The results' columns: the series' races, with a RaceSet's heats as one column.
            var raceSetLabel = ScoringCalculatorRegistry.Get(series.ScoringSystem?.CalculatorType).RaceSetLabel
                ?? "Race";
            foreach (var r in (columns ?? series.Results?.Races ?? series.Races)
                .OrderBy(r => r.Date)
                .ThenBy(r => r.Order))
            {
                var flatRace = 
                    new FlatRace
                    {
                        Id = r.Id,
                        Name = r.Name,
                        Date = r.Date,
                        Order = r.Order,
                        Description = r.Description,
                        IsSeries = r.IsSeriesSummary,
                        ChildSeriesId = r.SourceChildSeriesId,
                        State = r.State,
                        TrackTimes = r.TrackTimes,
                        WeatherIcon = r.Weather?.Icon,
                        WindSpeedMeterPerSecond = r.Weather?.WindSpeedMeterPerSecond,
                        WindDirectionDegrees = r.Weather?.WindDirectionDegrees,
                        WindGustMeterPerSecond = r.Weather?.WindGustMeterPerSecond
                    };
                if (r is SeriesAsRace seriesAsRace)
                {
                    flatRace.IsSeries = true;
                    flatRace.ChildSeriesId = seriesAsRace.Id;
                    flatRace.StartDate = seriesAsRace.StartDate?.ToDateOnly();
                    flatRace.EndDate = seriesAsRace.EndDate?.ToDateOnly();
                    flatRace.TotalChildRaceCount = seriesAsRace.TotalChildRaceCount;
                    flatRace.seriesUrlName = seriesAsRace.SeriesUrl;
                }
                if (r is RaceSetColumn column)
                {
                    flatRace.RaceSetId = column.Id;
                    flatRace.RaceSetNumber = column.Number;
                    flatRace.Stage = column.RaceSet?.Settings?.Stage?.ToString();
                    flatRace.Name = column.Name ?? $"{raceSetLabel} {column.Number}";
                    flatRace.Starts = column.AllHeats
                        .Select(h => new FlatRaceStart
                        {
                            Id = h.Id,
                            StartName = h.StartName,
                            StartRank = h.StartRank,
                            State = h.State
                        })
                        .ToList();
                }
                flatRaces.Add(flatRace);
            }

            return flatRaces;
        }

        private IEnumerable<FlatCompetitor> FlattenCompetitors(Series series)
        {
            var raceDatesByCompetitor = series.Races
                .Where(r => r != null)
                .SelectMany(r => r.Scores ?? Enumerable.Empty<Score>(), (race, score) => new { race, score })
                .GroupBy(x => x.score.CompetitorId)
                .ToDictionary(g => g.Key, g => g.Select(x => x.race.Date?.Date).Where(d => d.HasValue).Select(d => d.Value).Distinct().ToList());

            var fieldDefinitions = series.ClubId != Guid.Empty
                ? _dbContext.CompetitorFieldDefinitions
                    .Where(d => d.ClubId == series.ClubId && d.IsActive)
                    .OrderBy(d => d.DisplayOrder)
                    .ThenBy(d => d.Name)
                    .ToList()
                : new List<dbObj.CompetitorFieldDefinition>();

            return series.Competitors
                .Select(c =>
                {
                    var customFieldValues = new Dictionary<Guid, string>();
                    var raceDates = raceDatesByCompetitor.TryGetValue(c.Id, out var dates) ? dates : new List<DateTime>();

                    foreach (var definitionId in fieldDefinitions.Select(d => d.Id))
                    {
                        var availableValues = (c.CustomFieldValues ?? Enumerable.Empty<CompetitorFieldValue>())
                            .Where(v => v.FieldDefinitionId == definitionId)
                            .ToList();

                        if (availableValues.Count == 0)
                        {
                            continue;
                        }

                        var matchedValues = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        foreach (var date in raceDates)
                        {
                            var activeValue = availableValues
                                .Where(v => IsValueActiveOnDate(v, date))
                                .Select(v => v.Value)
                                .FirstOrDefault();

                            if (!string.IsNullOrWhiteSpace(activeValue))
                            {
                                matchedValues.Add(activeValue);
                            }
                        }

                        if (matchedValues.Count == 1)
                        {
                            customFieldValues[definitionId] = matchedValues.Single();
                        }
                        else if (matchedValues.Count > 1)
                        {
                            customFieldValues[definitionId] = "-multiple-";
                        }
                    }

                    return new FlatCompetitor
                    {
                        Id = c.Id,
                        Name = c.Name,
                        SailNumber = c.SailNumber,
                        AlternativeSailNumber = c.AlternativeSailNumber,
                        BoatName = c.BoatName,
                        HomeClubName = c.HomeClubName,
                        CustomFieldValues = customFieldValues
                    };
                });
        }

        private static bool IsValueActiveOnDate(CompetitorFieldValue value, DateTime date)
        {
            if (value == null)
            {
                return false;
            }

            if (value.EffectiveFrom.HasValue && date < value.EffectiveFrom.Value.Date)
            {
                return false;
            }

            if (value.EffectiveTo.HasValue && date > value.EffectiveTo.Value.Date)
            {
                return false;
            }

            return true;
        }

        // Competitors loaded for a series, and the competitor ids they were loaded for.
        private sealed record CachedSeriesCompetitors(
            ISet<Guid> CompetitorIds,
            List<dbObj.Competitor> Competitors);

        private async Task PopulateCompetitorsAsync(Series series)
        {
            var compIds = GetScoredCompetitorIds(series);
            var cacheKey = $"SeriesCompetitors_{series.Id}";

            List<dbObj.Competitor> dbCompetitors;
            if (_cache.TryGetValue(cacheKey, out CachedSeriesCompetitors cached)
                && cached != null
                && compIds.IsSubsetOf(cached.CompetitorIds))
            {
                // this method is called with series that may be missing races (creating
                // historical results for charts), so refilter the competitors.
                dbCompetitors = cached.Competitors
                    .Where(c => compIds.Contains(c.Id))
                    .ToList();
            }
            else
            {
                var fleet = series.FleetId.HasValue
                    ? await LoadFleetsAsync(new[] { series.FleetId.Value }).ConfigureAwait(false)
                    : new Dictionary<Guid, dbObj.Fleet>();
                dbCompetitors = await LoadCompetitorsAsync(compIds).ConfigureAwait(false);
                if (series.FleetId.HasValue && fleet.TryGetValue(series.FleetId.Value, out var seriesFleet))
                {
                    var scoredForFleet = await GetCompetitorIdsInFleetRacesAsync(new[] { series })
                        .ConfigureAwait(false);
                    dbCompetitors = ApplyFleetFilterToList(dbCompetitors, seriesFleet, scoredForFleet[series]);
                }
                _cache.Set(cacheKey, new CachedSeriesCompetitors(compIds, dbCompetitors),
                    TimeSpan.FromSeconds(30));
            }

            AssignCompetitors(series, dbCompetitors);
        }

        // Several series at once: one competitor load and one fleet load for all of them.
        private async Task PopulateCompetitorsAsync(IList<Series> seriesList)
        {
            var allIds = new HashSet<Guid>(seriesList.SelectMany(GetScoredCompetitorIds));
            var allCompetitors = await LoadCompetitorsAsync(allIds).ConfigureAwait(false);
            var fleets = await LoadFleetsAsync(seriesList
                    .Where(s => s.FleetId.HasValue)
                    .Select(s => s.FleetId.Value)
                    .Distinct()
                    .ToList())
                .ConfigureAwait(false);
            var scoredForFleet = await GetCompetitorIdsInFleetRacesAsync(
                    seriesList.Where(s => s.FleetId.HasValue).ToList())
                .ConfigureAwait(false);

            foreach (var series in seriesList)
            {
                var compIds = GetScoredCompetitorIds(series);
                var dbCompetitors = allCompetitors.Where(c => compIds.Contains(c.Id)).ToList();
                if (series.FleetId.HasValue && fleets.TryGetValue(series.FleetId.Value, out var fleet))
                {
                    dbCompetitors = ApplyFleetFilterToList(dbCompetitors, fleet, scoredForFleet[series]);
                }
                AssignCompetitors(series, dbCompetitors);
            }
        }

        private static HashSet<Guid> GetScoredCompetitorIds(Series series)
        {
            return series.Races
                .Where(r => r != null)
                .SelectMany(r => r.Scores)
                .Select(s => s.CompetitorId)
                .ToHashSet();
        }

        private async Task<List<dbObj.Competitor>> LoadCompetitorsAsync(ICollection<Guid> competitorIds)
        {
            if (competitorIds.Count == 0)
            {
                return new List<dbObj.Competitor>();
            }
            return await _dbContext.Competitors
                .Include(c => c.CompetitorFleets)
                .Include(c => c.BoatClass)
                .Include(c => c.CustomFieldValues)
                .Where(c => competitorIds.Contains(c.Id))
                .AsSplitQuery()
                .ToListAsync()
                .ConfigureAwait(false);
        }

        private async Task<Dictionary<Guid, dbObj.Fleet>> LoadFleetsAsync(ICollection<Guid> fleetIds)
        {
            if (fleetIds.Count == 0)
            {
                return new Dictionary<Guid, dbObj.Fleet>();
            }
            return await _dbContext.Fleets
                .Include(f => f.FleetBoatClasses)
                .Where(f => fleetIds.Contains(f.Id))
                .ToDictionaryAsync(f => f.Id)
                .ConfigureAwait(false);
        }

        // For each series, the competitors scored in its races for the series' own fleet (or, for
        // a summary scoring child series as races, in child series limited to that fleet). A boat
        // with only DNCs is included: she is an entrant, and DNC scores one more than the number
        // of boats entered (RRS A5.2).
        private async Task<Dictionary<Series, HashSet<Guid>>> GetCompetitorIdsInFleetRacesAsync(
            ICollection<Series> seriesWithFleet)
        {
            var fleetIds = seriesWithFleet.Select(s => s.FleetId).Distinct().ToList();
            var raceIds = seriesWithFleet
                .SelectMany(s => s.Races)
                .Where(r => r != null)
                .Select(r => r.Id)
                .Distinct()
                .ToList();
            var fleetByRaceId = new Dictionary<Guid, Guid?>();
            if (raceIds.Count > 0)
            {
                var raceFleets = await _dbContext.Races
                    .Where(r => raceIds.Contains(r.Id) && fleetIds.Contains(r.Fleet.Id))
                    .Select(r => new { r.Id, FleetId = (Guid?)r.Fleet.Id })
                    .ToListAsync()
                    .ConfigureAwait(false);
                // A child series scored as a race has the series' id.
                var childFleets = await _dbContext.Series
                    .Where(s => raceIds.Contains(s.Id) && fleetIds.Contains(s.FleetId))
                    .Select(s => new { s.Id, s.FleetId })
                    .ToListAsync()
                    .ConfigureAwait(false);
                fleetByRaceId = raceFleets.Concat(childFleets).ToDictionary(r => r.Id, r => r.FleetId);
            }

            return seriesWithFleet.ToDictionary(
                s => s,
                s => s.Races
                    .Where(r => r != null && fleetByRaceId.GetValueOrDefault(r.Id) == s.FleetId)
                    .SelectMany(r => r.Scores)
                    .Select(score => score.CompetitorId)
                    .ToHashSet());
        }

        // Sets the series' competitors and each score's competitor. Scores for competitors
        // not in the list (e.g. outside the series' fleet) are left without one.
        private static void AssignCompetitors(Series series, List<dbObj.Competitor> dbCompetitors)
        {
            series.Competitors = dbCompetitors.ToModelGraph();
            var dbById = dbCompetitors.ToDictionary(c => c.Id);
            foreach (var competitor in series.Competitors)
            {
                var dbCompetitor = dbById.GetValueOrDefault(competitor.Id);
                if (dbCompetitor?.CustomFieldValues != null)
                {
                    competitor.CustomFieldValues = dbCompetitor.CustomFieldValues.MapList(v => v.ToModel());
                }
            }

            var byId = series.Competitors.ToDictionary(c => c.Id);
            foreach (var score in series.Races
                .Where(r => r != null).SelectMany(r => r.Scores))
            {
                if (byId.TryGetValue(score.CompetitorId, out var competitor))
                {
                    score.Competitor = competitor;
                }
            }
        }

        // The competitors in the fleet, and any in scoredForFleet: a boat scored in the fleet's
        // own races stays in the results after it leaves the fleet or changes class.
        private static List<dbObj.Competitor> ApplyFleetFilterToList(
            List<dbObj.Competitor> competitors,
            dbObj.Fleet fleet,
            HashSet<Guid> scoredForFleet)
        {
            switch (fleet.FleetType)
            {
                case Api.Enumerations.FleetType.AllBoatsInClub:
                    // No filtering - include all competitors
                    return competitors;

                case Api.Enumerations.FleetType.SelectedClasses:
                    // Filter by boat classes associated with the fleet
                    var boatClassIds = fleet.FleetBoatClasses?.Select(fbc => fbc.BoatClassId).ToHashSet()
                        ?? new HashSet<Guid>();
                    return competitors
                        .Where(c => boatClassIds.Contains(c.BoatClassId) || scoredForFleet.Contains(c.Id))
                        .ToList();

                case Api.Enumerations.FleetType.SelectedBoats:
                default:
                    // Filter by explicit fleet membership (CompetitorFleets)
                    return competitors
                        .Where(c => c.CompetitorFleets.Any(cf => cf.FleetId == fleet.Id) || scoredForFleet.Contains(c.Id))
                        .ToList();
            }
        }

        public async Task<Guid> SaveNewSeries(Series series, Club club)
        {
            series.ClubId = club.Id;
            var seriesId = await SaveNewSeries(series)
                .ConfigureAwait(false);
            return seriesId;
        }

        public async Task<Guid> SaveNewSeries(Series series)
        {
            await EnsureLinksInClubAsync(series).ConfigureAwait(false);
            Database.Entities.Series dbSeries = await
                _dbObjectBuilder.BuildDbSeriesAsync(series)
                .ConfigureAwait(false);
            dbSeries.UrlName = UrlUtility.GetUrlName(series.Name);
            dbSeries.UpdatedDate = DateTime.UtcNow;
            if (dbSeries.Season == null && series.Season.Id != Guid.Empty && series.Season.Start != default)
            {
                var season = series.Season.ToDb();
                _dbContext.Seasons.Add(season);
                dbSeries.Season = season;
            }
            if (dbSeries.Season == null)
            {
                throw new InvalidOperationException("Could not find or create season for new series.");
            }

            await ValidateChildSeriesLinksAsync(series).ConfigureAwait(false);

            if (await _dbContext.Series.AnyAsync(s =>
                s.Id == series.Id
                || (s.ClubId == series.ClubId
                    && s.Name == series.Name
                    && s.Season.Id == series.Season.Id)))
            {
                throw new InvalidOperationException("Cannot create series. A series with this name in this season already exists.");
            }

            _dbContext.Series.Add(dbSeries);
            await _dbContext.SaveChangesAsync()
                .ConfigureAwait(false);

            // Create child series links if specified (used by Summary series)
            if (series.ChildrenSeriesIds != null && series.ChildrenSeriesIds.Any())
            {
                var distinctChildIds = series.ChildrenSeriesIds.Distinct().ToList();
                foreach (var childSeriesId in distinctChildIds)
                {
                    dbSeries.ChildLinks ??= new List<dbObj.SeriesToSeriesLink>();

                    if (!dbSeries.ChildLinks.Any(l => l.ChildSeriesId == childSeriesId))
                    {
                        dbSeries.ChildLinks.Add(new dbObj.SeriesToSeriesLink
                        {
                            ParentSeriesId = dbSeries.Id,
                            ChildSeriesId = childSeriesId
                        });
                    }
                }
                await _dbContext.SaveChangesAsync().ConfigureAwait(false);
            }

            // Create parent series links if specified
            if (series.ParentSeriesIds != null && series.ParentSeriesIds.Any())
            {
                foreach (var parentSeriesId in series.ParentSeriesIds)
                {
                    var parentSeries = await _dbContext.Series
                        .Include(s => s.ChildLinks)
                        .FirstOrDefaultAsync(s => s.Id == parentSeriesId)
                        .ConfigureAwait(false);

                    if (parentSeries != null)
                    {
                        parentSeries.ChildLinks ??= new List<dbObj.SeriesToSeriesLink>();
                        
                        // Only add if not already present
                        if (!parentSeries.ChildLinks.Any(l => l.ChildSeriesId == dbSeries.Id))
                        {
                            parentSeries.ChildLinks.Add(new dbObj.SeriesToSeriesLink
                            {
                                ParentSeriesId = parentSeriesId,
                                ChildSeriesId = dbSeries.Id
                            });
                        }
                    }
                }
                await _dbContext.SaveChangesAsync()
                    .ConfigureAwait(false);
            }

            await UpdateSeriesResults(dbSeries.Id, series.UpdatedBy)
                .ConfigureAwait(false);

            // Update parent series results if parent series were specified
            if (series.ParentSeriesIds != null && series.ParentSeriesIds.Any())
            {
                foreach (var parentSeriesId in series.ParentSeriesIds)
                {
                    await UpdateSeriesResults(parentSeriesId, series.UpdatedBy, false)
                        .ConfigureAwait(false);
                }
            }

            return dbSeries.Id;
        }


        public async Task Update(Series model)
        {
            var existingSeries = await _dbContext.Series
                .Include(f => f.RaceSeries)
                .Include(f => f.ChildLinks)
                .Include(f => f.ParentLinks)
                .Include(f => f.Season)
                .AsSplitQuery()
                .SingleAsync(c => c.Id == model.Id && c.ClubId == model.ClubId)
                .ConfigureAwait(false);

            await EnsureLinksInClubAsync(model).ConfigureAwait(false);
            await EnsureUniqueSeriesName(model, existingSeries).ConfigureAwait(false);
            if (existingSeries.Type == dbObj.SeriesType.Summary)
            {
                await ValidateChildSeriesLinksAsync(model).ConfigureAwait(false);
            }

            if (!DoIdentifiersMatch(model, existingSeries))
            {
                await _forwarderService.CreateSeriesForwarder(model, existingSeries);
            }

            UpdateSeriesProperties(model, existingSeries);
            await PopulateSummaryValues(existingSeries);

            UpdateSeriesRaces(model, existingSeries);

            // Update series links
            if (existingSeries.Type == dbObj.SeriesType.Summary)
            {
                UpdateChildSeriesLinks(model, existingSeries);
            }

            // Summary parents are managed from the parent summary's child selector.
            if (existingSeries.Type != dbObj.SeriesType.Summary || model.ParentSeriesIds != null)
            {
                UpdateParentSeriesLinks(model, existingSeries);
            }

            await _dbContext.SaveChangesAsync().ConfigureAwait(false);
            // Recalculate with the scoring system just saved, not one cached before the edit.
            _cache.Remove(ScoringService.SeriesSystemCacheKey(existingSeries.Id));

            if (!(existingSeries.ResultsLocked ?? false))
            {
                await UpdateSeriesResults(existingSeries.Id, existingSeries.UpdatedBy).ConfigureAwait(false);
            }
        }

        private async Task EnsureUniqueSeriesName(Series model, dbObj.Series existingSeries)
        {
            if (await _dbContext.Series.AnyAsync(s =>
                s.Id != model.Id
                && s.ClubId == model.ClubId
                && s.Name == model.Name
                && s.Season.Id == existingSeries.Season.Id))
            {
                throw new InvalidOperationException(
                    "Cannot update series. A series with this name in this season already exists.");
            }
        }

        private static void UpdateSeriesProperties(Series model, dbObj.Series existingSeries)
        {
            existingSeries.Name = model.Name;
            existingSeries.UrlName = UrlUtility.GetUrlName(model.Name);
            existingSeries.Description = model.Description;
            existingSeries.IsImportantSeries = model.IsImportantSeries;
            existingSeries.ResultsLocked = model.ResultsLocked;
            existingSeries.ScoringSystemId = model.ScoringSystemId;
            existingSeries.TrendOption = model.TrendOption;
            existingSeries.ExcludeFromCompetitorStats = model.ExcludeFromCompetitorStats;
            existingSeries.UpdatedBy = model.UpdatedBy;
            existingSeries.SummaryRollupMode = model.SummaryRollupMode;
            existingSeries.IncludeUnrankedChildScores = model.IncludeUnrankedChildScores;
            existingSeries.DateRestricted = model.DateRestricted;
            existingSeries.EnforcedStartDate = model.EnforcedStartDate;
            existingSeries.EnforcedEndDate = model.EnforcedEndDate;
            existingSeries.FleetId = model.FleetId;
            existingSeries.UseFullRaceScores = model.UseFullRaceScores;
            existingSeries.HandicapSystemId = model.HandicapSystemId;
            existingSeries.SeriesResultsTemplateId = model.SeriesResultsTemplateId;
        }

        private void UpdateSeriesRaces(Series model, dbObj.Series existingSeries)
        {
            var racesToRemove = new List<dbObj.SeriesRace>();
            if (model.Races != null)
            {
                racesToRemove = existingSeries.RaceSeries
                    .Where(f => !(model.Races.Any(c => c.Id == f.RaceId)))
                    .ToList();
            }
            var racesToAdd = model.Races != null
                ? model.Races
                    .Where(c => !(existingSeries.RaceSeries.Any(f => c.Id == f.RaceId)))
                    .Select(c => new dbObj.SeriesRace { RaceId = c.Id, SeriesId = existingSeries.Id })
                : new List<dbObj.SeriesRace>();

            foreach (var removingRace in racesToRemove)
            {
                existingSeries.RaceSeries.Remove(removingRace);
            }
            foreach (var addRace in racesToAdd)
            {
                existingSeries.RaceSeries.Add(addRace);
            }
        }

        // Child series have their own check: ValidateChildSeriesLinksAsync.
        private async Task EnsureLinksInClubAsync(Series series)
        {
            var clubId = series.ClubId;
            var parentIds = series.ParentSeriesIds?.ToList() ?? [];
            var raceIds = series.Races?.Select(r => r.Id).ToList() ?? [];

            await _dbContext.EnsureScoringSystemUsableAsync(series.ScoringSystemId, clubId).ConfigureAwait(false);
            await _dbContext.EnsureHandicapSystemUsableAsync(series.HandicapSystemId, clubId).ConfigureAwait(false);
            if (series.FleetId.HasValue && await _dbContext.Fleets
                .AnyAsync(f => f.Id == series.FleetId && f.ClubId != clubId)
                .ConfigureAwait(false))
            {
                throw new UnauthorizedAccessException("The series' fleet isn't the club's.");
            }
            if (series.SeriesResultsTemplateId.HasValue && await _dbContext.SeriesResultsTemplates
                .AnyAsync(t => t.Id == series.SeriesResultsTemplateId && t.ClubId != clubId)
                .ConfigureAwait(false))
            {
                throw new UnauthorizedAccessException("The series' results template isn't the club's.");
            }
            if (parentIds.Count > 0 && await _dbContext.Series
                .AnyAsync(s => parentIds.Contains(s.Id) && s.ClubId != clubId)
                .ConfigureAwait(false))
            {
                throw new UnauthorizedAccessException("A summary series isn't the club's.");
            }
            if (raceIds.Count > 0 && await _dbContext.Races
                .AnyAsync(r => raceIds.Contains(r.Id) && r.ClubId != clubId)
                .ConfigureAwait(false))
            {
                throw new UnauthorizedAccessException("A race in the series isn't the club's.");
            }
        }

        private async Task ValidateChildSeriesLinksAsync(Series series)
        {
            var childIds = (series.ChildrenSeriesIds ?? []).Distinct().ToList();
            if (childIds.Count == 0)
            {
                return;
            }

            var selected = await _dbContext.Series
                .Where(s => s.ClubId == series.ClubId && childIds.Contains(s.Id))
                .Select(s => new { s.Id, s.Type })
                .ToListAsync().ConfigureAwait(false);
            if (selected.Count != childIds.Count)
            {
                throw new InvalidOperationException("Every child series must belong to this club.");
            }

            var links = await _dbContext.SeriesToSeriesLinks
                .Where(l => l.ParentSeries.ClubId == series.ClubId)
                .Select(l => new { l.ParentSeriesId, l.ChildSeriesId })
                .ToListAsync().ConfigureAwait(false);
            var children = links.ToLookup(l => l.ParentSeriesId, l => l.ChildSeriesId);
            var pending = new Stack<Guid>(childIds);
            var visited = new HashSet<Guid>();
            while (pending.TryPop(out var child))
            {
                if (child == series.Id)
                {
                    throw new InvalidOperationException("A summary series cannot contain itself, directly or indirectly.");
                }
                if (visited.Add(child))
                {
                    foreach (var descendant in children[child])
                    {
                        pending.Push(descendant);
                    }
                }
            }
            if (series.SummaryRollupMode == SummaryRollupMode.ChildRaces
                && selected.Any(s => s.Type == dbObj.SeriesType.Summary))
            {
                throw new InvalidOperationException(
                    "A summary containing other summaries must use their ranks or series scores.");
            }
        }

        private void UpdateChildSeriesLinks(Series model, dbObj.Series existingSeries)
        {
            model.ChildrenSeriesIds ??= new List<Guid>();
            existingSeries.ChildLinks ??= new List<dbObj.SeriesToSeriesLink>();

            if (existingSeries.ChildLinks != null && existingSeries.ChildLinks.Any())
            {
                var seriesLinksToRemove = existingSeries.ChildLinks
                    .Where(l => !model.ChildrenSeriesIds.Any(c => c == l.ChildSeriesId))
                    .ToList();
                foreach (var removingLink in seriesLinksToRemove)
                {
                    existingSeries.ChildLinks.Remove(removingLink);
                }
            }
            var seriesLinksToAdd = model.ChildrenSeriesIds
                .Where(c => !(existingSeries.ChildLinks.Any(l => c == l.ChildSeriesId)))
                .Select(c => new dbObj.SeriesToSeriesLink
                {
                    ChildSeriesId = c,
                    ParentSeriesId = existingSeries.Id
                }).ToList();

            foreach (var addLink in seriesLinksToAdd)
            {
                existingSeries.ChildLinks.Add(addLink);
            }
        }

        private void UpdateParentSeriesLinks(Series model, dbObj.Series existingSeries)
        {
            model.ParentSeriesIds ??= new List<Guid>();
            existingSeries.ParentLinks ??= new List<dbObj.SeriesToSeriesLink>();

            if (existingSeries.ParentLinks != null && existingSeries.ParentLinks.Any())
            {
                var seriesLinksToRemove = existingSeries.ParentLinks
                    .Where(l => !model.ParentSeriesIds.Any(p => p == l.ParentSeriesId))
                    .ToList();
                foreach (var removingLink in seriesLinksToRemove)
                {
                    existingSeries.ParentLinks.Remove(removingLink);
                }
            }
            var seriesLinksToAdd = model.ParentSeriesIds
                .Where(p => !(existingSeries.ParentLinks.Any(l => p == l.ParentSeriesId)))
                .Select(p => new dbObj.SeriesToSeriesLink
                {
                    ParentSeriesId = p,
                    ChildSeriesId = existingSeries.Id
                }).ToList();

            foreach (var addLink in seriesLinksToAdd)
            {
                existingSeries.ParentLinks.Add(addLink);
            }
        }

        private static bool DoIdentifiersMatch(Series model, dbObj.Series existingSeries)
        {
            // no longer checking season, as it cannot be changed.
            return model.Name == existingSeries.Name
                   && model.ClubId == existingSeries.ClubId;
        }

        public async Task Delete(Guid seriesId)
        {
            var dbSeries = await _dbContext.Series
                .Include(f => f.RaceSeries)
                .Include(f => f.ChildLinks)
                .Include(f => f.ParentLinks)
                .AsSplitQuery()
                .SingleAsync(c => c.Id == seriesId)
                .ConfigureAwait(false);
            foreach (var link in dbSeries.RaceSeries.ToList())
            {
                dbSeries.RaceSeries.Remove(link);
            }
            foreach (var link in dbSeries.ChildLinks.ToList())
            {
                dbSeries.ChildLinks.Remove(link);
            }

            foreach (var link in dbSeries.ParentLinks.ToList())
            {
                dbSeries.ParentLinks.Remove(link);
            }

            // The series' races are kept, so its RaceSets' starts become ordinary races.
            var raceSets = await _dbContext.RaceSets
                .Include(rs => rs.Races)
                .Where(rs => rs.SeriesId == seriesId)
                .ToListAsync()
                .ConfigureAwait(false);
            foreach (var race in raceSets.SelectMany(rs => rs.Races ?? new List<dbObj.Race>()))
            {
                RaceSetService.ClearStart(race);
            }
            _dbContext.RaceSets.RemoveRange(raceSets);

            // Team racing: the stage's settings and penalties go with it, and a stage carrying
            // its results forward no longer does.
            _dbContext.TeamStages.RemoveRange(await _dbContext.TeamStages
                .Where(s => s.SeriesId == seriesId)
                .ToListAsync()
                .ConfigureAwait(false));
            _dbContext.TeamPenalties.RemoveRange(await _dbContext.TeamPenalties
                .Where(p => p.SeriesId == seriesId)
                .ToListAsync()
                .ConfigureAwait(false));
            var carryingStages = await _dbContext.TeamStages
                .Where(s => s.CarryForwardFromSeriesId == seriesId)
                .ToListAsync()
                .ConfigureAwait(false);
            foreach (var carrying in carryingStages)
            {
                carrying.CarryForwardFromSeriesId = null;
            }

            _dbContext.Series.Remove(dbSeries);

            await _dbContext.SaveChangesAsync()
                .ConfigureAwait(false);

            // Their saved results still show the races they carried; score them again.
            foreach (var carrying in carryingStages)
            {
                var updatedBy = await _dbContext.Series
                    .Where(s => s.Id == carrying.SeriesId)
                    .Select(s => s.UpdatedBy)
                    .SingleOrDefaultAsync()
                    .ConfigureAwait(false);
                await UpdateSeriesResults(carrying.SeriesId, updatedBy).ConfigureAwait(false);
            }
        }

        private async Task SaveChartData(Series fullSeries)
        {
            FlatChartData chartData = await CalculateChartData(fullSeries)
                .ConfigureAwait(false);

            // used to have .ExecuteDeleteAsync, but that isn't supported in in-memory provider. :-(
            var oldCharts = await _dbContext.SeriesChartResults
                .Where(r => r.SeriesId == fullSeries.Id).ToListAsync()
                .ConfigureAwait(false);
            _dbContext.SeriesChartResults.RemoveRange(oldCharts);


            if (chartData != null)
            {
                // order the races:
                chartData.Races = chartData.Races.OrderBy(r => r.Date).ThenBy(r => r.Order);

                var chartResults = new Database.Entities.SeriesChartResults
                {
                    Id = Guid.NewGuid(),
                    SeriesId = fullSeries.Id,
                    IsCurrent = true,
                    Results = Newtonsoft.Json.JsonConvert.SerializeObject(chartData),
                    Created = DateTime.Now
                };
                _dbContext.SeriesChartResults.Add(chartResults);
            }

            await _dbContext.SaveChangesAsync()
                .ConfigureAwait(false);

        }

        private async Task<FlatChartData> CalculateChartData(Series fullSeries)
        {
            var entries = new List<FlatChartPoint>();
            var lastRaceId = fullSeries.Races.OrderByDescending(r => r.Date).ThenByDescending(r => r.Order).FirstOrDefault()?.Id;
            // The results' columns: races, or RaceSets (HMS) whose heats are removed together.
            var columns = (fullSeries.Results?.Races ?? fullSeries.Races).ToList();
            var combined = columns.OfType<RaceSetColumn>().Any();
            var lastColumnId = columns.OrderByDescending(r => r.Date).ThenByDescending(r => r.Order).FirstOrDefault()?.Id;
            var chartColumns = columns
                .Where(r => r.State == null || r.State == RaceState.Raced
                    || r.State == RaceState.Preliminary
                    || r.Id == lastColumnId)
                .ToList();
            entries.AddRange(GetChartDataPoints(fullSeries));
            fullSeries.Races = fullSeries.Races
                .Where(r => r.State == null || r.State == Api.Enumerations.RaceState.Raced
                || r.State == RaceState.Preliminary
                || r.Id == lastRaceId)
                .ToList();
            var copyOfRaces = fullSeries.Races.ToList();
            var copyOfCompetitors = fullSeries.Competitors.ToList();

            Guid ColumnOf(Race race) => combined && race.RaceSetId != null ? race.RaceSetId.Value : race.Id;
            var racesToRemove = fullSeries.Races
                .GroupBy(ColumnOf)
                .OrderByDescending(g => g.Max(r => r.Date))
                .ThenByDescending(g => g.Max(r => r.Order))
                .ToList();
            foreach (var column in racesToRemove)
            {
                if (column != racesToRemove[^1])
                {
                    foreach (var race in column)
                    {
                        fullSeries.Races.Remove(race);
                    }
                    if (fullSeries.Races.Count > 0)
                    {
                        await CalculateScoresAsync(fullSeries, false)
                            .ConfigureAwait(false);
                        entries.AddRange(GetChartDataPoints(fullSeries));
                    }
                }
            }
            fullSeries.Races = copyOfRaces;
            fullSeries.Competitors = copyOfCompetitors;

            var isLowPoint = fullSeries.Results.LowerScoreWins ?? !(fullSeries.Results.IsPercentSystem);

            return new FlatChartData
            {
                Races = FlattenRaces(fullSeries, chartColumns),
                Competitors = FlattenCompetitors(fullSeries),
                IsLowPoints = isLowPoint,
                Entries = entries
            };
        }

        private IEnumerable<FlatChartPoint> GetChartDataPoints(Series fullSeries)
        {
            var lastRaceId = (fullSeries.Results?.Races ?? fullSeries.Races)
                .OrderByDescending(r => r.Date).ThenByDescending(r => r.Order).FirstOrDefault()?.Id;
            if (lastRaceId == null)
            {
                yield break;
            }
            foreach (var comp in fullSeries.Competitors)
            {
                var calcScore = fullSeries.Results?.Results?.FirstOrDefault(r => r.Key == comp).Value;
                var raceScore = calcScore?.CalculatedScores?.FirstOrDefault(s => s.Key.Id == lastRaceId).Value;
                yield return new FlatChartPoint
                {
                    RaceId = lastRaceId.Value,
                    CompetitorId = comp.Id,
                    RacePlace = raceScore?.ScoreValue,
                    SeriesRank = calcScore?.Rank,
                    SeriesPoints = calcScore?.TotalScore
                };
            }
        }

        public async Task<FlatResults> GetHistoricalResults(Series series)
        {
            return await GetHistoricalResults(series.ClubId, series.Id)
                .ConfigureAwait(false);
        }

        public async Task<FlatResults> GetHistoricalResults(
            Guid clubId,
            Guid seriesId)
        {
            var dbRow = await _dbContext.HistoricalResults
                .SingleOrDefaultAsync(r =>
                    r.SeriesId == seriesId
                    && r.IsCurrent)
                .ConfigureAwait(false);

            if (String.IsNullOrWhiteSpace(dbRow?.Results))
            {
                return null;
            }

            var flatResults = Newtonsoft.Json.JsonConvert.DeserializeObject<FlatResults>(dbRow.Results);
            ScoringColumns.AddLegacyColumns(flatResults);
            await LocalizeFlatResults(flatResults, clubId)
                .ConfigureAwait(false);
            return flatResults;
        }

        // Current saved results by series id, for the series that have them.
        private async Task<Dictionary<Guid, FlatResults>> GetHistoricalResultsAsync(
            Guid clubId,
            IList<Guid> seriesIds)
        {
            var rows = await _dbContext.HistoricalResults
                .Where(r => seriesIds.Contains(r.SeriesId) && r.IsCurrent)
                .Select(r => new { r.SeriesId, r.Results })
                .ToListAsync()
                .ConfigureAwait(false);

            var results = new Dictionary<Guid, FlatResults>();
            if (rows.Count == 0)
            {
                return results;
            }
            var weatherSettings = await GetWeatherSettingsAsync(clubId).ConfigureAwait(false);
            foreach (var row in rows)
            {
                if (String.IsNullOrWhiteSpace(row.Results) || results.ContainsKey(row.SeriesId))
                {
                    continue;
                }
                var flatResults = Newtonsoft.Json.JsonConvert.DeserializeObject<FlatResults>(row.Results);
                ScoringColumns.AddLegacyColumns(flatResults);
                LocalizeFlatResults(flatResults, weatherSettings);
                results[row.SeriesId] = flatResults;
            }
            return results;
        }

        public async Task<FlatChartData> GetChartData(Guid seriesId)
        {
            var dbRow = await _dbContext.SeriesChartResults
                .SingleOrDefaultAsync(r =>
                    r.SeriesId == seriesId
                    && r.IsCurrent)
                .ConfigureAwait(false);

            if (String.IsNullOrWhiteSpace(dbRow?.Results))
            {
                return null;
            }
            return Newtonsoft.Json.JsonConvert.DeserializeObject<FlatChartData>(dbRow.Results);
        }

        public async Task<FlatChartData> CalculateChartDataForSeries(Series series)
        {
            return await CalculateChartData(series).ConfigureAwait(false);
        }

        private async Task NotifyIndexNow(Guid clubId, Guid seriesId)
        {
            try
            {
                var series = await _dbContext.Series
                    .Include(s => s.Season)
                    .FirstOrDefaultAsync(s => s.Id == seriesId)
                    .ConfigureAwait(false);

                if (series == null) return;

                var club = await _dbContext.Clubs
                    .FirstOrDefaultAsync(c => c.Id == clubId)
                    .ConfigureAwait(false);

                if (club == null) return;

                await _indexNowService.NotifySeriesUpdate(
                    clubId,
                    club.Initials,
                    series.Season.UrlName,
                    series.UrlName,
                    club.IsHidden);
            }
            catch (Exception)
            {
                // Log but don't fail the update - IndexNow is non-critical
                // Logging is handled within the IndexNowService
            }
        }

        public async Task PopulateSeriesFleets(IList<Model.Series> series, Guid clubId)
        {
            if (series == null || series.Count == 0)
            {
                return;
            }

            // Find series that:
            // 1. Are not Summary series (Summary series don't get grouped by fleet)
            // 2. Don't have a direct FleetId assignment
            var seriesWithoutDirectFleet = series
                .Where(s => s.Type != SeriesType.Summary 
                    && (s.FleetId == null || s.Fleet == null))
                .ToList();

            if (seriesWithoutDirectFleet.Count == 0)
            {
                return;
            }

            // Get all series IDs that need fleet determination
            var seriesIds = seriesWithoutDirectFleet.Select(s => s.Id).ToList();

            // Batch query to get the most recent race's fleet for each series
            // This is more efficient than loading all races
            var recentRaceFleets = await _dbContext.Series
                .Where(s => seriesIds.Contains(s.Id))
                .Include(s => s.RaceSeries)
                    .ThenInclude(rs => rs.Race)
                        .ThenInclude(r => r.Fleet)
                .AsNoTracking()
                .Select(s => new
                {
                    SeriesId = s.Id,
                    RecentFleet = s.RaceSeries
                        .Select(rs => rs.Race)
                        .Where(r => r.Date.HasValue)
                        .OrderByDescending(r => r.Date)
                        .FirstOrDefault()
                        .Fleet
                })
                .ToListAsync()
                .ConfigureAwait(false);

            // Map the fleets back to the series objects
            foreach (var item in recentRaceFleets)
            {
                var seriesItem = series.FirstOrDefault(s => s.Id == item.SeriesId);
                if (seriesItem != null && item.RecentFleet != null)
                {
                    seriesItem.Fleet = item.RecentFleet.ToModelGraph();
                }
            }
        }
    }
}
