using Microsoft.EntityFrameworkCore;
using SailScores.Api.Enumerations;
using SailScores.Core.Model;
using SailScores.Database;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Db = SailScores.Database.Entities;

namespace SailScores.Core.Services
{
    public class TeamService : ITeamService
    {
        private const string NotAStage = "A stage is a series of a regatta.";
        public const int MaxNameLength = 100;
        public const int MaxShortNameLength = 20;

        private readonly ISailScoresContext _dbContext;
        private readonly ISeriesService _seriesService;

        // seriesService: rescores a race's series when its sides change. Null skips that (tests).
        public TeamService(ISailScoresContext dbContext, ISeriesService seriesService = null)
        {
            _dbContext = dbContext;
            _seriesService = seriesService;
        }

        public async Task<IList<Team>> GetTeamsAsync(Guid regattaId)
        {
            var teams = await _dbContext.Teams
                .Where(t => t.RegattaId == regattaId)
                .Include(t => t.Members)
                .OrderBy(t => t.Order)
                .ThenBy(t => t.Name)
                .AsNoTracking()
                .ToListAsync()
                .ConfigureAwait(false);
            return teams.Select(ToModel).ToList();
        }

        public async Task<Team> GetTeamAsync(Guid teamId)
        {
            var team = await _dbContext.Teams
                .Where(t => t.Id == teamId)
                .Include(t => t.Members)
                .AsNoTracking()
                .SingleOrDefaultAsync()
                .ConfigureAwait(false);
            return team == null ? null : ToModel(team);
        }

        public async Task<Guid> SaveTeamAsync(Team team)
        {
            ArgumentNullException.ThrowIfNull(team);
            var (name, shortName) = CheckNames(team);

            var regatta = await _dbContext.Regattas
                .Where(r => r.Id == team.RegattaId)
                .Select(r => new { r.Id, r.ClubId })
                .SingleOrDefaultAsync()
                .ConfigureAwait(false);
            if (regatta == null || regatta.ClubId != team.ClubId)
            {
                throw new InvalidOperationException("The team's regatta isn't the club's.");
            }

            var memberIds = (team.MemberIds ?? []).Distinct().ToList();
            await CheckBoatsAsync(team, memberIds).ConfigureAwait(false);

            var dbTeam = team.Id == Guid.Empty
                ? await NewTeamAsync(team).ConfigureAwait(false)
                : await ExistingTeamAsync(team, memberIds).ConfigureAwait(false);
            dbTeam.Name = name;
            dbTeam.ShortName = shortName;
            var existing = dbTeam.Members.Select(m => m.CompetitorId).ToHashSet();
            foreach (var competitorId in memberIds.Where(id => !existing.Contains(id)))
            {
                var member = new Db.TeamMember { Id = Guid.NewGuid(), TeamId = dbTeam.Id, CompetitorId = competitorId };
                dbTeam.Members.Add(member);
                _dbContext.TeamMembers.Add(member);
            }
            await _dbContext.SaveChangesAsync().ConfigureAwait(false);
            return dbTeam.Id;
        }

        // The team's name and short name, trimmed; throws TeamRuleException when one is missing
        // or too long.
        private static (string Name, string ShortName) CheckNames(Team team)
        {
            var name = team.Name?.Trim();
            if (String.IsNullOrEmpty(name))
            {
                throw new TeamRuleException("A team needs a name.");
            }
            if (name.Length > MaxNameLength)
            {
                throw new TeamRuleException($"A team's name can be up to {MaxNameLength} characters.");
            }
            var shortName = String.IsNullOrWhiteSpace(team.ShortName) ? null : team.ShortName.Trim();
            if (shortName?.Length > MaxShortNameLength)
            {
                throw new TeamRuleException($"A team's short name can be up to {MaxShortNameLength} characters.");
            }
            return (name, shortName);
        }

