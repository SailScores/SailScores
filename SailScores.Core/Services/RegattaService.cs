using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using SailScores.Api.Enumerations;
using SailScores.Core.Model;
using SailScores.Core.Utility;
using SailScores.Database;
using SailScores.Core.Mapping;
using dbObj = SailScores.Database.Entities;

namespace SailScores.Core.Services
{
    public class RegattaService : IRegattaService
    {
        private readonly ISeriesService _seriesService;
        private readonly IForwarderService _forwarderService;
        private readonly ISailScoresContext _dbContext;
        private readonly ICompetitorService _competitorService;
        private readonly IDbObjectBuilder _dbObjectBuilder;
        private readonly IMemoryCache _cache;

        public RegattaService(
            ISeriesService seriesService,
            IForwarderService forwarderService,
            ISailScoresContext dbContext,
            ICompetitorService competitorService,
            IDbObjectBuilder dbObjBuilder,
            IMemoryCache cache)
        {
            _seriesService = seriesService;
            _forwarderService = forwarderService;
            _dbContext = dbContext;
            _competitorService = competitorService;
            _dbObjectBuilder = dbObjBuilder;
            _cache = cache;
        }

        public async Task<IList<Regatta>> GetAllRegattasAsync(Guid clubId)
        {
            var regattaDb = await _dbContext
                .Clubs
                .Where(c => c.Id == clubId)
                .SelectMany(c => c.Regattas)
                .Include(c => c.Season)
                .Include(c => c.RegattaFleet)
                .Include(c => c.RegattaSeries)
                .ThenInclude(rs => rs.Series)
                .OrderBy(r => r.StartDate)
                .AsSplitQuery()
                .ToListAsync()
                .ConfigureAwait(false);

            var returnObj = regattaDb.ToModelGraph();
            return returnObj;
        }

        public async Task<IList<Regatta>> GetRegattasDuringSpanAsync(DateTime start, DateTime end)
        {
            var regattaDb = await _dbContext
                .Regattas
                .Where(r => r.StartDate <= end && (r.EndDate >= start || r.StartDate >= start))
                .Include(r => r.Season)
                .ToListAsync()
                .ConfigureAwait(false);

            var returnObj = regattaDb.ToModelGraph();
            return returnObj;
        }

