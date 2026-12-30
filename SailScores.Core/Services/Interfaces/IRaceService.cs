using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using SailScores.Api.Dtos;
using SailScores.Core.Model;

namespace SailScores.Core.Services
{
    public interface IRaceService
    {
        Task<IList<Model.Race>> GetRacesAsync(Guid clubId);
        Task<IList<Model.Race>> GetRecentRacesAsync(Guid clubId, int daysBack);
        Task<IList<RaceSummary>> GetRaceSummariesAsync(
            Guid clubId,
            DateTime startDate,
            DateTime endDate,
            bool includeScheduled = true,
            bool includeAbandoned = true,
            Guid? fleetId = null);
        Task<IList<RaceFacet>> GetRaceFacetsAsync(
            Guid clubId,
            DateTime startDate,
            DateTime endDate,
            bool includeScheduled = true,
            bool includeAbandoned = true);
        Task<Race> GetRaceAsync(Guid raceId);
        Task<Guid> SaveAsync(RaceDto race);
        Task Delete(Guid raceId, string deletedBy);

        Task<int> GetRaceCountAsync(Guid clubId);
        Task<int> GetRaceCountAsync(
            Guid clubId,
            DateTime? raceDate,
            Guid fleetId);
        Task<int> GetNewRaceNumberAsync(Guid clubId, Guid fleetId, DateTime? date, Guid? regattaId);

        // The fleet's other race on the date whose boats a race form marks: for a new race
        // (raceId null) the day's last; for a race being edited, the one before its order, or
        // the one after when it's the day's first. Only Raced or Preliminary races with results,
        // in the same regatta, or outside any regatta for a club race. Null when there's none.
        Task<SameDayRace> GetSameDayRaceAsync(
            Guid clubId,
            Guid fleetId,
            DateTime date,
            Guid? regattaId,
            Guid? raceId = null,
            int? order = null);
        Task<Season> GetMostRecentRaceSeasonAsync(Guid clubId);
        // The season of the last race sailed. Unlike GetMostRecentRaceSeasonAsync, races scheduled
        // for a coming season don't count, unless the club has never raced.
        Task<Season> GetMostRecentRacedSeasonAsync(Guid clubId);
        Task<bool> HasRacesAsync(Guid clubId);
        Task<IList<Guid>> GetStatsExcludedRaces(Guid clubId, Guid seasonId);

        // Resolves all distinct effective handicap systems used by this race across
        // its assigned series (Series -> Fleet -> Club fallback chain per series).
        Task<IList<HandicapSystem>> GetRaceHandicapSystemsAsync(Guid raceId);
    }
}