        // The boats must be the club's competitors, and none on another team in the regatta.
        private async Task CheckBoatsAsync(Team team, List<Guid> memberIds)
        {
            var boats = await _dbContext.Competitors
                .Where(c => memberIds.Contains(c.Id))
                .Select(c => new { c.Id, c.ClubId, c.SailNumber, c.Name })
                .ToListAsync()
                .ConfigureAwait(false);
            if (boats.Count != memberIds.Count || boats.Any(b => b.ClubId != team.ClubId))
            {
                throw new TeamRuleException("A team's boats must be the club's competitors.");
            }

            // A boat is on one team in a regatta (decided 2026-11-27): its finishes count for
            // its team.
            var onOtherTeams = await _dbContext.TeamMembers
                .Where(m => memberIds.Contains(m.CompetitorId)
                    && m.Team.RegattaId == team.RegattaId
                    && m.TeamId != team.Id)
                .Select(m => new { m.CompetitorId, TeamName = m.Team.Name })
                .ToListAsync()
                .ConfigureAwait(false);
            if (onOtherTeams.Count > 0)
            {
                var names = boats.ToDictionary(b => b.Id, b => String.IsNullOrWhiteSpace(b.SailNumber) ? b.Name : b.SailNumber);
                var list = String.Join(", ", onOtherTeams
                    .OrderBy(m => names[m.CompetitorId], StringComparer.CurrentCulture)
                    .Select(m => $"{names[m.CompetitorId]} ({m.TeamName})"));
                throw new TeamRuleException(
                    $"A boat can be on one team in a regatta. Already on another team: {list}.");
            }
        }

        // A new team, last in the regatta unless an order is given.
        private async Task<Db.Team> NewTeamAsync(Team team)
        {
            var order = team.Order > 0
                ? team.Order
                : (await _dbContext.Teams
                    .Where(t => t.RegattaId == team.RegattaId)
                    .MaxAsync(t => (int?)t.Order)
                    .ConfigureAwait(false) ?? 0) + 1;
            var dbTeam = new Db.Team
            {
                Id = Guid.NewGuid(),
                ClubId = team.ClubId,
                RegattaId = team.RegattaId,
                Order = order,
                Members = new List<Db.TeamMember>()
            };
            _dbContext.Teams.Add(dbTeam);
            return dbTeam;
        }

        // The saved team, with its order updated and the boats no longer on it removed.
        private async Task<Db.Team> ExistingTeamAsync(Team team, List<Guid> memberIds)
        {
            var dbTeam = await _dbContext.Teams
                .Include(t => t.Members)
                .SingleOrDefaultAsync(t => t.Id == team.Id)
                .ConfigureAwait(false);
            if (dbTeam == null || dbTeam.RegattaId != team.RegattaId || dbTeam.ClubId != team.ClubId)
            {
                throw new InvalidOperationException("There's no such team in the regatta.");
            }
            if (team.Order > 0)
            {
                dbTeam.Order = team.Order;
            }
            var removed = dbTeam.Members.Where(m => !memberIds.Contains(m.CompetitorId)).ToList();
            _dbContext.TeamMembers.RemoveRange(removed);
            foreach (var member in removed)
            {
                dbTeam.Members.Remove(member);
            }
            return dbTeam;
        }

        public async Task DeleteTeamAsync(Guid teamId)
        {
            var team = await _dbContext.Teams
                .SingleOrDefaultAsync(t => t.Id == teamId)
                .ConfigureAwait(false);
            if (team == null)
            {
                return;
            }
            var races = await _dbContext.RaceTeams
                .CountAsync(rt => rt.TeamId == teamId)
                .ConfigureAwait(false);
            if (races > 0)
            {
                throw new TeamRuleException($"{team.Name} sails in {races} {(races == 1 ? "race" : "races")}. "
                    + "Change or delete those races first.");
            }
            // Its penalties have nothing to deduct from once it's gone.
            var penalties = await _dbContext.TeamPenalties
                .Where(p => p.TeamId == teamId)
                .ToListAsync()
                .ConfigureAwait(false);
            _dbContext.TeamPenalties.RemoveRange(penalties);
            _dbContext.Teams.Remove(team);
            await _dbContext.SaveChangesAsync().ConfigureAwait(false);
        }