        public async Task<Regatta> GetRegattaAsync(Guid regattaId)
        {

            var regattaDb = await _dbContext
                .Regattas
                .Where(r =>
                    r.Id == regattaId)
                .Include(r => r.RegattaFleet)
                .ThenInclude(rf => rf.Fleet)
                //.ThenInclude(f => f.CompetitorFleets)
                //.ThenInclude(cf => cf.Competitor)
                .Include(r => r.RegattaSeries)
                .ThenInclude(rs => rs.Series)
                .ThenInclude(s => s.SeriesResultsTemplate)
                .ThenInclude(t => t.CustomFields)
                .Include(r => r.RegattaSeries)
                .ThenInclude(rs => rs.Series)
                .ThenInclude(s => s.SeriesResultsTemplate)
                .ThenInclude(t => t.ScoreCodes)
                // The link preview names and pictures a series as its own page does.
                .Include(r => r.RegattaSeries)
                .ThenInclude(rs => rs.Series)
                .ThenInclude(s => s.Season)
                .Include(r => r.Season)
                .Include(r => r.Announcements)
                .AsSplitQuery()
                .SingleAsync()
                .ConfigureAwait(false);

            var fullRegatta = regattaDb.ToModelGraph();

            // Load club defaults for template fallback
            var club = await _dbContext
                .Clubs
                .Where(c => c.Id == regattaDb.ClubId)
                .Select(c => new
                {
                    DefaultSeriesResultsTemplateId = c.DefaultSeriesResultsTemplateId,
                    DefaultRegattaSeriesResultsTemplateId = c.DefaultRegattaSeriesResultsTemplateId
                })
                .SingleAsync()
                .ConfigureAwait(false);

            var defaultRegattaTemplate = club.DefaultRegattaSeriesResultsTemplateId.HasValue
                ? await _dbContext.SeriesResultsTemplates
                    .Include(t => t.ScoreCodes)
                    .Where(t => t.Id == club.DefaultRegattaSeriesResultsTemplateId)
                    .SingleOrDefaultAsync()
                    .ConfigureAwait(false)
                : null;

            fullRegatta.Documents = await _dbContext.Documents.Where(
                d => d.RegattaId == regattaId)
                .Select(d => new Document
                {
                    Id = d.Id,
                    RegattaId = d.RegattaId,
                    ClubId = d.ClubId,
                    Name = d.Name,
                    CreatedDate = d.CreatedDate,
                    CreatedLocalDate = d.CreatedLocalDate,
                    CreatedBy = d.CreatedBy
                }).ToListAsync();

            foreach (var fleet in fullRegatta.Fleets)
            {
                var includeInactive = fleet.FleetType == FleetType.SelectedBoats;
                fleet.Competitors =
                    await _competitorService.GetCompetitorsAsync(regattaDb.ClubId, fleet.Id, includeInactive);
                // sort each fleet but allow for alternate sail numbers in sort
                if (fullRegatta.PreferAlternateSailNumbers)
                {
                    fleet.Competitors = fleet.Competitors.OrderBy(c => c.AlternativeSailNumber).ThenBy(c => c).ToImmutableList();
                }
                else
                {
                    fleet.Competitors = fleet.Competitors.OrderBy(c => c).ToList();
                }
            }

            foreach (var series in fullRegatta.Series)
            {
                series.FlatResults = await _seriesService.GetHistoricalResults(series)
                    .ConfigureAwait(false);
                series.PreferAlternativeSailNumbers = fullRegatta.PreferAlternateSailNumbers;

                // Apply default regatta template if series template is not set
                if (series.SeriesResultsTemplate == null && defaultRegattaTemplate != null)
                {
                    series.SeriesResultsTemplate = defaultRegattaTemplate.ToModel();
                }
            }
            return fullRegatta;
        }

        public async Task<Regatta> GetRegattaAsync(string clubInitials, string seasonName, string regattaName)
        {
            var clubId = await _dbContext.Clubs
                .Where(c =>
                   c.Initials == clubInitials
                ).Select(c => c.Id).SingleAsync()
                .ConfigureAwait(false);

            var regattaId = await _dbContext
                .Regattas
                .Where(r =>
                    r.ClubId == clubId &&
                    r.UrlName == regattaName &&
                    r.Season.UrlName == seasonName)
                .Select(r => r.Id)
                .SingleOrDefaultAsync()
                .ConfigureAwait(false);
            if (regattaId == default)
            {
                return null;
            }
            return await GetRegattaAsync(regattaId).ConfigureAwait(false);
        }

        public Task<Guid> SaveNewRegattaAsync(Regatta regatta)
        {
            if (regatta == null)
            {
                throw new ArgumentNullException(nameof(regatta));
            }
            return SaveNewRegattaInternalAsync(regatta);
        }

        private async Task<Guid> SaveNewRegattaInternalAsync(Regatta regatta) { 
            await _dbContext.EnsureScoringSystemUsableAsync(regatta.ScoringSystemId, regatta.ClubId)
                .ConfigureAwait(false);
            Database.Entities.Regatta dbRegatta =
                await _dbObjectBuilder.BuildDbRegattaAsync(regatta)
                .ConfigureAwait(false);
            var baseUrlName = UrlUtility.GetUrlName(dbRegatta.Name);
            var urlName = baseUrlName;
            var counter = 1;
            while (await _dbContext.Regattas.AnyAsync(s =>
                s.ClubId == regatta.ClubId
                && s.UrlName == urlName
                && s.Season.Id == dbRegatta.Season.Id))
            {
                urlName = $"{baseUrlName}-{counter}";
                counter++;
            }
            dbRegatta.UrlName = urlName;
            dbRegatta.Url = UrlUtility.EnsureHttpPrefix(dbRegatta.Url);
            dbRegatta.UpdatedDate = DateTime.UtcNow;
            if (dbRegatta.Season == null
                && regatta.Season.Id != Guid.Empty
                && regatta.Season.Start != default)
            {
                var season = regatta.Season.ToDb();
                _dbContext.Seasons.Add(season);
                dbRegatta.Season = season;
            }
            if (dbRegatta.Season == null)
            {
                throw new InvalidOperationException(
                    "Could not find or create season for new Regatta.");
            }

            _dbContext.Regattas.Add(dbRegatta);
            await _dbContext.SaveChangesAsync()
                .ConfigureAwait(false);
            return dbRegatta.Id;
        }

