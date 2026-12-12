using SailScores.Core.Model;
using SailScores.Web.Models.SailScores;

namespace SailScores.Web.Services.Interfaces;

// Team racing in a regatta: its Team Racing pages and the race form's team section. A regatta or team
// that isn't the club's throws UnauthorizedAccessException; a change the rules refuse throws
// TeamRuleException with a message for the scorer. See docs/Features-EventFormats-Teams.md.
public interface ITeamPageService
{
    // Whether the regatta is scored as team racing: its scoring system, or one of its series',
    // scores matches (RaceStructure.Matches).
    Task<bool> IsTeamRacingAsync(Regatta regatta);

    Task<bool> IsTeamRacingAsync(Guid regattaId);

    // Gives a team racing regatta with no fleet its one fleet, nicknamed "Teams": named
    // "{season} {regatta} Teams", or with 1, 2, 3... added when a club fleet has that name.
    // Does nothing for other regattas, or one that has a fleet.
    Task EnsureTeamFleetAsync(Guid regattaId);

    // The regatta's teams with their boats, in order, for its page; empty when it isn't scored
    // as team racing.
    Task<IList<Team>> GetRegattaTeamsAsync(Regatta regatta);

    // The regatta's next scheduled team race to sail; null when there's none.
    Task<TeamRaceToSail> GetNextRaceToSailAsync(Regatta regatta);

    // Null when the club has no such regatta.
    Task<TeamsIndexViewModel> GetIndexAsync(string clubInitials, Guid regattaId);

    // A new team when teamId is null. Null when the club has no such regatta or team.
    Task<TeamEditViewModel> GetEditAsync(string clubInitials, Guid regattaId, Guid? teamId);

    // Fills the options of a posted form shown again.
    Task FillEditOptionsAsync(string clubInitials, TeamEditViewModel model);

    Task SaveAsync(string clubInitials, TeamEditViewModel model);

    // Returns the team's regatta.
    Task<Guid> DeleteAsync(string clubInitials, Guid teamId);

    // The race form's team section; null when the regatta isn't team racing. raceId is the race
    // being edited, previousRaceId the race a new one follows (its flight carries on).
    Task<TeamRaceEntryViewModel> GetRaceEntryAsync(Guid clubId, Guid? regattaId, Guid? raceId,
        Guid? previousRaceId);

    Task SaveRaceSidesAsync(Guid raceId, Guid? portTeamId, Guid? starboardTeamId, int? flight, string updatedBy);

    // The regatta's page ("/LHYC/Regatta/2026/team-cup"); null when it isn't the club's.
    Task<string> GetRegattaPathAsync(string clubInitials, Guid regattaId);

    // The settings page for a stage not added yet; null when the club has no such team racing
    // regatta.
    Task<TeamStageSettingsViewModel> GetNewStageAsync(string clubInitials, Guid regattaId);

    // Adds a stage to the regatta: a series like its first team racing series, named for the
    // stage, with the model's carry-forward and order on the results page. Returns its series id.
    // Throws TeamRuleException without a name.
    Task<Guid> CreateStageAsync(string clubInitials, TeamStageSettingsViewModel model, string updatedBy);

    // A stage's settings page; null when the series isn't a team racing stage of the club's
    // regatta.
    Task<TeamStageSettingsViewModel> GetStageSettingsAsync(string clubInitials, Guid regattaId, Guid seriesId);

    // Saves whether the stage is completed and the stage it carries results forward from.
    Task SaveStageSettingsAsync(string clubInitials, TeamStageSettingsViewModel model, string updatedBy);

    // Adds the model's new penalty to the stage.
    Task AddPenaltyAsync(string clubInitials, TeamStageSettingsViewModel model, string updatedBy);

    Task DeletePenaltyAsync(string clubInitials, Guid regattaId, Guid seriesId, Guid penaltyId, string updatedBy);

    // Deletes a stage without races; one with races throws a TeamRuleException.
    Task DeleteStageAsync(string clubInitials, Guid regattaId, Guid seriesId);

    // Whether the series is a stage of the club's team racing regatta with races, which can't be
    // deleted.
    Task<bool> IsStageWithRacesAsync(Guid clubId, Guid seriesId);

    // The regatta whose team racing stage the series is; null when it isn't one of the club's.
    Task<Guid?> GetTeamRegattaIdAsync(Guid clubId, Guid seriesId);

    // For a stage's own page: its regatta, and the stage's next scheduled race to sail. Null when
    // the series isn't a team racing stage of the club's regatta.
    Task<TeamStageLinksViewModel> GetStageLinksAsync(Guid clubId, string clubInitials, Series series);

    // The schedule page: the choices filled in with defaults, and the suggestion they give. Null
    // when the regatta isn't the club's.
    Task<TeamScheduleViewModel> GetScheduleAsync(string clubInitials, TeamScheduleViewModel input);

    // Creates the suggestion's races, scheduled, in the chosen stage. Returns how many, and the
    // stage's page. Throws TeamRuleException for a choice that can't be scheduled.
    Task<(int Count, string SeriesPath)> CreateScheduleAsync(string clubInitials, TeamScheduleViewModel input,
        string updatedBy);
}