        public async Task<RaceSides> GetRaceSidesAsync(Guid raceId)
        {
            var race = await _dbContext.Races
                .Where(r => r.Id == raceId)
                .Select(r => new { r.Flight })
                .SingleOrDefaultAsync()
                .ConfigureAwait(false);
            if (race == null)
            {
                return null;
            }
            var sides = await _dbContext.RaceTeams
                .Where(rt => rt.RaceId == raceId)
                .Select(rt => new { rt.Side, rt.TeamId })
                .ToListAsync()
                .ConfigureAwait(false);
            return new RaceSides(
                sides.FirstOrDefault(s => s.Side == TeamSide.Port)?.TeamId,
                sides.FirstOrDefault(s => s.Side == TeamSide.Starboard)?.TeamId,
                race.Flight);
        }

        public async Task SetRaceSidesAsync(Guid raceId, Guid? portTeamId, Guid? starboardTeamId, int? flight,
            string updatedBy = null)
        {
            var race = await _dbContext.Races
                .SingleOrDefaultAsync(r => r.Id == raceId)
                .ConfigureAwait(false)
                ?? throw new InvalidOperationException("There's no such race.");
            CheckSides(portTeamId, starboardTeamId, flight);
            if (portTeamId.HasValue)
            {
                await CheckSideTeamsAsync(race.ClubId, portTeamId.Value, starboardTeamId.Value).ConfigureAwait(false);
            }

            var old = await _dbContext.RaceTeams
                .Where(rt => rt.RaceId == raceId)
                .ToListAsync()
                .ConfigureAwait(false);
            if (race.Flight == flight && SameSides(old, portTeamId, starboardTeamId))
            {
                return;
            }
            _dbContext.RaceTeams.RemoveRange(old);
            if (portTeamId.HasValue)
            {
                _dbContext.RaceTeams.Add(new Db.RaceTeam
                {
                    Id = Guid.NewGuid(), RaceId = raceId, TeamId = portTeamId.Value, Side = TeamSide.Port
                });
                _dbContext.RaceTeams.Add(new Db.RaceTeam
                {
                    Id = Guid.NewGuid(), RaceId = raceId, TeamId = starboardTeamId.Value, Side = TeamSide.Starboard
                });
            }
            race.Flight = flight;
            await _dbContext.SaveChangesAsync().ConfigureAwait(false);

            // Saving the race scored its series before its sides were stored: score them again,
            // so the team step reads these sides.
            if (_seriesService != null)
            {
                await RescoreRaceSeriesAsync(raceId, updatedBy).ConfigureAwait(false);
            }
        }

        private static void CheckSides(Guid? portTeamId, Guid? starboardTeamId, int? flight)
        {
            if (portTeamId.HasValue != starboardTeamId.HasValue)
            {
                throw new TeamRuleException("Choose a team for each side, or neither.");
            }
            if (portTeamId.HasValue && portTeamId == starboardTeamId)
            {
                throw new TeamRuleException("The port and starboard teams must be different.");
            }
            if (flight is < 1)
            {
                throw new TeamRuleException("A flight is numbered from 1.");
            }
        }

        private async Task CheckSideTeamsAsync(Guid clubId, Guid portTeamId, Guid starboardTeamId)
        {
            var ids = new[] { portTeamId, starboardTeamId };
            var teams = await _dbContext.Teams
                .Where(t => ids.Contains(t.Id))
                .Select(t => new { t.Id, t.ClubId, t.RegattaId })
                .ToListAsync()
                .ConfigureAwait(false);
            if (teams.Count != 2 || teams.Any(t => t.ClubId != clubId)
                || teams[0].RegattaId != teams[1].RegattaId)
            {
                throw new TeamRuleException("Both teams must be teams of the race's regatta.");
            }
        }

        // The race's saved sides are already these.
        private static bool SameSides(List<Db.RaceTeam> old, Guid? portTeamId, Guid? starboardTeamId) =>
            old.Count == (portTeamId.HasValue ? 2 : 0)
            && old.Any(rt => rt.Side == TeamSide.Port && rt.TeamId == portTeamId) == portTeamId.HasValue
            && old.Any(rt => rt.Side == TeamSide.Starboard && rt.TeamId == starboardTeamId) == starboardTeamId.HasValue;