        public Task<Guid> UpdateAsync(Regatta model)
        {
            if (model == null)
            {
                throw new ArgumentNullException(nameof(model));
            }
            return UpdateInternalAsync(model);
        }

        private async Task<Guid> UpdateInternalAsync(Regatta model)
        {
            var baseUrlName = UrlUtility.GetUrlName(model.Name);
            var newUrlName = baseUrlName;
            var counter = 1;
            while (await _dbContext.Regattas.AnyAsync(r =>
                r.Id != model.Id
                && r.ClubId == model.ClubId
                && r.UrlName == newUrlName
                && r.Season.Id == model.Season.Id))
            {
                newUrlName = $"{baseUrlName}-{counter}";
                counter++;
            }

            var existingRegatta = await _dbContext.Regattas
                .Include(r => r.RegattaFleet)
                .Include(r => r.RegattaSeries)
                .AsSplitQuery()
                .SingleAsync(c => c.Id == model.Id)
                .ConfigureAwait(false);
            OtherClubGuard.EnsureSameClub(existingRegatta.ClubId, model.ClubId, "regatta");
            await _dbContext.EnsureScoringSystemUsableAsync(model.ScoringSystemId, model.ClubId)
                .ConfigureAwait(false);

            if(!DoIdentifiersMatch(model, existingRegatta))
            {
                await _forwarderService.CreateRegattaForwarder(model, existingRegatta);
            }

            existingRegatta.Name = model.Name;
            existingRegatta.UrlName = newUrlName;
            existingRegatta.Url = model.Url;
            existingRegatta.Description = model.Description;
            existingRegatta.StartDate = model.StartDate;
            existingRegatta.EndDate = model.EndDate;
            existingRegatta.UpdatedDate = DateTime.UtcNow;
            var existingScoringSystemId = existingRegatta.ScoringSystemId;
            existingRegatta.ScoringSystemId = model.ScoringSystemId;
            existingRegatta.PreferAlternateSailNumbers = model.PreferAlternateSailNumbers;
            existingRegatta.HideFromFrontPage = model.HideFromFrontPage;
            existingRegatta.HideFromClubHomePage = model.HideFromClubHomePage;

            if (model.Season != null
                && model.Season.Id != Guid.Empty
                && existingRegatta.Season?.Id != model.Season?.Id)
            {
                existingRegatta.Season = _dbContext.Seasons.Single(s => s.Id == model.Season.Id);
            }

            CleanupFleets(model, existingRegatta);

            if (existingScoringSystemId != model.ScoringSystemId)
            {
                var regattaSeriesIds = existingRegatta.RegattaSeries
                    .Select(rs => rs.SeriesId)
                    .ToList();

                if (regattaSeriesIds.Count > 0)
                {
                    var associatedSeries = await _dbContext.Series
                        .Where(s => regattaSeriesIds.Contains(s.Id))
                        .ToListAsync()
                        .ConfigureAwait(false);

                    var seriesIdsWithRaces = await _dbContext.Series
                        .Where(s => regattaSeriesIds.Contains(s.Id) && s.RaceSeries.Any())
                        .Select(s => s.Id)
                        .ToListAsync()
                        .ConfigureAwait(false);

                    // Series that follow the regatta (no system of their own, or the regatta's
                    // old one) follow it to the new system. A fleet scored by its own system
                    // keeps it.
                    foreach (var series in associatedSeries.Where(s =>
                        s.ScoringSystemId == null || s.ScoringSystemId == existingScoringSystemId))
                    {
                        series.ScoringSystemId = null;
                        _cache.Remove($"ScoringSystem-{series.Id}");

                        if (seriesIdsWithRaces.Contains(series.Id))
                        {
                            await _seriesService.UpdateSeriesResults(series.Id, string.Empty)
                                .ConfigureAwait(false);
                        }
                    }
                }
            }

            await _dbContext.SaveChangesAsync()
                .ConfigureAwait(false);

            return existingRegatta.Id;
        }

