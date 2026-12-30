using Microsoft.EntityFrameworkCore;
using SailScores.Database;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Linq;
using System.Linq.Expressions;
using SailScores.Core.Model;
using Db = SailScores.Database.Entities;
using SailScores.Api.Dtos;
using SailScores.Api.Enumerations;
using Microsoft.Extensions.DependencyInjection;
using SailScores.Core.JobQueue;
using Microsoft.Extensions.Logging;
using SailScores.Core.Mapping;

namespace SailScores.Core.Services
{
    public class RaceService : IRaceService
    {
        private readonly ISailScoresContext _dbContext;
        private readonly ISeriesService _seriesService;


        private readonly ILogger _logger;
        private readonly IServiceScopeFactory _serviceScopeFactory;

        public IBackgroundTaskQueue Queue { get; }

        public RaceService(
            ISailScoresContext dbContext,
            ISeriesService seriesService,
            IBackgroundTaskQueue queue,
            ILogger<IRaceService> logger,
            IServiceScopeFactory serviceScopeFactory)
        {
            _dbContext = dbContext;
            _seriesService = seriesService;
            _logger = logger;
            Queue = queue;

            _serviceScopeFactory = serviceScopeFactory;
        }

        public async Task<bool> HasRacesAsync(Guid clubId)
        {
            return await _dbContext.Races
                .AnyAsync(r => r.ClubId == clubId)
                .ConfigureAwait(false);
        }



        public async Task<IList<Model.Race>> GetRacesAsync(Guid clubId)
        {
            var dbObjects = await _dbContext
                .Races
                .Where(r => r.ClubId == clubId)
                .OrderByDescending(r => r.Date)
                .ThenBy(r => r.Order)
                .Include(r => r.Fleet)
                .ToListAsync()
                .ConfigureAwait(false);
            return dbObjects.ToModelGraph();
        }


        public async Task<IList<Model.Race>> GetRecentRacesAsync(
            Guid clubId,
            int daysBack)
        {
            var cutoffDate = DateTime.Today.AddDays(0 - Math.Abs(daysBack));
            var dbObjects = await _dbContext
                .Races
                .Where(r => r.ClubId == clubId
                && r.Date >= cutoffDate)
                .OrderByDescending(r => r.Date)
                .ThenBy(r => r.Order)
                .Include(r => r.Fleet)
                .Include(r => r.SeriesRaces)
                .ThenInclude(sr => sr.Series)
                .ToListAsync()
                .ConfigureAwait(false);
            return dbObjects.ToModelGraph();
        }

        public async Task<IList<RaceSummary>> GetRaceSummariesAsync(
            Guid clubId,
            DateTime startDate,
            DateTime endDate,
            bool includeScheduled = true,
            bool includeAbandoned = true,
            Guid? fleetId = null)
        {
            return await _dbContext.Races
                .Where(r => r.ClubId == clubId
                    && r.Date >= startDate
                    && r.Date <= endDate)
                .Where(IsListed(includeScheduled, includeAbandoned))
                .Where(r => fleetId == null || r.Fleet.Id == fleetId)
                .Select(r => new RaceSummary
                {
                    Id = r.Id,
                    Name = r.Name,
                    Date = r.Date,
                    Order = r.Order,
                    Description = r.Description,
                    State = r.State,
                    FleetName = r.Fleet.Name,
                    FleetShortName = r.Fleet.ShortName,
                    Scores = r.Scores
                        .Select(s => new RaceSummaryScore { Place = s.Place, Code = s.Code })
                        .ToList(),
                    Series = r.SeriesRaces
                        .Select(sr => new RaceSummarySeries { UrlName = sr.Series.UrlName, Name = sr.Series.Name })
                        .ToList(),
                    RaceSetNumber = r.RaceSet == null ? null : r.RaceSet.Number,
                    StartRank = r.StartRank
                })
                .AsSplitQuery()
                .ToListAsync()
                .ConfigureAwait(false);
        }

        public async Task<IList<RaceFacet>> GetRaceFacetsAsync(
            Guid clubId,
            DateTime startDate,
            DateTime endDate,
            bool includeScheduled = true,
            bool includeAbandoned = true)
        {
            return await _dbContext.Races
                .Where(r => r.ClubId == clubId
                    && r.Date >= startDate
                    && r.Date <= endDate)
                .Where(IsListed(includeScheduled, includeAbandoned))
                .GroupBy(r => new
                {
                    r.Date.Value.Year,
                    r.Date.Value.Month,
                    FleetId = (Guid?)r.Fleet.Id,
                    r.Fleet.ShortName,
                    r.Fleet.Name
                })
                .Select(g => new RaceFacet
                {
                    Year = g.Key.Year,
                    Month = g.Key.Month,
                    FleetId = g.Key.FleetId,
                    FleetShortName = g.Key.ShortName,
                    FleetName = g.Key.Name,
                    Count = g.Count()
                })
                .ToListAsync()
                .ConfigureAwait(false);
        }

