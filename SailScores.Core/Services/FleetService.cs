using SailScores.Core.Mapping;
using Microsoft.EntityFrameworkCore;
using SailScores.Core.Model;
using SailScores.Core.Utility;
using SailScores.Database;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Db = SailScores.Database.Entities;

namespace SailScores.Core.Services
{
    public class FleetService : IFleetService
    {
        private readonly ISailScoresContext _dbContext;

        public FleetService(
            ISailScoresContext dbContext)
        {
            _dbContext = dbContext;
        }

        public async Task<Guid> SaveNew(Fleet fleet)
        {
            // Sanitize ShortName for URL safety
            fleet.ShortName = UrlUtility.GetUrlName(fleet.ShortName);

            if (_dbContext.Fleets.Any(f =>
                f.ClubId == fleet.ClubId
                && (f.ShortName == fleet.ShortName
                || f.Name == fleet.Name)))
            {
                throw new InvalidOperationException("Cannot create fleet. A fleet with this name or short name already exists.");
            }
            await EnsureMembersInClubAsync(fleet).ConfigureAwait(false);
            var dbFleet = fleet.ToDb();
            dbFleet.Id = Guid.NewGuid();
            dbFleet.FleetBoatClasses = new List<Db.FleetBoatClass>();
            if ((fleet.BoatClasses?.Count ?? 0) != 0)
            {
                foreach (var newClass in fleet.BoatClasses)
                {
                    dbFleet.FleetBoatClasses.Add(
                        new Db.FleetBoatClass
                        {
                            BoatClassId = newClass.Id,
                            FleetId = dbFleet.Id
                        });
                }
            }
            dbFleet.CompetitorFleets = new List<Db.CompetitorFleet>();
            if ((fleet.Competitors?.Count ?? 0) != 0)
            {
                foreach (var newComp in fleet.Competitors)
                {
                    dbFleet.CompetitorFleets.Add(
                        new Db.CompetitorFleet
                        {
                            CompetitorId = newComp.Id,
                            FleetId = dbFleet.Id
                        });
                }
            }
            _dbContext.Fleets.Add(dbFleet);

            await _dbContext.SaveChangesAsync()
                .ConfigureAwait(false);
            return dbFleet.Id;

        }

        public async Task Update(Fleet fleet)
        {
            // Sanitize ShortName for URL safety
            fleet.ShortName = UrlUtility.GetUrlName(fleet.ShortName);

            if (_dbContext.Fleets.Any(f =>
                f.Id != fleet.Id
                && f.ClubId == fleet.ClubId
                && (f.ShortName == fleet.ShortName
                || f.Name == fleet.Name)))
            {
                throw new InvalidOperationException("Cannot update fleet. A fleet with this name or short name already exists.");
            }
            var existingFleet = await _dbContext.Fleets
                .Include(f => f.FleetBoatClasses)
                .Include(f => f.CompetitorFleets)
                .AsSingleQuery()
                .SingleAsync(c => c.Id == fleet.Id)
                .ConfigureAwait(false);
            OtherClubGuard.EnsureSameClub(existingFleet.ClubId, fleet.ClubId, "fleet");
            await EnsureMembersInClubAsync(fleet).ConfigureAwait(false);

            existingFleet.ShortName = fleet.ShortName;
            existingFleet.Name = fleet.Name;
            existingFleet.NickName = fleet.NickName;
            existingFleet.Description = fleet.Description;
            existingFleet.FleetType = fleet.FleetType;
            existingFleet.IsActive = fleet.IsActive;

            CleanUpClasses(fleet, existingFleet);
            CleanUpCompetitors(fleet, existingFleet);

            await _dbContext.SaveChangesAsync()
                .ConfigureAwait(false);
        }

        // Callers check permission for fleet.ClubId only.
        private async Task EnsureMembersInClubAsync(Fleet fleet)
        {
            var classIds = fleet.BoatClasses?.Select(c => c.Id).ToList() ?? new List<Guid>();
            if (classIds.Count > 0 && await _dbContext.BoatClasses
                .AnyAsync(c => classIds.Contains(c.Id) && c.ClubId != fleet.ClubId)
                .ConfigureAwait(false))
            {
                throw new UnauthorizedAccessException("A boat class of the fleet isn't the club's.");
            }

            var competitorIds = fleet.Competitors?.Select(c => c.Id).ToList() ?? new List<Guid>();
            if (competitorIds.Count > 0 && await _dbContext.Competitors
                .AnyAsync(c => competitorIds.Contains(c.Id) && c.ClubId != fleet.ClubId)
                .ConfigureAwait(false))
            {
                throw new UnauthorizedAccessException("A competitor in the fleet isn't the club's.");
            }
        }

