using Microsoft.EntityFrameworkCore;
using SailScores.Api.Dtos;
using SailScores.Core.Model;
using SailScores.Core.Utility;
using SailScores.Database;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading.Tasks;
using SailScores.Core.Mapping;
using Db = SailScores.Database.Entities;

namespace SailScores.Core.Services;

public class CompetitorService : ICompetitorService
{
    private readonly ISailScoresContext _dbContext;
    private readonly IForwarderService _forwarderService;
    private readonly IClubService _clubService;
    private readonly IConversionService _conversionService;

    public string CompetitorSequenceName = "Competitor";

    public CompetitorService(
        ISailScoresContext dbContext,
        IForwarderService forwarderService,
        IClubService clubService,
        IConversionService conversionService)
    {
        _dbContext = dbContext;
        _forwarderService = forwarderService;
        _clubService = clubService;
        _conversionService = conversionService;
    }


    public async Task<IList<Model.Competitor>> GetCompetitorsAsync(
        Guid clubId,
        Guid? fleetId,
        bool includeInactive)
    {

        var dbObjects = _dbContext.Clubs
            .Where(c => c.Id == clubId)
            .SelectMany(c => c.Competitors)
            .Where(c => (includeInactive || (c.IsActive ?? true)));

        if (fleetId.HasValue && fleetId != Guid.Empty)
        {

            var fleet = await _dbContext.Fleets
                .Include(f => f.FleetBoatClasses)
                .FirstOrDefaultAsync(f =>
                    f.Id == fleetId
                    && f.ClubId == clubId)
                .ConfigureAwait(false);
            if (fleet.FleetType == Api.Enumerations.FleetType.SelectedClasses)
            {
                var classIds = fleet.FleetBoatClasses.Select(f => f.BoatClassId);
                dbObjects = dbObjects
                    .Where(c => classIds.Contains(c.BoatClassId));
            }
            else if (fleet.FleetType == Api.Enumerations.FleetType.SelectedBoats)
            {
                dbObjects = dbObjects
                    .Where(c => c.CompetitorFleets.Any(cf => cf.FleetId == fleetId));
            }
            // Note that all boats in club fleet type will fall through to return all.
        }

        var list = await dbObjects
            .Include(c => c.BoatClass)
            .ToListAsync()
            .ConfigureAwait(false);
        var modelList = list.ToModelGraph();
        modelList.Sort();
        return modelList;
    }

    public async Task<Model.Competitor> GetCompetitorAsync(Guid id)
    {
        var competitor = await
            _dbContext
                .Competitors
                .Include(c => c.CompetitorFleets)
                .ThenInclude(cf => cf.Fleet)
                .Include(c => c.ChangeHistory)
                .AsSingleQuery()
                .FirstOrDefaultAsync(c => c.Id == id)
                .ConfigureAwait(false);

        return competitor.ToModelGraph();
    }


    public async Task<Competitor> GetCompetitorByUrlNameAsync(Guid clubId, string urlName)
    {
        // First try to find by UrlName (active preferred)
        var dbCompetitor = await _dbContext.Competitors
            .Where(c => c.ClubId == clubId && c.UrlName == urlName && (c.IsActive ?? true))
            .Include(c => c.BoatClass)
            .FirstOrDefaultAsync()
            .ConfigureAwait(false);

        // Try inactive competitors if not found
        dbCompetitor ??= await _dbContext.Competitors
            .Where(c => c.ClubId == clubId && c.UrlName == urlName && !(c.IsActive ?? true))
            .Include(c => c.BoatClass)
            .FirstOrDefaultAsync()
            .ConfigureAwait(false);

        // Fallback: try UrlId if it exists and matches the URL name
        if (dbCompetitor == null && urlName.Length <= 20)
        {
            dbCompetitor = await _dbContext.Competitors
                .Where(c => c.ClubId == clubId && c.UrlId == urlName)
                .Include(c => c.BoatClass)
                .FirstOrDefaultAsync()
                .ConfigureAwait(false);
        }

        return dbCompetitor.ToModelGraph();
    }

    public async Task<Competitor> GetCompetitorBySailNumberAsync(Guid clubId, string sailNumber)
    {
        var competitor = await
            _dbContext
                .Competitors
                .FirstOrDefaultAsync(c =>
                    c.ClubId == clubId &&
                    c.SailNumber == sailNumber &&
                    (c.IsActive ?? true))
                .ConfigureAwait(false);

        return competitor.ToModelGraph();
    }

    public Task SaveAsync(Model.Competitor comp,
        string userName = "")
    {
        ArgumentNullException.ThrowIfNull(comp);

        return SaveInternalAsync(comp, userName);
    }