        private bool DoIdentifiersMatch(Regatta model, dbObj.Regatta existingRegatta)
        {
            return model.Season.Id == existingRegatta.Season.Id
                && model.ClubId == existingRegatta.ClubId
                && model.UrlName == existingRegatta.UrlName;
        }

        private static void CleanupFleets(Regatta model, dbObj.Regatta existingRegatta)
        {
            var fleetsToRemove = new List<dbObj.RegattaFleet>();

            if (model.Fleets != null)
            {
                fleetsToRemove =
                    existingRegatta.RegattaFleet
                    .Where(f => !(model.Fleets.Any(f2 => f2.Id == f.FleetId)))
                    .ToList();
            }
            var fleetsToAdd =
                model.Fleets != null ?
                model.Fleets
                .Where(c =>
                    !(existingRegatta.RegattaFleet.Any(f => c.Id == f.FleetId)))
                    .Select(c => new dbObj.RegattaFleet
                    {
                        FleetId = c.Id,
                        RegattaId = existingRegatta.Id
                    })
                : new List<dbObj.RegattaFleet>();

            foreach (var removingFleet in fleetsToRemove)
            {
                existingRegatta.RegattaFleet.Remove(removingFleet);
            }
            foreach (var addFleet in fleetsToAdd)
            {
                existingRegatta.RegattaFleet.Add(addFleet);
            }
        }


        // A scheduled race doesn't count, but an abandoned one does: the fleet was out that day.
        // Read from the races, as a heat set shows as one column in the results until all its
        // heats are sailed.
        public async Task<DateTime?> GetLastRaceDateAsync(Guid regattaId) =>
            await _dbContext.Races
                .Where(r => r.Date != null && r.State != RaceState.Scheduled
                    && r.SeriesRaces.Any(sr => _dbContext.RegattaSeries
                        .Any(rs => rs.RegattaId == regattaId && rs.SeriesId == sr.SeriesId)))
                .MaxAsync(r => r.Date)
                .ConfigureAwait(false);

        public async Task DeleteAsync(Guid regattaId)
        {
            var dbRegatta = await _dbContext.Regattas
                .SingleAsync(c => c.Id == regattaId)
                .ConfigureAwait(false);

            // Team racing: the regatta's teams go with it (with their members), and their races
            // stay as ordinary races, so the races' teams are removed first.
            var raceTeams = await _dbContext.RaceTeams
                .Where(rt => rt.Team.RegattaId == regattaId)
                .ToListAsync()
                .ConfigureAwait(false);
            _dbContext.RaceTeams.RemoveRange(raceTeams);
            var teams = await _dbContext.Teams
                .Include(t => t.Members)
                .Where(t => t.RegattaId == regattaId)
                .ToListAsync()
                .ConfigureAwait(false);
            var penalties = await _dbContext.TeamPenalties
                .Where(p => p.Team.RegattaId == regattaId)
                .ToListAsync()
                .ConfigureAwait(false);
            _dbContext.TeamPenalties.RemoveRange(penalties);
            _dbContext.TeamMembers.RemoveRange(teams.SelectMany(t => t.Members ?? []));
            _dbContext.Teams.RemoveRange(teams);
            // The series stay, as ordinary series, so they lose their stage settings.
            var stages = await _dbContext.TeamStages
                .Where(s => _dbContext.RegattaSeries.Any(rs => rs.RegattaId == regattaId && rs.SeriesId == s.SeriesId))
                .ToListAsync()
                .ConfigureAwait(false);
            _dbContext.TeamStages.RemoveRange(stages);

            _dbContext.Regattas.Remove(dbRegatta);

            await _dbContext.SaveChangesAsync()
                .ConfigureAwait(false);
        }