        public async Task Delete(Guid fleetId)
        {
            var dbClass = await _dbContext.Fleets
                .Include(f => f.FleetBoatClasses)
                .Include(f => f.CompetitorFleets)
                .AsSingleQuery()
                .SingleAsync(c => c.Id == fleetId)
                .ConfigureAwait(false);
            foreach (var link in dbClass.FleetBoatClasses.ToList())
            {
                dbClass.FleetBoatClasses.Remove(link);
            }
            foreach (var link in dbClass.CompetitorFleets?.ToList())
            {
                dbClass.CompetitorFleets.Remove(link);
            }
            _dbContext.Fleets.Remove(dbClass);

            await _dbContext.SaveChangesAsync()
                .ConfigureAwait(false);
        }

        public async Task<Fleet> Get(Guid fleetId)
        {
            var dbFleet = await _dbContext.Fleets
                .Include(f => f.FleetBoatClasses)
                .ThenInclude(fbc => fbc.BoatClass)
                .Include(f => f.CompetitorFleets)
                .ThenInclude(fcf => fcf.Competitor)
                .AsSplitQuery()
                .FirstOrDefaultAsync(c => c.Id == fleetId)
                .ConfigureAwait(false);

            return dbFleet.ToModelGraph();
        }

        public async Task<IEnumerable<Fleet>> GetAllFleetsForClub(Guid clubId)
        {
            var dbFleets = _dbContext.Fleets
                .Include(f => f.FleetBoatClasses)
                .Where(c => c.ClubId == clubId);
            return dbFleets.ToModelGraph();
        }

        public async Task<IEnumerable<Series>> GetSeriesForFleet(Guid fleetId)
        {
            var dbSeries = _dbContext.Series
                .Include(s => s.Season)
                .Include(s => s.RaceSeries)
                .ThenInclude(rs => rs.Race)
                .Where(
                s => s.RaceSeries.Any(rs => rs.Race.Fleet.Id == fleetId));
            return dbSeries.ToModelGraph();
        }


        private static void CleanUpClasses(Fleet fleet, Db.Fleet existingFleet)
        {
            var classesToRemove = existingFleet.FleetBoatClasses.ToList();

            if (existingFleet.FleetType == Api.Enumerations.FleetType.SelectedClasses
                && fleet.BoatClasses != null)
            {
                classesToRemove =
                existingFleet.FleetBoatClasses
                .Where(f => !(fleet.BoatClasses.Any(c => c.Id == f.BoatClassId)))
                .ToList();
            }
            var classesToAdd =
                fleet.BoatClasses != null ?
                fleet.BoatClasses
                .Where(c =>
                    !(existingFleet.FleetBoatClasses.Any(f => c.Id == f.BoatClassId)))
                    .Select(c => new Db.FleetBoatClass { BoatClassId = c.Id, FleetId = existingFleet.Id })
                : new List<Db.FleetBoatClass>();

            foreach (var removingClass in classesToRemove)
            {
                existingFleet.FleetBoatClasses.Remove(removingClass);
            }
            foreach (var addClass in classesToAdd)
            {
                existingFleet.FleetBoatClasses.Add(addClass);
            }
        }

        private static void CleanUpCompetitors(Fleet fleet, Db.Fleet existingFleet)
        {
            var competitorsToRemove = existingFleet.CompetitorFleets.ToList();
            var competitorsToAdd =
                fleet.Competitors != null ?
                fleet.Competitors
                .Where(c =>
                    !(existingFleet.CompetitorFleets.Any(f => c.Id == f.CompetitorId)))
                    .Select(c => new Db.CompetitorFleet { CompetitorId = c.Id, FleetId = existingFleet.Id })
                : new List<Db.CompetitorFleet>();

            if (existingFleet.FleetType == Api.Enumerations.FleetType.SelectedBoats
                && fleet.Competitors != null)
            {
                competitorsToRemove =
                existingFleet.CompetitorFleets
                .Where(c => !(fleet.Competitors.Any(cp => cp.Id == c.CompetitorId)))
                .ToList();
            }


            foreach (var removingCompetitor in competitorsToRemove)
            {
                existingFleet.CompetitorFleets.Remove(removingCompetitor);
            }
            foreach (var addCompetitor in competitorsToAdd)
            {
                existingFleet.CompetitorFleets.Add(addCompetitor);
            }
        }