    public Task SaveAsync(
        CompetitorDto comp,
        string userName = "")
    {
        ArgumentNullException.ThrowIfNull(comp);

        return SaveInternalAsync(comp.ToModel(), userName);
    }

    private async Task SaveInternalAsync(
        Model.Competitor comp,
        string userName = "")
    {
        var dbObject = await _dbContext
            .Competitors
            .Include(c => c.CompetitorFleets)
            .FirstOrDefaultAsync(
                c =>
                    c.Id == comp.Id)
            .ConfigureAwait(false);

        // Callers check permission for comp.ClubId only.
        if (dbObject != null && dbObject.ClubId != comp.ClubId)
        {
            throw new UnauthorizedAccessException("The competitor isn't the club's.");
        }

        if (dbObject == null)
        {
            if (await _dbContext.BoatClasses
                .AnyAsync(c => c.Id == comp.BoatClassId && c.ClubId != comp.ClubId)
                .ConfigureAwait(false))
            {
                throw new UnauthorizedAccessException("The competitor's class isn't the club's.");
            }

            if (comp.Id == Guid.Empty)
            {
                comp.Id = Guid.NewGuid();
                comp.UrlId = await GetNextCompetitorSequence(comp.ClubId)
                    .ConfigureAwait(false);
                comp.Created = DateTime.UtcNow;
            }

            dbObject = comp.ToDb();
            dbObject.ChangeHistory = new List<Db.CompetitorChange>();
            dbObject.ChangeHistory.Add(GetCompCreatedChange(userName));
            await _dbContext.Competitors.AddAsync(dbObject)
                .ConfigureAwait(false);
        }
        else
        {
            if(dbObject.ChangeHistory == null)
            {
                dbObject.ChangeHistory = new List<Db.CompetitorChange>();
            }
            if (dbObject.Name != comp.Name)
            {
                dbObject.ChangeHistory.Add(new Db.CompetitorChange
                {
                    ChangeTimeStamp = DateTime.UtcNow,
                    ChangeTypeId = Db.ChangeType.PropertyChangedId,
                    ChangedBy = userName,
                    NewValue = comp.Name,
                    Summary = "Competitor Name Changed"
                });
                dbObject.Name = comp.Name;
            }
            if(dbObject.SailNumber != comp.SailNumber)
            {
                dbObject.ChangeHistory.Add(new Db.CompetitorChange
                {
                    ChangeTimeStamp = DateTime.UtcNow,
                    ChangeTypeId = Db.ChangeType.PropertyChangedId,
                    ChangedBy = userName,
                    NewValue = comp.SailNumber,
                    Summary = "Sail Number Changed"
                });
                dbObject.SailNumber = comp.SailNumber;
            }
            if(dbObject.AlternativeSailNumber != comp.AlternativeSailNumber)
            {
                dbObject.ChangeHistory.Add(new Db.CompetitorChange
                {
                    ChangeTimeStamp = DateTime.UtcNow,
                    ChangeTypeId = Db.ChangeType.PropertyChangedId,
                    ChangedBy = userName,
                    NewValue = comp.AlternativeSailNumber,
                    Summary = "Alternative Sail Number Changed"
                });
                dbObject.AlternativeSailNumber = comp.AlternativeSailNumber;
            }
            if(dbObject.BoatName != comp.BoatName)
            {
                dbObject.ChangeHistory.Add(new Db.CompetitorChange
                {
                    ChangeTimeStamp = DateTime.UtcNow,
                    ChangeTypeId = Db.ChangeType.PropertyChangedId,
                    ChangedBy = userName,
                    NewValue = comp.BoatName,
                    Summary = "Boat Name Changed"
                });
                dbObject.BoatName = comp.BoatName;
            }
            if((dbObject.IsActive ?? true) && !comp.IsActive)
            {
                dbObject.ChangeHistory.Add(new Db.CompetitorChange
                {
                    ChangeTimeStamp = DateTime.UtcNow,
                    ChangeTypeId = Db.ChangeType.DeactivatedId,
                    ChangedBy = userName,
                    NewValue = String.Empty,
                    Summary = "Competitor Deactivated"
                });

                dbObject.IsActive = comp.IsActive;
            } else if((dbObject.IsActive == false) && comp.IsActive)
            {
                dbObject.ChangeHistory.Add(new Db.CompetitorChange
                {
                    ChangeTimeStamp = DateTime.UtcNow,
                    ChangeTypeId = Db.ChangeType.ActivatedId,
                    ChangedBy = userName,
                    NewValue = String.Empty,
                    Summary = "Competitor Activated"
                });

                dbObject.IsActive = comp.IsActive;
            }

            dbObject.HomeClubName = comp.HomeClubName;
            dbObject.Notes = comp.Notes;
            if (dbObject.UrlId == null)
            {
                dbObject.UrlId = await GetNextCompetitorSequence(comp.ClubId)
                   .ConfigureAwait(false);
            }
        }

        await SetForwardersAndUrlName(dbObject, comp)
            .ConfigureAwait(false);

        AddFleetsToDbObject(comp, dbObject);

        await _dbContext.SaveChangesAsync()
            .ConfigureAwait(false);

    }