        private async Task RescoreRaceSeriesAsync(Guid raceId, string updatedBy)
        {
            var seriesIds = await _dbContext.SeriesRaces
                .Where(sr => sr.RaceId == raceId)
                .Select(sr => sr.SeriesId)
                .ToListAsync()
                .ConfigureAwait(false);
            foreach (var seriesId in seriesIds)
            {
                await _seriesService.UpdateSeriesResults(seriesId, updatedBy).ConfigureAwait(false);
            }
        }

        public async Task<int?> GetLatestFlightAsync(Guid regattaId) =>
            await _dbContext.RaceTeams
                .Where(rt => rt.Team.RegattaId == regattaId)
                .MaxAsync(rt => rt.Race.Flight)
                .ConfigureAwait(false);

        public const int MaxStageNameLength = 60;

        // A stage's name, trimmed; throws TeamRuleException when it's empty or too long.
        private static string CheckStageName(string name)
        {
            name = name?.Trim();
            if (String.IsNullOrEmpty(name))
            {
                throw new TeamRuleException("A stage needs a name, such as \"Final four\".");
            }
            if (name.Length > MaxStageNameLength)
            {
                throw new TeamRuleException($"A stage's name can be up to {MaxStageNameLength} characters.");
            }
            return name;
        }

        // Named as a regatta's fleet series is: the season, unless the regatta's name has it,
        // then the regatta's name, then the stage's.
        private static string StageSeriesName(Db.Regatta regatta, string name) =>
            regatta.Name.Contains(regatta.Season.Name, StringComparison.Ordinal)
                ? $"{regatta.Name} {name}"
                : $"{regatta.Season.Name} {regatta.Name} {name}";

        public async Task<Guid> CreateStageAsync(Guid firstStageId, string name, string updatedBy)
        {
            name = CheckStageName(name);
            var first = await _dbContext.Series
                .Include(s => s.Season)
                .SingleOrDefaultAsync(s => s.Id == firstStageId)
                .ConfigureAwait(false)
                ?? throw new TeamRuleException("There's no such series.");
            var regatta = await _dbContext.Regattas
                .Include(r => r.Season)
                .Include(r => r.RegattaSeries)
                .FirstOrDefaultAsync(r => r.RegattaSeries.Any(rs => rs.SeriesId == firstStageId))
                .ConfigureAwait(false)
                ?? throw new TeamRuleException(NotAStage);

            var series = new Db.Series
            {
                ClubId = first.ClubId,
                FleetId = first.FleetId,
                ScoringSystemId = first.ScoringSystemId,
                SeriesResultsTemplateId = first.SeriesResultsTemplateId,
                PreferAlternativeSailNumbers = first.PreferAlternativeSailNumbers,
                TrendOption = first.TrendOption
            };
            return await AddStageSeriesAsync(regatta, series, name, updatedBy).ConfigureAwait(false);
        }

        public async Task<Guid> CreateFirstStageAsync(Guid regattaId, string name, string updatedBy)
        {
            name = CheckStageName(name);
            var regatta = await _dbContext.Regattas
                .Include(r => r.Season)
                .Include(r => r.RegattaSeries)
                .Include(r => r.RegattaFleet)
                    .ThenInclude(rf => rf.Fleet)
                .AsSplitQuery()
                .SingleOrDefaultAsync(r => r.Id == regattaId)
                .ConfigureAwait(false)
                ?? throw new TeamRuleException("There's no such regatta.");
            // A team racing regatta usually has one fleet; with more, the first by name.
            var fleet = regatta.RegattaFleet?
                .Select(rf => rf.Fleet)
                .Where(f => f != null)
                .OrderBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase)
                .FirstOrDefault()
                ?? throw new TeamRuleException("Add the regatta's fleet first: a stage's races are the fleet's.");