        private static Expression<Func<Db.Race, bool>> IsListed(
            bool includeScheduled,
            bool includeAbandoned)
        {
            return r => r.State == null
                || r.State == RaceState.Raced
                || r.State == RaceState.Preliminary
                || (includeScheduled && r.State == RaceState.Scheduled)
                || (includeAbandoned && r.State == RaceState.Abandoned);
        }

        public async Task<Season> GetMostRecentRacedSeasonAsync(Guid clubId)
        {
            // A day of slack, because race dates are in the club's time zone.
            var latest = DateTime.UtcNow.AddDays(1);
            var raceDate = await _dbContext.Races
                .Where(r => r.ClubId == clubId
                    && r.Date <= latest
                    && (r.State == null
                        || r.State == RaceState.Raced
                        || r.State == RaceState.Preliminary))
                .MaxAsync(r => r.Date)
                .ConfigureAwait(false);
            var dbSeason = raceDate == null ? null : await _dbContext.Seasons
                .Where(s => s.ClubId == clubId && s.Start <= raceDate)
                .OrderByDescending(s => s.Start)
                .FirstOrDefaultAsync()
                .ConfigureAwait(false);
            return dbSeason?.ToModelGraph()
                ?? await GetMostRecentRaceSeasonAsync(clubId).ConfigureAwait(false);
        }

        public async Task<Season> GetMostRecentRaceSeasonAsync(Guid clubId)
        {
            var race = await _dbContext.Races
                .Where(r => r.ClubId == clubId)
                .OrderByDescending(r => r.Date)
                .FirstOrDefaultAsync()
                .ConfigureAwait(false);

            Db.Season dbSeason;
            if (race == null)
            {
                dbSeason = await _dbContext.Seasons
                    .Where(s => s.ClubId == clubId
                        && s.Start <= DateTime.UtcNow)
                    .OrderByDescending(s => s.Start)
                    .FirstOrDefaultAsync()
                    .ConfigureAwait(false);
            }
            else
            {
                dbSeason = await _dbContext.Seasons
                    .Where(s => s.ClubId == clubId)
                    .OrderByDescending(s => s.Start)
                    .FirstOrDefaultAsync(s => s.Start <= race.Date)
                    .ConfigureAwait(false);
            }
            if (dbSeason == null)
            {
                dbSeason = await _dbContext.Seasons
                    .Where(s => s.ClubId == clubId)
                    .OrderByDescending(s => s.Start)
                    .FirstOrDefaultAsync()
                    .ConfigureAwait(false);
            }
            return dbSeason.ToModelGraph();
        }

        public async Task<Model.Race> GetRaceAsync(Guid raceId)
        {
            var race = await
                _dbContext
                .Races
                .Include(r => r.Fleet)
                .Include(r => r.Scores)
                .Include(r => r.Weather)
                .FirstOrDefaultAsync(c => c.Id == raceId)
                .ConfigureAwait(false);
            if (race == null)
            {
                return null;
            }
            var modelRace = race.ToModelGraph();

            await PopulateCompetitors(modelRace)
                .ConfigureAwait(false);

            var dbSeason = _dbContext.Clubs
                .Include(c => c.Seasons)
                .SingleOrDefault(c => c.Id == race.ClubId)
                ?.Seasons
                .SingleOrDefault(s => race.Date.HasValue
                       && s.Start <= race.Date
                       && s.End >= race.Date);
            modelRace.Season = dbSeason.ToModelGraph();

            var dbSeries = _dbContext.Clubs
                .Where(c => c.Id == race.ClubId)
                .SelectMany(c => c.Series)
                .Where(s => s.RaceSeries.Any(rs => rs.RaceId == race.Id));
            var modelSeries = dbSeries.ToModelGraph();
            modelRace.Series = modelSeries;

            return modelRace;

        }