    private Db.CompetitorChange GetCompCreatedChange(
        string userName)
    {
        return new Db.CompetitorChange
        {
            ChangeTimeStamp = DateTime.UtcNow,
            ChangeTypeId = Db.ChangeType.CreatedId,
            ChangedBy = userName,
            NewValue = String.Empty,
            Summary = "Competitor Created"
        };
    }

    private Db.CompetitorChange GetCompDeletedChange(
    string userName)
    {
        return new Db.CompetitorChange
        {
            ChangeTimeStamp = DateTime.UtcNow,
            ChangeTypeId = Db.ChangeType.DeletedId,
            ChangedBy = userName,
            NewValue = String.Empty,
            Summary = "Competitor Deleted"
        };
    }

    private async Task SetForwardersAndUrlName(Db.Competitor dbObject, Competitor comp)
    {
        var proposedIdentifier = String.IsNullOrEmpty(UrlUtility.GetUrlName(comp.SailNumber)) ? comp.Name.Left(20) : comp.SailNumber;
        proposedIdentifier = UrlUtility.GetUrlName(proposedIdentifier);

        string newId = dbObject.UrlId;
        if (!String.IsNullOrEmpty(proposedIdentifier))
        {
            var duplicateCount = await _dbContext.Competitors
                .CountAsync(c => c.ClubId == comp.ClubId
                    && c.UrlName == proposedIdentifier
                    && c.Id != dbObject.Id)
                .ConfigureAwait(false);
            newId = duplicateCount == 0 ? proposedIdentifier : dbObject.UrlId;
        }


        // if urlName is changing, and not newly created, set a forwarder.
        if(dbObject.UrlName != newId && !String.IsNullOrEmpty(dbObject.UrlName))
        {
            comp.UrlName = newId;
            await _forwarderService.CreateCompetitorForwarder(comp, dbObject)
                .ConfigureAwait(false);
        }

        dbObject.UrlName = newId;
    }

    /// <summary>
    /// This method is not thread-safe. Could convert to a sql command /transaction for thread safety
    /// </summary>
    private async Task<string> GetNextCompetitorSequence(Guid clubId)
    {
        var sequence = await _dbContext.ClubSequences
            .Where(cs => cs.ClubId.Equals(clubId)
            && cs.SequenceType == CompetitorSequenceName)
            .FirstOrDefaultAsync();
        if(sequence == null)
        {
            sequence = new Db.ClubSequence
            {
                ClubId = clubId,
                SequenceType = CompetitorSequenceName,
                SequencePrefix = "id",
                SequenceSuffix = "",
                NextValue = 1
            };
            _dbContext.ClubSequences.Add(sequence);
        }
        var returnValue = $"{sequence.SequencePrefix}{sequence.NextValue}{sequence.SequenceSuffix}";
        sequence.NextValue++;
        await _dbContext.SaveChangesAsync();
        return returnValue;
    }


    private void AddFleetsToDbObject(Competitor comp, Db.Competitor dbObject)
    {
        if (comp.Fleets == null)
        {
            return;
        }

        // remove fleets
        dbObject.CompetitorFleets ??= new List<Db.CompetitorFleet>();

        foreach (var existingFleet in dbObject.CompetitorFleets.ToList())
        {
            if (comp.Fleets.All(f => f.Id != existingFleet.FleetId))
            {
                dbObject.CompetitorFleets.Remove(existingFleet);
            }
        }

        // add fleets
        foreach (var fleet in comp.Fleets)
        {
            if (dbObject.CompetitorFleets
                .Any(cf => cf.FleetId == fleet.Id))
            {
                // already there, so skip.
                continue;
            }
            var dbFleet = _dbContext.Fleets
                .SingleOrDefault(f => f.Id == fleet.Id
                                  && f.ClubId == comp.ClubId
                                  && f.FleetType != Api.Enumerations.FleetType.AllBoatsInClub
                                  && f.FleetType != Api.Enumerations.FleetType.SelectedClasses);
            if (dbFleet != null)
            {
                dbObject.CompetitorFleets.Add(new Db.CompetitorFleet
                {
                    Competitor = dbObject,
                    Fleet = dbFleet
                });
            }

        }

        //add built in club fleets
        var autoAddFleets = GetClubAutomaticFleets(
            comp.ClubId,
            comp.BoatClassId);
        foreach (var dbFleet in autoAddFleets)
        {
            if (dbObject.CompetitorFleets
                .Any(cf => cf.FleetId == dbFleet.Id))
            {
                // already there, move on.
                continue;
            }
            dbObject.CompetitorFleets.Add(
                new Db.CompetitorFleet
                {
                    Competitor = dbObject,
                    Fleet = dbFleet
                });
        }

    }