            var series = new Db.Series
            {
                ClubId = regatta.ClubId,
                FleetId = fleet.Id,
                ScoringSystemId = regatta.ScoringSystemId,
                TrendOption = Api.Enumerations.TrendOption.PreviousRace
            };
            return await AddStageSeriesAsync(regatta, series, name, updatedBy).ConfigureAwait(false);
        }

        // Names the stage's series as the regatta's are, gives it a URL name not yet used in the
        // season, adds it to the regatta and scores it. Returns its Id.
        private async Task<Guid> AddStageSeriesAsync(Db.Regatta regatta, Db.Series series, string name, string updatedBy)
        {
            series.Id = Guid.NewGuid();
            series.Name = StageSeriesName(regatta, name);
            series.Season = regatta.Season;
            series.Type = Db.SeriesType.Regatta;
            series.ExcludeFromCompetitorStats = true;
            series.RaceSeries = [];
            series.UpdatedDate = DateTime.UtcNow;
            series.UpdatedBy = updatedBy;

            var baseUrlName = Utility.UrlUtility.GetUrlName(series.Name);
            var urlName = baseUrlName;
            for (var n = 2; await _dbContext.Series.AnyAsync(s =>
                     s.ClubId == series.ClubId && s.Season.Id == regatta.Season.Id && s.UrlName == urlName)
                     .ConfigureAwait(false); n++)
            {
                urlName = $"{baseUrlName}-{n}";
            }
            series.UrlName = urlName;

            _dbContext.Series.Add(series);
            regatta.RegattaSeries.Add(new Db.RegattaSeries { Regatta = regatta, Series = series });
            await _dbContext.SaveChangesAsync().ConfigureAwait(false);
            if (_seriesService != null)
            {
                await _seriesService.UpdateSeriesResults(series.Id, updatedBy).ConfigureAwait(false);
            }
            return series.Id;
        }

        // Sets the stage's series name, unsaved; false when it's unchanged. Throws
        // TeamRuleException for a bad name or a series that isn't a regatta's.
        private async Task<bool> SetStageNameAsync(Guid seriesId, string name, string updatedBy)
        {
            name = CheckStageName(name);
            var series = await _dbContext.Series
                .SingleOrDefaultAsync(s => s.Id == seriesId)
                .ConfigureAwait(false)
                ?? throw new TeamRuleException("There's no such series.");
            var regatta = await _dbContext.Regattas
                .Include(r => r.Season)
                .FirstOrDefaultAsync(r => r.RegattaSeries.Any(rs => rs.SeriesId == seriesId))
                .ConfigureAwait(false)
                ?? throw new TeamRuleException(NotAStage);
            var seriesName = StageSeriesName(regatta, name);
            if (seriesName == series.Name)
            {
                return false;
            }
            // The series keeps its address (UrlName), so links to it still work.
            series.Name = seriesName;
            series.UpdatedBy = updatedBy;
            return true;
        }

        public const int MaxPenaltyReasonLength = 200;
        public const int MaxDisplayOrder = 99;
        public const decimal MaxWinsDeducted = 99m;

        public async Task<TeamStageSettings> GetStageSettingsAsync(Guid seriesId)
        {
            var stage = await _dbContext.TeamStages
                .AsNoTracking()
                .SingleOrDefaultAsync(s => s.SeriesId == seriesId)
                .ConfigureAwait(false);
            var penalties = await _dbContext.TeamPenalties
                .Where(p => p.SeriesId == seriesId)
                .AsNoTracking()
                .ToListAsync()
                .ConfigureAwait(false);
            return new TeamStageSettings
            {
                SeriesId = seriesId,
                IsCompleted = stage?.IsCompleted ?? false,
                CarryForwardFromSeriesId = stage?.CarryForwardFromSeriesId,
                DisplayOrder = stage?.DisplayOrder,
                Penalties = penalties.Select(p => new TeamPenalty
                {
                    Id = p.Id,
                    SeriesId = p.SeriesId,
                    TeamId = p.TeamId,
                    WinsDeducted = p.WinsDeducted,
                    Reason = p.Reason
                }).ToList()
            };
        }