        public async Task<IEnumerable<DeletableInfo>> GetDeletableInfo(Guid clubId)
        {
            var usedInRaces = await _dbContext.Races
                .Where(r => r.Fleet.ClubId == clubId)
                .Select(r => r.Fleet.Id)
                .Distinct()
                .ToListAsync()
                .ConfigureAwait(false);

            var usedInSeries = await _dbContext.Series
                .Where(s => s.ClubId == clubId && s.FleetId != null)
                .Select(s => s.FleetId.Value)
                .Distinct()
                .ToListAsync()
                .ConfigureAwait(false);

            var fleets = await _dbContext.Fleets
                .Where(f => f.ClubId == clubId)
                .ToListAsync()
                .ConfigureAwait(false);

            return fleets.Select(f =>
            {
                var hasRaces = usedInRaces.Contains(f.Id);
                var hasSeries = usedInSeries.Contains(f.Id);
                var reasons = new List<string>();

                if (hasRaces)
                {
                    reasons.Add("Fleet has races assigned");
                }
                if (hasSeries)
                {
                    reasons.Add("Fleet is used as a filter in one or more series");
                }

                return new DeletableInfo
                {
                    Id = f.Id,
                    IsDeletable = !hasRaces && !hasSeries,
                    Reason = reasons.Count > 0 ? string.Join("; ", reasons) : string.Empty
                };
            });
        }

        public async Task AddCompetitorToFleet(Guid fleetId, Guid competitorId)
        {
            var fleet = await _dbContext.Fleets
                .Include(f => f.CompetitorFleets)
                .SingleOrDefaultAsync(f => f.Id == fleetId)
                .ConfigureAwait(false);

            if (fleet == null)
            {
                throw new KeyNotFoundException($"Fleet {fleetId} not found.");
            }
            if (fleet.FleetType != Api.Enumerations.FleetType.SelectedBoats)
            {
                throw new InvalidOperationException(
                    "Competitors can only be manually added to fleets with FleetType SelectedBoats.");
            }

            if (!fleet.CompetitorFleets.Any(cf => cf.CompetitorId == competitorId))
            {
                fleet.CompetitorFleets.Add(new Db.CompetitorFleet
                {
                    CompetitorId = competitorId,
                    FleetId = fleetId
                });
                await _dbContext.SaveChangesAsync().ConfigureAwait(false);
            }
        }

        public async Task RemoveCompetitorFromFleet(Guid fleetId, Guid competitorId)
        {
            var fleet = await _dbContext.Fleets
                .Include(f => f.CompetitorFleets)
                .SingleOrDefaultAsync(f => f.Id == fleetId)
                .ConfigureAwait(false);

            if (fleet == null)
            {
                throw new KeyNotFoundException($"Fleet {fleetId} not found.");
            }
            if (fleet.FleetType != Api.Enumerations.FleetType.SelectedBoats)
            {
                throw new InvalidOperationException(
                    "Competitors can only be manually removed from fleets with FleetType SelectedBoats.");
            }

            var link = fleet.CompetitorFleets.SingleOrDefault(cf => cf.CompetitorId == competitorId);
            if (link != null)
            {
                fleet.CompetitorFleets.Remove(link);
                await _dbContext.SaveChangesAsync().ConfigureAwait(false);
            }
        }

        public async Task<IDictionary<Guid, IList<Guid>>> GetCompetitorFleetMembership(Guid clubId)
        {
            var rows = await _dbContext.CompetitorFleets
                .Where(cf => cf.Fleet.ClubId == clubId)
                .Select(cf => new { cf.CompetitorId, cf.FleetId })
                .ToListAsync()
                .ConfigureAwait(false);

            return rows
                .GroupBy(r => r.CompetitorId)
                .ToDictionary(g => g.Key, g => (IList<Guid>)g.Select(r => r.FleetId).ToList());
        }

        public async Task<IDictionary<Guid, IEnumerable<Guid>>> GetClubRegattaFleets(Guid clubId)
        {
            // build a dictionary of fleet Ids to regatta Ids
            // where the fleet is in the regatta
            // and the regatta is in the club

            var regattaFleets = _dbContext.Regattas
                .Where(r => r.ClubId == clubId)
                .SelectMany(r => r.RegattaFleet);
            return await regattaFleets
                .GroupBy(r => r.FleetId)
                .Select(g => new
                {
                    FleetId = g.Key,
                    RegattaIds = g.Select(r => r.RegattaId)
                })
                .ToDictionaryAsync(g => g.FleetId, g => g.RegattaIds);
        }
    }
}