    private void AddFleetsToDbObject(CompetitorDto comp, Db.Competitor dbObject)
    {
        dbObject.CompetitorFleets ??= new List<Db.CompetitorFleet>();

        if (comp.FleetIds == null) return;
        // remove fleets
        foreach (var existingFleet in dbObject.CompetitorFleets.ToList())
        {
            if (comp.FleetIds.All(f => f != existingFleet.FleetId))
            {
                dbObject.CompetitorFleets.Remove(existingFleet);
            }
        }

        // add fleets
        foreach (var fleetId in comp.FleetIds)
        {
            if (dbObject.CompetitorFleets
                .Any(cf => cf.FleetId == fleetId))
            {
                continue;
            }
            var dbFleet = _dbContext.Fleets
                .SingleOrDefault(f => f.Id == fleetId
                                      && f.ClubId == comp.ClubId);
            if (dbFleet != null)
            {
                dbObject.CompetitorFleets.Add(new Db.CompetitorFleet
                {
                    Competitor = dbObject,
                    CompetitorId = dbObject.Id,
                    Fleet = dbFleet,
                    FleetId = dbFleet.Id
                });
            }

            // Create new fleets here if needed.
        }

        //add built in club fleets
        var autoAddFleets = GetClubAutomaticFleets(
            comp.ClubId,
            comp.BoatClassId);
        foreach (var dbFleet in autoAddFleets)
        {
            if (dbObject.CompetitorFleets
                .Any(cf => cf.FleetId == dbFleet.Id))
            {
                continue;
            }
            dbObject.CompetitorFleets.Add(
                new Db.CompetitorFleet
                {
                    Competitor = dbObject,
                    Fleet = dbFleet
                });
        }
    }


    private IQueryable<Db.Fleet> GetClubAutomaticFleets(
        Guid clubId,
        Guid boatClassId)
    {
        return _dbContext.Fleets
            .Where(f => f.ClubId == clubId)
            .Where(f =>
                f.FleetType == Api.Enumerations.FleetType.AllBoatsInClub
               || (f.FleetType == Api.Enumerations.FleetType.SelectedClasses
                   && f.FleetBoatClasses.Any(c => c.BoatClassId == boatClassId)));
    }

    public async Task DeleteCompetitorAsync(Guid competitorId)
    {
        var dbComp = await _dbContext
            .Competitors
            .SingleAsync(c => c.Id == competitorId)
            .ConfigureAwait(false);

        var customFieldValues = await _dbContext.CompetitorFieldValues
            .Where(v => v.CompetitorId == competitorId)
            .ToListAsync()
            .ConfigureAwait(false);
        _dbContext.CompetitorFieldValues.RemoveRange(customFieldValues);

        var entries = await _dbContext.RaceEntries
            .Where(e => e.CompetitorId == competitorId)
            .ToListAsync()
            .ConfigureAwait(false);
        _dbContext.RaceEntries.RemoveRange(entries);

        var memberships = await _dbContext.TeamMembers
            .Where(m => m.CompetitorId == competitorId)
            .ToListAsync()
            .ConfigureAwait(false);
        _dbContext.TeamMembers.RemoveRange(memberships);

        _dbContext.Competitors.Remove(dbComp);
        await _dbContext.SaveChangesAsync()
            .ConfigureAwait(false);
    }

    public async Task<IList<CompetitorSeasonStats>> GetCompetitorStatsAsync(Guid clubId, Guid competitorId)
    {
        var seasonSummaries = await _dbContext.GetCompetitorStatsSummaryAsync(clubId, competitorId)
            .ConfigureAwait(false);

        var returnList = new List<CompetitorSeasonStats>();
        foreach (var season in seasonSummaries.OrderByDescending(s => s.SeasonStart))
        {
            returnList.Add(season.ToModel());
        }
        return returnList;
    }

