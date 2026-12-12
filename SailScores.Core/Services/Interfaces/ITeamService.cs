using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using SailScores.Core.Model;

namespace SailScores.Core.Services
{
    // A team racing event's teams and their boats, and each race's two teams and flight.
    // See docs/Features-EventFormats-Teams.md.
    public interface ITeamService
    {
        // The regatta's teams by Order, each with its boats.
        Task<IList<Team>> GetTeamsAsync(Guid regattaId);

        // One team with its boats; null when there is none.
        Task<Team> GetTeamAsync(Guid teamId);

        // Creates the team when Id is empty, otherwise saves its name, short name, order and boats.
        // Throws TeamRuleException when a boat is on another team of the regatta, or a boat isn't
        // the club's. Returns the team's Id.
        Task<Guid> SaveTeamAsync(Team team);

        // Throws TeamRuleException when the team sails in a race.
        Task DeleteTeamAsync(Guid teamId);

        // The race's teams and flight; null when there is no such race.
        Task<RaceSides> GetRaceSidesAsync(Guid raceId);

        // Sets the race's teams (both, or neither) and flight. Throws TeamRuleException when only
        // one team is given, the teams are the same, or they aren't teams of one regatta of the
        // race's club. When they change, the race's series are scored again.
        Task SetRaceSidesAsync(Guid raceId, Guid? portTeamId, Guid? starboardTeamId, int? flight,
            string updatedBy = null);

        // The highest flight of a race sailed by the regatta's teams; null when none has one.
        Task<int?> GetLatestFlightAsync(Guid regattaId);

        // A new stage of the team racing regatta: a series of the regatta like firstStage (its
        // fleet, scoring system and template), named for the stage ("Final four"). Its teams are
        // the regatta's. Throws TeamRuleException without a name, or when firstStage isn't a
        // series of a regatta. Returns the new series' Id.
        Task<Guid> CreateStageAsync(Guid firstStageId, string name, string updatedBy);

        // A regatta's first stage, before it has a series for its fleet (none is made until its
        // first race): a series of the regatta's fleet, scored by the regatta's scoring system,
        // named for the stage ("Round Robin 1"). Races entered later go into it. Throws
        // TeamRuleException without a name or a fleet. Returns the new series' Id.
        Task<Guid> CreateFirstStageAsync(Guid regattaId, string name, string updatedBy);

        // The stage's settings and penalties; defaults (in progress, nothing carried) for a
        // series without settings.
        Task<TeamStageSettings> GetStageSettingsAsync(Guid seriesId);

        // Marks the stage completed or in progress, sets the earlier stage it carries results
        // forward from (null for none) and its order among the regatta's stages on the results
        // page (1 first, null after those numbered), then scores it again. Throws
        // TeamRuleException when the stage to carry from isn't another series of the same
        // regatta, or carries from this one, or the order isn't 1 to 99.
        Task SaveStageSettingsAsync(Guid seriesId, bool isCompleted, Guid? carryForwardFromSeriesId,
            int? displayOrder, string updatedBy);

        // As SaveStageSettingsAsync, and renames the stage: its series becomes "{season}
        // {regatta} {name}", as a new stage is named, keeping its address. Names needn't be
        // unique. Checks everything before saving anything: throws TeamRuleException as above,
        // or when the name is empty or too long.
        Task SaveStageAsync(Guid seriesId, string name, bool isCompleted, Guid? carryForwardFromSeriesId,
            int? displayOrder, string updatedBy);

        // Whether following the stages the series carries results forward from reaches the
        // other one (or it is the other one).
        Task<bool> CarriesFromAsync(Guid seriesId, Guid fromSeriesId);

        // Deducts race wins from a team in the stage (D3.3(a)), then scores it again. Throws
        // TeamRuleException when the team isn't the stage's regatta's, or the wins aren't more
        // than 0. Returns the penalty's Id.
        Task<Guid> AddPenaltyAsync(Guid seriesId, Guid teamId, decimal winsDeducted, string reason,
            string updatedBy);

        // Removes a penalty and scores its stage again. Returns its stage's series Id, or null
        // when there is no such penalty.
        Task<Guid?> DeletePenaltyAsync(Guid penaltyId, string updatedBy);

        // The series the race is in.
        Task<IList<Guid>> GetSeriesIdsOfRaceAsync(Guid raceId);

        // The series' races that have two teams.
        Task<int> GetRaceCountWithSidesAsync(Guid seriesId);

        // All the series' races, scheduled and abandoned included.
        Task<int> GetRaceCountAsync(Guid seriesId);

        // The stage's races between teams, scheduled or sailed, from its saved results: its own
        // and those it carries forward, leaving out races nobody finished (their resails take
        // their place). For the schedule to carry on from.
        Task<IReadOnlyList<(Guid Port, Guid Starboard)>> GetStageRacesWithSidesAsync(Guid seriesId);

        // Creates a scheduled race in the series for each suggested race, on the date, in the
        // fleet, with its sides and flight, then scores the series once. Throws TeamRuleException
        // when the series isn't one of a regatta, a team isn't the regatta's, or the fleet isn't
        // the club's. Returns the number of races created.
        Task<int> CreateScheduledRacesAsync(Guid seriesId, Guid fleetId, DateTime date,
            IReadOnlyList<Scoring.TeamRacing.ScheduledPairing> races, string updatedBy);
    }
}