        public async Task SaveStageSettingsAsync(Guid seriesId, bool isCompleted, Guid? carryForwardFromSeriesId,
            int? displayOrder, string updatedBy)
        {
            await CheckStageSettingsAsync(seriesId, carryForwardFromSeriesId, displayOrder).ConfigureAwait(false);
            await SetStageSettingsAsync(seriesId, isCompleted, carryForwardFromSeriesId, displayOrder)
                .ConfigureAwait(false);
            await _dbContext.SaveChangesAsync().ConfigureAwait(false);
            await RescoreAsync(seriesId, updatedBy).ConfigureAwait(false);
        }

        public async Task SaveStageAsync(Guid seriesId, string name, bool isCompleted,
            Guid? carryForwardFromSeriesId, int? displayOrder, string updatedBy)
        {
            // Everything is checked before anything is saved, so a refused setting doesn't leave
            // the new name saved.
            await CheckStageSettingsAsync(seriesId, carryForwardFromSeriesId, displayOrder).ConfigureAwait(false);
            await SetStageNameAsync(seriesId, name, updatedBy).ConfigureAwait(false);
            await SetStageSettingsAsync(seriesId, isCompleted, carryForwardFromSeriesId, displayOrder)
                .ConfigureAwait(false);
            await _dbContext.SaveChangesAsync().ConfigureAwait(false);
            // Also rescores the stages carrying results forward from it, which name it in their notes.
            await RescoreAsync(seriesId, updatedBy).ConfigureAwait(false);
        }

        public static void CheckDisplayOrder(int? displayOrder)
        {
            if (displayOrder is < 1 or > MaxDisplayOrder)
            {
                throw new TeamRuleException($"A stage's order on the results page is from 1 to {MaxDisplayOrder}.");
            }
        }

        private async Task CheckStageSettingsAsync(Guid seriesId, Guid? carryForwardFromSeriesId, int? displayOrder)
        {
            CheckDisplayOrder(displayOrder);
            var regattaId = await RegattaOfSeriesAsync(seriesId).ConfigureAwait(false)
                ?? throw new TeamRuleException(NotAStage);
            if (carryForwardFromSeriesId is not Guid sourceId)
            {
                return;
            }
            if (sourceId == seriesId)
            {
                throw new TeamRuleException("A stage can't carry forward its own results.");
            }
            if (await RegattaOfSeriesAsync(sourceId).ConfigureAwait(false) != regattaId)
            {
                throw new TeamRuleException("Results carry forward from another stage of the same regatta.");
            }
            if (await CarriesFromAsync(sourceId, seriesId).ConfigureAwait(false))
            {
                throw new TeamRuleException(
                    "That stage carries results forward from this one, so this one can't carry from it.");
            }
        }

        // Whether following the stages that stage carries from leads to the other one.
        public async Task<bool> CarriesFromAsync(Guid seriesId, Guid fromSeriesId)
        {
            var seen = new HashSet<Guid>();
            for (Guid? next = seriesId; next is Guid id && seen.Add(id); )
            {
                if (id == fromSeriesId)
                {
                    return true;
                }
                next = await _dbContext.TeamStages
                    .Where(s => s.SeriesId == id)
                    .Select(s => s.CarryForwardFromSeriesId)
                    .SingleOrDefaultAsync()
                    .ConfigureAwait(false);
            }
            return false;
        }

        // Sets the stage's settings, unsaved.
        private async Task SetStageSettingsAsync(Guid seriesId, bool isCompleted, Guid? carryForwardFromSeriesId,
            int? displayOrder)
        {
            var stage = await _dbContext.TeamStages
                .SingleOrDefaultAsync(s => s.SeriesId == seriesId)
                .ConfigureAwait(false);
            if (stage == null)
            {
                stage = new Db.TeamStage { SeriesId = seriesId };
                _dbContext.TeamStages.Add(stage);
            }
            stage.IsCompleted = isCompleted;
            stage.CarryForwardFromSeriesId = carryForwardFromSeriesId;
            stage.DisplayOrder = displayOrder;
        }