        public async Task<IList<HandicapSystem>> GetRaceHandicapSystemsAsync(Guid raceId)
        {
            var seriesRows = await _dbContext.SeriesRaces
                .Where(sr => sr.RaceId == raceId)
                .Join(
                    _dbContext.Clubs,
                    sr => sr.Series.ClubId,
                    c => c.Id,
                    (sr, club) => new
                    {
                        sr.Series.HandicapSystemId,
                        FleetDefaultHandicapSystemId = sr.Series.Fleet.DefaultHandicapSystemId,
                        ClubDefaultHandicapSystemId = club.DefaultHandicapSystemId
                    })
                .ToListAsync()
                .ConfigureAwait(false);

            var handicapIds = seriesRows
                .Select(row => row.HandicapSystemId
                    ?? row.FleetDefaultHandicapSystemId
                    ?? row.ClubDefaultHandicapSystemId)
                .Where(id => id.HasValue)
                .Select(id => id.Value)
                .Distinct()
                .ToList();

            if (!handicapIds.Any())
            {
                return new List<HandicapSystem>();
            }

            var handicapSystems = await _dbContext.HandicapSystems
                .Where(h => handicapIds.Contains(h.Id))
                .ToListAsync()
                .ConfigureAwait(false);

            return handicapSystems.MapList(h => h.ToModel());
        }

        private async Task PopulateCompetitors(Race race)
        {
            if (race?.Scores == null || !race.Scores.Any())
            {
                return;
            }
            var compIds = race.Scores
                .Select(s => s.CompetitorId);
            var dbCompetitors = await _dbContext.Competitors
                .Where(c => compIds.Contains(c.Id))
                .ToListAsync()
                .ConfigureAwait(false);

            var dtoComps = dbCompetitors.ToModelGraph();

            foreach (var score in race.Scores)
            {
                score.Competitor = dtoComps.First(c => c.Id == score.CompetitorId);
            }
        }

        public Task<Guid> SaveAsync(RaceDto race)
        {
            if (race == null)
            {
                throw new ArgumentNullException(nameof(race));
            }

            return SaveInternalAsync(race);
        }

        private async Task<Guid> SaveInternalAsync(RaceDto race)
        {
            var dbRace = new Db.Race
            {
                Id = Guid.NewGuid(),
                ClubId = race.ClubId
            };

            if (race.Id != default)
            {
                dbRace = await _dbContext.Races
                    .Include(r => r.Scores)
                    .Include(r => r.SeriesRaces)
                    .Include(r => r.Weather)
                    .AsSingleQuery()
                    .SingleAsync(r => r.Id == race.Id)
                    .ConfigureAwait(false);
            }
            await EnsureAllInClubAsync(race, dbRace)
                .ConfigureAwait(false);

            IEnumerable<Guid> seriesIdsToUpdate =
                dbRace.SeriesRaces?.Select(r => r.SeriesId)?.ToList() ?? new List<Guid>();

            dbRace.Name = race.Name;
            dbRace.Order = race.Order;
            dbRace.Date = race.Date?.Date ?? DateTime.Today;
            dbRace.Description = race.Description;
            dbRace.State = race.State;
            dbRace.TrackingUrl = race.TrackingUrl;
            dbRace.UpdatedDate = DateTime.UtcNow;
            dbRace.UpdatedBy = race.UpdatedBy;
            dbRace.StartTime = race.StartTime;
            dbRace.TrackTimes = race.TrackTimes;
            dbRace.CourseDistance = race.CourseDistance;
            dbRace.PhrfTotB = race.PhrfTotB;

            PopulateWeather(race, dbRace);

            dbRace.Fleet = _dbContext.Fleets.SingleOrDefault(f => f.Id == race.FleetId);

            if (race.SeriesIds != null)
            {
                dbRace.SeriesRaces ??= new List<Db.SeriesRace>();
                dbRace.SeriesRaces.Clear();
                foreach (var seriesId in race.SeriesIds)
                {
                    dbRace.SeriesRaces.Add(new Db.SeriesRace
                    {
                        SeriesId = seriesId,
                        RaceId = dbRace.Id
                    });
                }
            }
            if (race.Scores != null)
            {
                dbRace.Scores ??= new List<Db.Score>();

                dbRace.Scores.Clear();
                foreach (var score in race.Scores)
                {
                    var newScore = new Db.Score
                    {
                        Id = Guid.NewGuid(),
                        CompetitorId = score.CompetitorId,
                        Race = dbRace,
                        Place = score.Place,
                        Code = score.Code,
                        CodePoints = score.CodePoints,
                        ElapsedTime = score.ElapsedTime,
                        FinishTime = score.FinishTime
                    };

                    _dbContext.Scores.Add(newScore);
                }
            }
            if (race.Id == default)
            {
                _dbContext.Races.Add(dbRace);
            }
            else
            {
                _dbContext.Races.Update(dbRace);
            }

            await _dbContext.SaveChangesAsync()
                .ConfigureAwait(false);
            seriesIdsToUpdate = seriesIdsToUpdate.Union(
                dbRace.SeriesRaces?.Select(rs => rs.SeriesId).ToList() ?? new List<Guid>());

            foreach (var seriesId in seriesIdsToUpdate)
            {
                await _seriesService.UpdateSeriesResults(seriesId, race.UpdatedBy);
                // background processing after returning response used to be:
                // AddUpdateSeriesJob(seriesId, race.UpdatedBy);
            }

            return dbRace.Id;
        }