        // based on the fleet of the race, find the correct series from the regatta
        // and then add race to that series. Create the series if necessary.
        public Task AddRaceToRegattaAsync(Race race, Guid regattaId) =>
            AddRaceToRegattaAsync(race, regattaId, null);

        public Task AddRaceToRegattaAsync(Race race, Guid regattaId, Guid? seriesId)
        {
            if (race == null) { throw new ArgumentNullException(nameof(race));
            }

            return AddRaceToRegattaInternalAsync(race, regattaId, seriesId);
        }

        private async Task AddRaceToRegattaInternalAsync(Race race, Guid regattaId, Guid? seriesId)
        {
            var dbFleet = await _dbContext.Fleets.SingleAsync(f => f.Id == race.Fleet.Id)
                .ConfigureAwait(false);
            var dbRegatta = await _dbContext.Regattas
                .Include(r => r.Season)
                .Include(r => r.RegattaSeries)
                .SingleAsync(c => c.Id == regattaId)
                .ConfigureAwait(false);
            OtherClubGuard.EnsureSameClub(dbRegatta.ClubId, race.ClubId, "regatta");

            Database.Entities.Series series = null;
            if (seriesId.HasValue && dbRegatta.RegattaSeries.Any(rs => rs.SeriesId == seriesId.Value))
            {
                series = await _dbContext.Series
                    .Include(s => s.RaceSeries)
                    .SingleAsync(s => s.Id == seriesId.Value)
                    .ConfigureAwait(false);
            }
            series ??= await FindFleetSeriesAsync(regattaId, dbFleet.Id)
                .ConfigureAwait(false);

            if (series == null)
            {
                series = AddFleetSeries(dbRegatta, dbFleet, race.ClubId, race);
            } else
            {
                // series exists, but we may need to update the date restrictions
                DateOnly? startDate = DetermineStartDate(dbRegatta, race);
                DateOnly? endDate = DetermineEndDate(dbRegatta, race);

                if (startDate.HasValue && endDate.HasValue)
                {
                    series.DateRestricted = true;
                    series.EnforcedStartDate = startDate;
                    series.EnforcedEndDate = endDate;
                } else
                {
                    series.DateRestricted = false;
                    series.EnforcedStartDate = null;
                    series.EnforcedEndDate = null;
                }
            }
            if (!series.RaceSeries.Any(rs => rs.RaceId == race.Id))
            {
                series.RaceSeries.Add(new dbObj.SeriesRace
                    {
                        RaceId = race.Id,
                        SeriesId = series.Id
                    });
            }

            await _dbContext.SaveChangesAsync().ConfigureAwait(false);
            await _seriesService.UpdateSeriesResults(series.Id, race.UpdatedBy)
                .ConfigureAwait(false);

        }

        // The regatta's series for the fleet, created without races when the fleet has none yet
        // (a heats event sets up its races before any is saved). Returns the series id.
        public async Task<Guid> EnsureFleetSeriesAsync(Guid regattaId, Guid fleetId, string updatedBy)
        {
            var dbRegatta = await _dbContext.Regattas
                .Include(r => r.Season)
                .Include(r => r.RegattaSeries)
                .Include(r => r.RegattaFleet)
                .AsSplitQuery()
                .SingleAsync(r => r.Id == regattaId)
                .ConfigureAwait(false);
            if (!dbRegatta.RegattaFleet.Any(rf => rf.FleetId == fleetId))
            {
                throw new InvalidOperationException("The fleet isn't in the regatta.");
            }
            var series = await FindFleetSeriesAsync(regattaId, fleetId)
                .ConfigureAwait(false);
            if (series != null)
            {
                return series.Id;
            }

            var dbFleet = await _dbContext.Fleets.SingleAsync(f => f.Id == fleetId)
                .ConfigureAwait(false);
            series = AddFleetSeries(dbRegatta, dbFleet, dbRegatta.ClubId, null);
            await _dbContext.SaveChangesAsync().ConfigureAwait(false);
            await _seriesService.UpdateSeriesResults(series.Id, updatedBy)
                .ConfigureAwait(false);
            return series.Id;
        }