    public async Task<CompetitorStatsResult> GetCompetitorStatsWithHandicapAsync(Guid clubId, Guid competitorId)
    {
        var rawSummaries = await _dbContext.GetCompetitorStatsSummaryAsync(clubId, competitorId)
            .ConfigureAwait(false);

        var stats = rawSummaries
            .OrderByDescending(s => s.SeasonStart)
            .Select(s => s.ToModel())
            .ToList();

        var result = new CompetitorStatsResult { SeasonStats = stats };

        var club = await _clubService.GetFullClubExceptScores(clubId).ConfigureAwait(false);
        if(club == null)
        {
            throw new InvalidOperationException("Club not found.");
        }
        result.ClubHasHandicapScoring = club.EnableHandicapScoring;
        result.ClubHasDefaultHandicapSystem = club.DefaultHandicapSystemId.HasValue;
        result.HandicapSystemName = club.DefaultHandicapSystem?.Name;

        if (!result.ClubHasHandicapScoring || !result.ClubHasDefaultHandicapSystem)
        {
            return result;
        }

        var systemId = club.DefaultHandicapSystemId!.Value;
        var systemType = (int)club.DefaultHandicapSystem.SystemType;

        // Determine if the competitor (or their class) has a rating for the default system.
        var competitor = await _dbContext.Competitors
            .Include(c => c.Handicaps)
            .Include(c => c.BoatClass)
            .FirstOrDefaultAsync(c => c.Id == competitorId)
            .ConfigureAwait(false);

        bool competitorHasRating = competitor?.Handicaps?.Any(h => h.HandicapSystemId == systemId) ?? false;

        bool classHasRating = false;
        if (!competitorHasRating && competitor?.BoatClassId != null)
        {
            classHasRating = await _dbContext.ClassHandicaps
                .AnyAsync(ch => ch.BoatClassId == competitor.BoatClassId
                             && ch.HandicapSystemId == systemId)
                .ConfigureAwait(false);
        }

        result.CompetitorHasRatingForDefaultSystem = competitorHasRating || classHasRating;

        if (!result.CompetitorHasRatingForDefaultSystem)
        {
            return result;
        }

        var handicapSummaries = await _dbContext.GetCompetitorHandicapStatsSummaryAsync(
            clubId, competitorId, systemId, systemType)
            .ConfigureAwait(false);

        // Merge corrected-rank fields into the existing season stats by UrlName.
        var handicapLookup = handicapSummaries.ToDictionary(h => h.SeasonUrlName);
        foreach (var season in result.SeasonStats)
        {
            if (handicapLookup.TryGetValue(season.SeasonUrlName, out var h))
            {
                season.CorrectedRaceCount = h.CorrectedRaceCount;
                season.AverageCorrectedRank = h.AverageCorrectedRank;
                season.CorrectedBoatsRacedAgainst = h.CorrectedBoatsRacedAgainst;
                season.CorrectedBoatsBeat = h.CorrectedBoatsBeat;
            }
        }

        return result;
    }

#pragma warning disable CA1054 // Uri parameters should not be strings
    public async Task<IList<PlaceCount>> GetCompetitorSeasonRanksAsync(
        Guid competitorId,
        string seasonUrlName)
#pragma warning restore CA1054 // Uri parameters should not be strings
    {
        var ranks = await _dbContext.GetCompetitorRankCountsAsync(
            competitorId,
            seasonUrlName)
            .ConfigureAwait(false);
        return ranks
            .OrderBy(r => r.Place ?? 100).ThenBy(r => r.Code)
            .MapList(r => r.ToModel());
    }

#pragma warning disable CA1054 // Uri parameters should not be strings
    public async Task<IList<PlaceCount>> GetCompetitorHandicapSeasonRanksAsync(
        Guid competitorId,
        string seasonUrlName)
#pragma warning restore CA1054 // Uri parameters should not be strings
    {
        var ranks = await _dbContext.GetCompetitorHandicapRankCountsAsync(
            competitorId,
            seasonUrlName)
            .ConfigureAwait(false);
        return ranks
            .OrderBy(r => r.Place ?? 100).ThenBy(r => r.Code)
            .MapList(r => r.ToModel());
    }

    public async Task<IDictionary<Guid, Tuple<DateTime?, DateTime?>>> GetCompetitorActiveDates2(Guid clubId)
    {
        // get the min and max race dates for each competitor
        var dates = await _dbContext.Competitors
                .Where(c => c.ClubId == clubId)
                .Where(c => c.Scores.Any()) // Ensure competitors have scores
                .Select(c => new
                {
                    CompetitorId = c.Id,
                    MinRaceDate = c.Scores.Min(s => s.Race.Date),
                    MaxRaceDate = c.Scores.Max(s => s.Race.Date)
                })
                .ToListAsync();
        // Convert to dictionary
        var result = dates.ToDictionary(
            d => d.CompetitorId,
            d => new Tuple<DateTime?, DateTime?>(d.MinRaceDate, d.MaxRaceDate));
        return result;
    }

    public async Task<IList<Database.Entities.CompetitorActiveDates>> GetCompetitorActiveDates(Guid clubId)
    {
        // get the min and max race dates for each competitor
        return await _dbContext.GetCompetitorActiveDates(clubId);
    }