        // Callers check permission for race.ClubId only, so the saved race and everything it links
        // to must be that club's.
        private async Task EnsureAllInClubAsync(RaceDto race, Db.Race dbRace)
        {
            var clubId = race.ClubId;
            var seriesIds = race.SeriesIds?.ToList() ?? new List<Guid>();
            var competitorIds = race.Scores?.Select(s => s.CompetitorId).Distinct().ToList() ?? new List<Guid>();

            if (dbRace.ClubId != clubId)
            {
                throw new UnauthorizedAccessException("The race isn't the club's.");
            }
            if (await _dbContext.Fleets
                .AnyAsync(f => f.Id == race.FleetId && f.ClubId != clubId)
                .ConfigureAwait(false))
            {
                throw new UnauthorizedAccessException("The race's fleet isn't the club's.");
            }
            if (seriesIds.Count > 0 && await _dbContext.Series
                .AnyAsync(s => seriesIds.Contains(s.Id) && s.ClubId != clubId)
                .ConfigureAwait(false))
            {
                throw new UnauthorizedAccessException("A series of the race isn't the club's.");
            }
            if (competitorIds.Count > 0 && await _dbContext.Competitors
                .AnyAsync(c => competitorIds.Contains(c.Id) && c.ClubId != clubId)
                .ConfigureAwait(false))
            {
                throw new UnauthorizedAccessException("A competitor in the race isn't the club's.");
            }
        }

        private static void PopulateWeather(RaceDto race, Db.Race dbRace)
        {
            if (dbRace.Weather == null)
            {
                var dbObj = race.Weather.ToDb();
                dbRace.Weather = dbObj;
            }
            else
            {
                var id = dbRace.Weather.Id;
                var createdDate = dbRace.Weather.CreatedDate;
                race.Weather.CopyTo(dbRace.Weather);
                dbRace.Weather.CreatedDate = createdDate;
                dbRace.Weather.Id = id;
            }
        }

        private void AddUpdateSeriesJob(
            Guid seriesId,
            string updatedBy)
        {
            Queue.QueueBackgroundWorkItem(async token =>
            {
                var guid = Guid.NewGuid().ToString();

                using (var scope = _serviceScopeFactory.CreateScope())
                {
                    var scopedServices = scope.ServiceProvider;
                    var seriesService = scopedServices.GetRequiredService<ISeriesService>();

                    try
                    {
                        // Do background-y stuff here.
                        await seriesService.UpdateSeriesResults(seriesId, updatedBy)
                            .ConfigureAwait(false);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex,
                            "An error occurred writing to the " +
                            "database. Error: {Message}", ex.Message);
                    }
                }

                _logger.LogInformation(
                    "Queued Background Task {Guid} is complete. 3/3", guid);
            });
        }

        public async Task Delete(Guid raceId, string deletedBy)
        {
            var dbRace = await _dbContext
                .Races
                .Include(r => r.SeriesRaces)
                .SingleAsync(r => r.Id == raceId)
                .ConfigureAwait(false);
            _dbContext.Races.Remove(dbRace);
            await _dbContext.SaveChangesAsync()
                .ConfigureAwait(false);
            foreach (var seriesId in dbRace.SeriesRaces.Select(rs => rs.SeriesId))
            {
                await _seriesService.UpdateSeriesResults(seriesId, deletedBy)
                    .ConfigureAwait(false);
            }
        }
        public async Task<int> GetRaceCountAsync(Guid clubId)
        {
            return await _dbContext.Races
                .CountAsync(r => r.ClubId == clubId)
                .ConfigureAwait(false);
        }

        public async Task<int> GetRaceCountAsync(
            Guid clubId,
            DateTime? raceDate,
            Guid fleetId)
        {
            return await _dbContext
                .Races
                .Where(r => r.ClubId == clubId && r.Fleet.Id == fleetId)
                .CountAsync(r => r.Date == raceDate)
                .ConfigureAwait(false);
        }