        public async Task<Guid> AddPenaltyAsync(Guid seriesId, Guid teamId, decimal winsDeducted, string reason,
            string updatedBy)
        {
            if (winsDeducted <= 0m || winsDeducted > MaxWinsDeducted)
            {
                throw new TeamRuleException($"Deduct more than 0 race wins, up to {MaxWinsDeducted:0}.");
            }
            reason = String.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
            if (reason?.Length > MaxPenaltyReasonLength)
            {
                throw new TeamRuleException($"A penalty's reason can be up to {MaxPenaltyReasonLength} characters.");
            }
            var regattaId = await RegattaOfSeriesAsync(seriesId).ConfigureAwait(false)
                ?? throw new TeamRuleException(NotAStage);
            if (!await _dbContext.Teams.AnyAsync(t => t.Id == teamId && t.RegattaId == regattaId).ConfigureAwait(false))
            {
                throw new TeamRuleException("Choose one of the regatta's teams.");
            }
            var penalty = new Db.TeamPenalty
            {
                Id = Guid.NewGuid(),
                SeriesId = seriesId,
                TeamId = teamId,
                WinsDeducted = winsDeducted,
                Reason = reason
            };
            _dbContext.TeamPenalties.Add(penalty);
            await _dbContext.SaveChangesAsync().ConfigureAwait(false);
            await RescoreAsync(seriesId, updatedBy).ConfigureAwait(false);
            return penalty.Id;
        }

        public async Task<Guid?> DeletePenaltyAsync(Guid penaltyId, string updatedBy)
        {
            var penalty = await _dbContext.TeamPenalties
                .SingleOrDefaultAsync(p => p.Id == penaltyId)
                .ConfigureAwait(false);
            if (penalty == null)
            {
                return null;
            }
            _dbContext.TeamPenalties.Remove(penalty);
            await _dbContext.SaveChangesAsync().ConfigureAwait(false);
            await RescoreAsync(penalty.SeriesId, updatedBy).ConfigureAwait(false);
            return penalty.SeriesId;
        }

        private async Task<Guid?> RegattaOfSeriesAsync(Guid seriesId) =>
            await _dbContext.RegattaSeries
                .Where(rs => rs.SeriesId == seriesId)
                .Select(rs => (Guid?)rs.RegattaId)
                .FirstOrDefaultAsync()
                .ConfigureAwait(false);

        private async Task RescoreAsync(Guid seriesId, string updatedBy)
        {
            if (_seriesService != null)
            {
                await _seriesService.UpdateSeriesResults(seriesId, updatedBy).ConfigureAwait(false);
            }
        }

        public async Task<IList<Guid>> GetSeriesIdsOfRaceAsync(Guid raceId) =>
            await _dbContext.SeriesRaces
                .Where(sr => sr.RaceId == raceId)
                .Select(sr => sr.SeriesId)
                .ToListAsync()
                .ConfigureAwait(false);

        public async Task<int> GetRaceCountAsync(Guid seriesId) =>
            await _dbContext.SeriesRaces
                .CountAsync(sr => sr.SeriesId == seriesId)
                .ConfigureAwait(false);

        public async Task<int> GetRaceCountWithSidesAsync(Guid seriesId) =>
            await _dbContext.SeriesRaces
                .Where(sr => sr.SeriesId == seriesId)
                .CountAsync(sr => _dbContext.RaceTeams.Any(rt => rt.RaceId == sr.RaceId))
                .ConfigureAwait(false);

        public async Task<IReadOnlyList<(Guid Port, Guid Starboard)>> GetStageRacesWithSidesAsync(Guid seriesId)
        {
            var saved = await _dbContext.HistoricalResults
                .Where(r => r.SeriesId == seriesId && r.IsCurrent)
                .Select(r => r.Results)
                .FirstOrDefaultAsync()
                .ConfigureAwait(false);
            if (String.IsNullOrWhiteSpace(saved))
            {
                return [];
            }
            var races = Newtonsoft.Json.JsonConvert.DeserializeObject<FlatModel.FlatResults>(saved)?.Teams?.Races ?? [];
            return races
                .Where(r => r.PortTeamId != Guid.Empty && r.StarboardTeamId != Guid.Empty && !(r.Sailed && r.NoFinisher))
                .Select(r => (r.PortTeamId, r.StarboardTeamId))
                .ToList();
        }