    public Task<Dictionary<Guid, DateTime?>> GetLastActiveDates(Guid clubId)
    {
        var returnValue = _dbContext.Competitors
            .Include(c => c.Scores)
            .ThenInclude(s => s.Race)
            .Where(c => c.ClubId == clubId)
            .ToDictionaryAsync(
                c => c.Id,
                c => c.Scores.Max(s => s.Race.Date));
        return returnValue;
    }

    public async Task<Dictionary<String, IEnumerable<Competitor>>> GetCompetitorsForFleetAsync(
        Guid clubId,
        Guid fleetId,
        bool includeInactive = false)
    {
        var fleetName = await _dbContext.Fleets
            .Where(f => f.Id == fleetId)
            .Select(f => f.Name)
            .FirstOrDefaultAsync()
            .ConfigureAwait(false);
        var comps = await GetCompetitorsAsync(clubId, fleetId, includeInactive);

        return new Dictionary<string, IEnumerable<Competitor>>
        {
            { fleetName, comps }
        };
    }

    public async Task<Dictionary<String, IEnumerable<Competitor>>> GetCompetitorsForRegattaAsync(
        Guid clubId,
        Guid regattaId,
        bool includeInactive = false)
    {
        var fleets = await _dbContext.Regattas
            .Where(r => r.Id == regattaId)
            .SelectMany(r => r.RegattaFleet)
            .Select(rf => rf.Fleet)
            .ToListAsync();

        var fleetCompList = new Dictionary<string, IEnumerable<Competitor>>();

        foreach (var fleet in fleets)
        {
            // get all competitors in the club
            var comps = await GetCompetitorsAsync(clubId, fleet.Id, includeInactive);
            fleetCompList.Add(fleet.Name ?? fleet.ShortName ?? fleet.NickName, comps);

        }

        var modelList = fleetCompList;

        //sort the competitors in each fleet
        foreach (var key in modelList.Keys)
        {
            var list = modelList[key].ToList();
            list.Sort();
            modelList[key] = list;
        }
        return modelList;
    }

    public async Task SetCompetitorActive(
        Guid clubId,
        Guid competitorId,
        bool active,
        string userName = "")
    {
        var comp = _dbContext.Competitors
            .Single(c => c.Id == competitorId && c.ClubId == clubId);
        if(comp.ChangeHistory == null)
        {
            comp.ChangeHistory = new List<Db.CompetitorChange>();
        }

        if((comp.IsActive ?? true) && !active)
        {
            comp.ChangeHistory.Add(new Db.CompetitorChange
            {
                ChangeTimeStamp = DateTime.UtcNow,
                ChangeTypeId = Db.ChangeType.DeactivatedId,
                ChangedBy = userName,
                NewValue = String.Empty,
                Summary = "Competitor Deactivated"
            });
        } else if((comp.IsActive == false) && active)
        {
            comp.ChangeHistory.Add(new Db.CompetitorChange
            {
                ChangeTimeStamp = DateTime.UtcNow,
                ChangeTypeId = Db.ChangeType.ActivatedId,
                ChangedBy = userName,
                NewValue = String.Empty,
                Summary = "Competitor Activated"
            });
        }
        comp.IsActive = active;
        await _dbContext.SaveChangesAsync();
    }

    public async Task<List<HistoricalNote>> GetCompetitorParticipationAsync(Guid competitorId)
    {
        var groupedData = await _dbContext.Scores
            .Where(s => s.CompetitorId == competitorId && s.Race.Date.HasValue)
            .Select(s => new { s.Race.Date })
            .Where(x => x.Date.HasValue)
            .GroupBy(x => new DateTime(x.Date.Value.Year, x.Date.Value.Month, 1))
            .Select(g => new
            {
                Date = g.Key,
                Count = g.Count()
            })
            .ToListAsync();

        var participation = groupedData
            .Select(g => new HistoricalNote
            {
                Date = g.Date,
                Summary = $"Participated in {g.Count} races",
                Aggregation = HistoricalNoteAggregation.Month
            })
            .OrderByDescending(x => x.Date)
            .ToList();

        return participation;
    }
    public async Task AddHistoryElement(Guid competitorId, string note, string userName)
    {
        await _dbContext.CompetitorChanges.AddAsync(new Db.CompetitorChange
        {
            CompetitorId = competitorId,
            ChangeTimeStamp = DateTime.UtcNow,
            ChangeTypeId = Db.ChangeType.AdminNoteId,
            ChangedBy = userName,
            NewValue = String.Empty,
            Summary = note
        }).ConfigureAwait(false);

        await _dbContext.SaveChangesAsync().ConfigureAwait(false);
    }