        // The regatta's series for the fleet. A team racing regatta can have several (its stages):
        // then the first sailed, which is the fleet's own, unless a stage is chosen.
        private async Task<Database.Entities.Series> FindFleetSeriesAsync(Guid regattaId, Guid fleetId)
        {
            var series = await _dbContext.Regattas
                .Where(r => r.Id == regattaId)
                .SelectMany(r => r.RegattaSeries.Select(rs => rs.Series))
                .Where(s => s.FleetId == fleetId)
                .Include(s => s.RaceSeries)
                    .ThenInclude(rs => rs.Race)
                .ToListAsync()
                .ConfigureAwait(false);
            return series
                .OrderBy(s => s.RaceSeries.Select(rs => rs.Race?.Date).Min() ?? DateTime.MaxValue)
                .ThenBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase)
                .FirstOrDefault();
        }

        // A new series for the fleet, added to the regatta. Its dates come from the regatta and
        // the race, when there is one.
        private Database.Entities.Series AddFleetSeries(
            dbObj.Regatta dbRegatta,
            dbObj.Fleet dbFleet,
            Guid clubId,
            Race race)
        {
            var seriesNameBuilder = new StringBuilder();

            if(!dbRegatta.Name.Contains(dbRegatta.Season.Name))
            {
                seriesNameBuilder.Append(dbRegatta.Season.Name);
                seriesNameBuilder.Append(" ");
            }
            seriesNameBuilder.Append(dbRegatta.Name);

            if(!String.IsNullOrWhiteSpace(dbFleet.NickName))
            {
                seriesNameBuilder.Append(" ");
                seriesNameBuilder.Append(dbFleet.NickName);
            } else
            {
                seriesNameBuilder.Append(" ");
                seriesNameBuilder.Append(dbFleet.Name);
            }

            var seriesName = seriesNameBuilder.ToString();

            DateOnly? startDate = DetermineStartDate(dbRegatta, race);
            DateOnly? endDate = DetermineEndDate(dbRegatta, race);

            bool enforceDates = false;
            if (startDate.HasValue && endDate.HasValue)
            {
                enforceDates = true;
            }
            var series = new Database.Entities.Series
            {
                ClubId = clubId,
                Name = seriesName,
                Season = dbRegatta.Season,
                UpdatedDate = DateTime.UtcNow,
                ScoringSystem = dbRegatta.ScoringSystem,
                TrendOption = Api.Enumerations.TrendOption.PreviousRace,
                FleetId = dbFleet.Id,
                RaceSeries = new List<Database.Entities.SeriesRace>(),
                UrlName = UrlUtility.GetUrlName(seriesName),
                Type = Database.Entities.SeriesType.Regatta,
                // Visitors and one-off formats would skew the club's competitor statistics.
                ExcludeFromCompetitorStats = true,
                DateRestricted = enforceDates,
                EnforcedStartDate = startDate,
                EnforcedEndDate = endDate

            };
            dbRegatta.RegattaSeries.Add(new dbObj.RegattaSeries
            {
                Regatta = dbRegatta,
                Series = series
            });
            _dbContext.Series.Add(series);
            return series;
        }

        // The regatta the series is in, with its season; null when it isn't a regatta series.
        public async Task<Regatta> GetRegattaForSeriesAsync(Guid seriesId)
        {
            var dbRegatta = await _dbContext.Regattas
                .Where(r => r.RegattaSeries.Any(rs => rs.SeriesId == seriesId))
                .Include(r => r.Season)
                .FirstOrDefaultAsync()
                .ConfigureAwait(false);
            return dbRegatta.ToModelGraph();
        }

