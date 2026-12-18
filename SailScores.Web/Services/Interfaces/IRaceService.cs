using SailScores.Core.Model;
using SailScores.Web.Models.SailScores;

namespace SailScores.Web.Services.Interfaces;

public interface IRaceService
{
    Task<RaceSummaryListViewModel> GetAllRaceSummariesAsync(
        string clubInitials,
        string seasonName,
        string month,
        string fleet,
        bool includeScheduled,
        bool includeAbandoned);
    Task<RaceViewModel> GetSingleRaceDetailsAsync(string clubInitials, Guid id);
    Task<RaceWithOptionsViewModel> GetBlankRaceWithOptions(
        string clubInitials,
        Guid? regattaId,
        Guid? seriesId,
        Guid? fleetId = null,
        bool includeInactive = false);
    Task<RaceWithOptionsViewModel> GetNextRaceWithOptions(
        string clubInitials,
        Guid previousRaceId,
        bool includeInactive = false);
    // The fleet's other race on the date whose boats the race form marks; null when there's
    // none. An edited race (raceId) keeps to its own regatta, or to club races.
    Task<SameDayRaceViewModel> GetSameDayRaceAsync(
        string clubInitials,
        Guid fleetId,
        DateTime date,
        Guid? regattaId,
        Guid? raceId,
        int? order);
    Task SaveAsync(RaceWithOptionsViewModel race);
    // After SaveAsync: one for each of the race's series whose scoring system doesn't
    // define one of the race's codes.
    Task<IList<RaceScoreCodeWarning>> GetScoreCodeWarningsAsync(RaceWithOptionsViewModel race);
    Task Delete(Guid id, string userName);
    Task AddOptionsToRace(RaceWithOptionsViewModel raceWithOptions, bool includeInactive = false);
    Task<Season> GetCurrentSeasonAsync(string clubInitials);
    Task<RaceWithOptionsViewModel> FixupRaceWithOptions(
        string clubInitials,
        RaceWithOptionsViewModel race,
        bool includeInactive = false);
}