    public async Task SetAlternativeSailNumber(
        Guid competitorId,
        string alternativeSailNumber,
        AltSailNumberConflictResolution conflictResolution,
        string userName = "")
    {
        var competitor = await _dbContext.Competitors
            .Include(c => c.BoatClass)
            .Include(c => c.ChangeHistory)
            .FirstOrDefaultAsync(c => c.Id == competitorId)
            .ConfigureAwait(false);

        if (competitor == null)
        {
            return;
        }

        var normalizedAltNumber = string.IsNullOrWhiteSpace(alternativeSailNumber)
            ? null
            : alternativeSailNumber.Trim();

        // Handle conflict resolution if setting a non-null value
        if (!string.IsNullOrWhiteSpace(normalizedAltNumber))
        {
            IQueryable<Db.Competitor> conflictQuery = _dbContext.Competitors
                .Include(c => c.ChangeHistory)
                .Where(c => c.ClubId == competitor.ClubId
                    && c.Id != competitorId
                    && c.AlternativeSailNumber == normalizedAltNumber);

            if (conflictResolution == AltSailNumberConflictResolution.ClearFromOthersInSameClass)
            {
                // Only clear from competitors in the same boat class
                conflictQuery = conflictQuery.Where(c => c.BoatClassId == competitor.BoatClassId);
            }
            else if (conflictResolution == AltSailNumberConflictResolution.AllowDuplicates)
            {
                // Don't clear from anyone
                conflictQuery = conflictQuery.Where(c => false);
            }
            // ClearFromOthersInClub uses the base query (all club competitors)

            var conflictingCompetitors = await conflictQuery.ToListAsync().ConfigureAwait(false);

            foreach (var conflictingComp in conflictingCompetitors)
            {
                conflictingComp.ChangeHistory.Add(new Db.CompetitorChange
                {
                    ChangeTimeStamp = DateTime.UtcNow,
                    ChangeTypeId = Db.ChangeType.PropertyChangedId,
                    ChangedBy = userName,
                    NewValue = null,
                    Summary = $"Alternative Sail Number cleared (reassigned to {competitor.Name})"
                });
                conflictingComp.AlternativeSailNumber = null;
            }
        }

        // Update the target competitor
        if (competitor.AlternativeSailNumber != normalizedAltNumber)
        {
            competitor.ChangeHistory.Add(new Db.CompetitorChange
            {
                ChangeTimeStamp = DateTime.UtcNow,
                ChangeTypeId = Db.ChangeType.PropertyChangedId,
                ChangedBy = userName,
                NewValue = normalizedAltNumber,
                Summary = "Alternative Sail Number Changed"
            });
            competitor.AlternativeSailNumber = normalizedAltNumber;
        }

        await _dbContext.SaveChangesAsync().ConfigureAwait(false);
    }

    public async Task<IList<CompetitorWindStats>> GetCompetitorWindStatsAsync(
        Guid competitorId,
        string seasonUrlName = null,
        bool groupByDirection = false)
    {
        // Get the competitor's club to determine wind speed units
        var competitor = await _dbContext.Competitors
            .AsNoTracking()
            .Where(c => c.Id == competitorId)
            .Select(c => new { c.ClubId })
            .FirstOrDefaultAsync()
            .ConfigureAwait(false);

        if (competitor == null)
        {
            return new List<CompetitorWindStats>();
        }

        // Get club's preferred wind speed units
        var club = await _clubService.GetMinimalClub(competitor.ClubId);
        var preferredUnits = club?.WeatherSettings?.WindSpeedUnits ?? "kts";

        // Get all races for this competitor with weather data
        var racesQuery = _dbContext.Scores
            .AsNoTracking()
            .Where(s => s.CompetitorId == competitorId)
            .Where(s => s.Race.Weather != null)
            .Where(s => s.Race.Weather.WindSpeedMeterPerSecond != null)
            .Where(s => s.Place != null); // Only races where they finished

        // Filter by season if specified
        if (!string.IsNullOrEmpty(seasonUrlName))
        {
            racesQuery = racesQuery.Where(s =>
                s.Race.SeriesRaces.Any(sr =>
                    sr.Series.Season.UrlName == seasonUrlName));
        }

        var raceData = await racesQuery
            .Select(s => new
            {
                s.Place,
                s.Race.Weather.WindSpeedMeterPerSecond,
                s.Race.Weather.WindDirectionDegrees,
                TotalStarters = s.Race.Scores.Count(sc => sc.Place != null)
            })
            .ToListAsync()
            .ConfigureAwait(false);

        if (!raceData.Any())
        {
            return new List<CompetitorWindStats>();
        }

        // Define dynamic wind speed ranges based on preferred units
        var windRanges = GetWindSpeedRanges(preferredUnits);

        // Transform data with wind range and direction
        var transformedData = raceData
            .Select(r =>
            {
                // Convert wind speed from m/s to preferred units
                var windSpeedInPreferredUnits = _conversionService.Convert(
                    r.WindSpeedMeterPerSecond,
                    _conversionService.MeterPerSecond,
                    preferredUnits);

                var windRange = windRanges.FirstOrDefault(wr =>
                    windSpeedInPreferredUnits >= wr.Min &&
                    windSpeedInPreferredUnits < wr.Max);
                if(windRange == default)
                {
                    windRange = windRanges.Last();
                }

                return new
                {
                    r.Place,
                    r.TotalStarters,
                    WindRange = windRange.Label,
                    Midpoint = windRange.Midpoint,
                    Direction = groupByDirection ? GetWindDirectionLabel(r.WindDirectionDegrees) : null,
                    GroupKey = groupByDirection
                        ? $"{windRange.Label}_{GetWindDirectionLabel(r.WindDirectionDegrees)}"
                        : windRange.Label
                };
            })
            .ToList();

        // Group by key and calculate stats
        var stats = transformedData
            .GroupBy(x => x.GroupKey)
            .Select(group =>
            {
                var races = group.ToList();
                var firstRace = races.First();
                var parts = group.Key.Split('_');

                return new CompetitorWindStats
                {
                    WindSpeedRange = parts[0],
                    WindDirection = parts.Length > 1 ? parts[1] : null,
                    WindSpeedMidpoint = firstRace.Midpoint,
                    RaceCount = races.Count,
                    AveragePercentPlace = races.Average(r =>
                        r.TotalStarters > 1
                            ? ((decimal)r.TotalStarters - r.Place.Value) / (r.TotalStarters - 1) * 100
                            : 100),
                    AverageFinish = races.Average(r => (decimal)r.Place.Value),
                    BestFinish = races.Min(r => r.Place),
                    WinCount = races.Count(r => r.Place == 1),
                    PodiumCount = races.Count(r => r.Place <= 3)
                };
            })
            .OrderBy(s => s.WindSpeedMidpoint)
            .ThenBy(s => s.WindDirection)
            .ToList();

        return stats;
    }