        public async Task AddFleetToRegattaAsync(Guid fleetId, Guid regattaId)
        {
            var exists = await _dbContext.Regattas.SelectMany(r => r.RegattaFleet)
                .AnyAsync(rf => rf.FleetId == fleetId && rf.RegattaId == regattaId)
                .ConfigureAwait(false);

            if (!exists)
            {
                var regatta = await _dbContext.Regattas
                    .Include(r => r.RegattaFleet)
                    .SingleAsync(r => r.Id == regattaId)
                    .ConfigureAwait(false);
                if (await _dbContext.Fleets
                    .AnyAsync(f => f.Id == fleetId && f.ClubId != regatta.ClubId)
                    .ConfigureAwait(false))
                {
                    throw new UnauthorizedAccessException("The fleet isn't the regatta's club's.");
                }
                regatta.RegattaFleet.Add(new dbObj.RegattaFleet
                {
                    RegattaId = regattaId,
                    FleetId = fleetId
                });
                await _dbContext.SaveChangesAsync()
                    .ConfigureAwait(false);
            }
        }

        private static DateOnly? DetermineStartDate(dbObj.Regatta regatta, Race race)
        {
            // neither date provided
            if (regatta?.StartDate == null && race?.Date == null)
            {
                return null;
            }

            // convert available dates to DateOnly for consistent comparison
            DateOnly? regattaDate = regatta?.StartDate != null
                ? DateOnly.FromDateTime(regatta.StartDate.Value)
                : null;
            DateOnly? raceDate = race?.Date != null
                ? DateOnly.FromDateTime(race.Date.Value)
                : null;

            if (regattaDate == null) { return raceDate; }
            if (raceDate == null) { return regattaDate; }

            // choose the earlier of the two
            return raceDate < regattaDate ? raceDate : regattaDate;
        }

        private static DateOnly? DetermineEndDate(dbObj.Regatta regatta, Race race)
        {
            // no dates provided
            if (regatta?.EndDate == null && regatta?.StartDate == null && race?.Date == null)
            {
                return null;
            }

            DateOnly? regattaEndDate = regatta?.EndDate != null
                ? DateOnly.FromDateTime(regatta.EndDate.Value)
                : null;
            DateOnly? regattaStartDate = regatta?.StartDate != null
                ? DateOnly.FromDateTime(regatta.StartDate.Value)
                : null;
            DateOnly? raceDate = race?.Date != null
                ? DateOnly.FromDateTime(race.Date.Value)
                : null;

            // If regatta end date exists, return the later of regatta end and race date (if race date present)
            if (regattaEndDate != null)
            {
                if (raceDate == null) { return regattaEndDate; }
                return regattaEndDate > raceDate ? regattaEndDate : raceDate;
            }

            // No regatta end date: prefer the later of start date and race date if both present
            if (regattaStartDate != null && raceDate != null)
            {
                return regattaStartDate > raceDate ? regattaStartDate : raceDate;
            }

            if (regattaStartDate != null) { return regattaStartDate; }
            return raceDate;
        }

        public async Task<Regatta> GetRegattaForRace(Guid raceId)
        {
            var seriesIds = _dbContext.Series
                .Where(s => s.RaceSeries.Any(rs => rs.RaceId == raceId))
                .Select(s => s.Id)
                .ToList();

            var r = await _dbContext.Regattas
                .Where(r => r.RegattaSeries.Any(rs => seriesIds.Contains(rs.SeriesId)))
                .FirstOrDefaultAsync()
                .ConfigureAwait(false);
            return r.ToModelGraph();
        }

        public async Task<Regatta> GetRegattaForFleet(Guid fleetId)
        {
            var regatta = await _dbContext.Regattas
                .Include(r => r.Season)
                .Where(r => r.RegattaFleet.Any(rf => rf.FleetId == fleetId))
                .FirstOrDefaultAsync();

            return regatta.ToModelGraph();
        }

        public async Task<bool> ClubHasRegattasAsync(Guid clubId)
        {
            return await _dbContext.Regattas
                .AnyAsync(r => r.ClubId == clubId)
                .ConfigureAwait(false);
        }
    }
}