        public async Task<int> CreateScheduledRacesAsync(Guid seriesId, Guid fleetId, DateTime date,
            IReadOnlyList<Scoring.TeamRacing.ScheduledPairing> races, string updatedBy)
        {
            if (races == null || races.Count == 0)
            {
                return 0;
            }
            var series = await _dbContext.Series
                .Where(s => s.Id == seriesId)
                .Select(s => new { s.Id, s.ClubId })
                .SingleOrDefaultAsync()
                .ConfigureAwait(false)
                ?? throw new TeamRuleException("There's no such series.");
            var regattaIds = await _dbContext.RegattaSeries
                .Where(rs => rs.SeriesId == seriesId)
                .Select(rs => rs.RegattaId)
                .ToListAsync()
                .ConfigureAwait(false);
            if (regattaIds.Count == 0)
            {
                throw new TeamRuleException("Races can be suggested only for a series of a regatta.");
            }
            var teamIds = races.SelectMany(r => new[] { r.PortTeamId, r.StarboardTeamId }).Distinct().ToList();
            var teamCount = await _dbContext.Teams
                .CountAsync(t => teamIds.Contains(t.Id) && regattaIds.Contains(t.RegattaId) && t.ClubId == series.ClubId)
                .ConfigureAwait(false);
            if (teamCount != teamIds.Count || races.Any(r => r.PortTeamId == r.StarboardTeamId))
            {
                throw new TeamRuleException("Each race needs two different teams of the series' regatta.");
            }
            var fleet = await _dbContext.Fleets
                .SingleOrDefaultAsync(f => f.Id == fleetId && f.ClubId == series.ClubId)
                .ConfigureAwait(false)
                ?? throw new TeamRuleException("Choose one of the club's fleets.");

            var day = date.Date;
            var nextDay = day.AddDays(1);
            var order = await _dbContext.SeriesRaces
                .Where(sr => sr.SeriesId == seriesId && sr.Race.Date >= day && sr.Race.Date < nextDay)
                .Select(sr => (int?)sr.Race.Order)
                .MaxAsync()
                .ConfigureAwait(false) ?? 0;

            foreach (var suggested in races.OrderBy(r => r.Flight))
            {
                var race = new Db.Race
                {
                    Id = Guid.NewGuid(),
                    ClubId = series.ClubId,
                    Fleet = fleet,
                    Date = day,
                    Order = ++order,
                    State = RaceState.Scheduled,
                    Flight = suggested.Flight,
                    UpdatedBy = updatedBy,
                    UpdatedDate = DateTime.UtcNow,
                    SeriesRaces = []
                };
                race.SeriesRaces.Add(new Db.SeriesRace { SeriesId = seriesId, RaceId = race.Id });
                _dbContext.Races.Add(race);
                _dbContext.RaceTeams.Add(new Db.RaceTeam
                {
                    Id = Guid.NewGuid(), RaceId = race.Id, TeamId = suggested.PortTeamId, Side = TeamSide.Port
                });
                _dbContext.RaceTeams.Add(new Db.RaceTeam
                {
                    Id = Guid.NewGuid(), RaceId = race.Id, TeamId = suggested.StarboardTeamId, Side = TeamSide.Starboard
                });
            }
            await _dbContext.SaveChangesAsync().ConfigureAwait(false);

            if (_seriesService != null)
            {
                await _seriesService.UpdateSeriesResults(seriesId, updatedBy).ConfigureAwait(false);
            }
            return races.Count;
        }

        private static Team ToModel(Db.Team team) => new()
        {
            Id = team.Id,
            ClubId = team.ClubId,
            RegattaId = team.RegattaId,
            Name = team.Name,
            ShortName = team.ShortName,
            Order = team.Order,
            MemberIds = (team.Members ?? []).Select(m => m.CompetitorId).ToList()
        };
    }
}