    private List<(decimal Min, decimal Max, string Label, decimal Midpoint)> GetWindSpeedRanges(string units)
    {
        // Normalize unit strings
        var unitUpper = units?.ToUpperInvariant() ?? "KTS";

        // Define ranges based on unit type
        if (unitUpper.Contains("MPH"))
        {
            // Miles per hour ranges
            return new List<(decimal, decimal, string, decimal)>
            {
                (0m, 6m, "0-6", 3m),
                (6m, 12m, "6-12", 9m),
                (12m, 18m, "12-18", 15m),
                (18m, 24m, "18-24", 21m),
                (24m, 999m, "24+", 28m)
            };
        }
        else if (unitUpper.Contains("KPH") || unitUpper.Contains("KM/H") || unitUpper.Contains("KMPH"))
        {
            // Kilometers per hour ranges
            return new List<(decimal, decimal, string, decimal)>
            {
                (0m, 10m, "0-10", 5m),
                (10m, 20m, "10-20", 15m),
                (20m, 30m, "20-30", 25m),
                (30m, 40m, "30-40", 35m),
                (40m, 999m, "40+", 45m)
            };
        }
        else if (unitUpper.Contains("M/S") || unitUpper.Contains("METER"))
        {
            // Meters per second ranges
            return new List<(decimal, decimal, string, decimal)>
            {
                (0m, 2.5m, "0-2.5", 1.25m),
                (2.5m, 5m, "2.5-5", 3.75m),
                (5m, 7.5m, "5-7.5", 6.25m),
                (7.5m, 10m, "7.5-10", 8.75m),
                (10m, 999m, "10+", 12m)
            };
        }
        else // Default to knots
        {
            // Knots ranges (default)
            return new List<(decimal, decimal, string, decimal)>
            {
                (0m, 5m, "0-5", 2.5m),
                (5m, 10m, "5-10", 7.5m),
                (10m, 15m, "10-15", 12.5m),
                (15m, 20m, "15-20", 17.5m),
                (20m, 999m, "20+", 25m)
            };
        }
    }

    private static string GetWindDirectionLabel(decimal? degrees)
    {
        if (!degrees.HasValue) return "Unknown";

        var deg = (double)degrees.Value;
        if (deg >= 337.5 || deg < 22.5) return "N";
        if (deg >= 22.5 && deg < 67.5) return "NE";
        if (deg >= 67.5 && deg < 112.5) return "E";
        if (deg >= 112.5 && deg < 157.5) return "SE";
        if (deg >= 157.5 && deg < 202.5) return "S";
        if (deg >= 202.5 && deg < 247.5) return "SW";
        if (deg >= 247.5 && deg < 292.5) return "W";
        if (deg >= 292.5 && deg < 337.5) return "NW";
        return "Unknown";
    }
}