        public async Task<IList<Guid>> GetStatsExcludedRaces(Guid clubId, Guid seasonId)
        {
            return await _dbContext.
                Series.Where(s =>
                    s.ClubId == clubId
                    && s.Season.Id == seasonId
                    && (s.ExcludeFromCompetitorStats ?? false))
                .SelectMany(s => s.RaceSeries)
                .Select(sr => sr.RaceId)
                .ToListAsync()
                .ConfigureAwait(false);
        }

        public async Task<int> GetNewRaceNumberAsync(Guid clubId, Guid fleetId, DateTime? date, Guid? regattaId)
        {
            if (regattaId.HasValue)
            {
                 int maxOrder = _dbContext.Regattas.Where(r => r.Id == regattaId)
                    .SelectMany(r => r.RegattaSeries)
                    .Select(rs => rs.Series)
                    .SelectMany(s => s.RaceSeries)
                    .Select(rs => rs.Race)
                    .Where(r => r.Fleet.Id == fleetId)
                    .Max(r => (int?)r.Order) ?? 0;

                return maxOrder + 1;
            }
            int existingRaceCount = await GetRaceCountAsync(
                clubId,
                date,
                fleetId);

            return existingRaceCount + 1;
        }

        public async Task<SameDayRace> GetSameDayRaceAsync(
            Guid clubId,
            Guid fleetId,
            DateTime date,
            Guid? regattaId,
            Guid? raceId = null,
            int? order = null)
        {
            var day = date.Date;
            var regattaSeriesIds = _dbContext.Regattas
                .Where(r => r.ClubId == clubId)
                .SelectMany(r => r.RegattaSeries)
                .Where(rs => regattaId == null || rs.RegattaId == regattaId)
                .Select(rs => rs.SeriesId);

            var races = _dbContext.Races
                .Where(r => r.ClubId == clubId
                    && r.Fleet.Id == fleetId
                    && r.Date == day
                    && r.Id != raceId
                    && (r.State == null || r.State == RaceState.Raced || r.State == RaceState.Preliminary)
                    && r.Scores.Any(s => s.Code == null || s.Code.ToUpper() != DidNotComeCode));
            // A regatta race uses its regatta's races; a club race, races in no regatta.
            races = regattaId.HasValue
                ? races.Where(r => r.SeriesRaces.Any(sr => regattaSeriesIds.Contains(sr.SeriesId)))
                : races.Where(r => !r.SeriesRaces.Any(sr => regattaSeriesIds.Contains(sr.SeriesId)));

            var candidates = await races
                .Select(r => new { r.Id, r.Order, r.StartTime, r.UpdatedDate })
                .ToListAsync()
                .ConfigureAwait(false);

            // An edited race goes by the number on its form, else its saved one.
            int? editedOrder = null;
            if (raceId.HasValue)
            {
                editedOrder = order ?? await _dbContext.Races
                    .Where(r => r.Id == raceId && r.ClubId == clubId)
                    .Select(r => (int?)r.Order)
                    .FirstOrDefaultAsync()
                    .ConfigureAwait(false);
            }
            var chosen = PickSameDayRace(candidates, c => c.Order, c => c.StartTime, c => c.UpdatedDate,
                editedOrder);
            if (chosen == null)
            {
                return null;
            }

            var competitorIds = await _dbContext.Scores
                .Where(s => s.RaceId == chosen.Id
                    && (s.Code == null || s.Code.ToUpper() != DidNotComeCode))
                .Select(s => s.CompetitorId)
                .Distinct()
                .ToListAsync()
                .ConfigureAwait(false);

            return new SameDayRace
            {
                Id = chosen.Id,
                Order = chosen.Order,
                CompetitorIds = competitorIds
            };
        }

        private const string DidNotComeCode = "DNC";

        // With no order (a new race), the day's last race; otherwise the last before that order,
        // else the first at or after it. Races sharing a number go by start time, then last saved.
        private static T PickSameDayRace<T>(
            IList<T> races,
            Func<T, int> order,
            Func<T, DateTime?> startTime,
            Func<T, DateTime?> updated,
            int? editedOrder) where T : class
        {
            var sailingOrder = races
                .OrderBy(order)
                .ThenBy(r => startTime(r) ?? DateTime.MinValue)
                .ThenBy(r => updated(r) ?? DateTime.MinValue)
                .ToList();
            if (!editedOrder.HasValue)
            {
                return sailingOrder.LastOrDefault();
            }
            return sailingOrder.LastOrDefault(r => order(r) < editedOrder.Value)
                ?? sailingOrder.FirstOrDefault();
        }
    }
}
