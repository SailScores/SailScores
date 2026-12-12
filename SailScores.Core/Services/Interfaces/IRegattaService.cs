using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using SailScores.Core.Model;

namespace SailScores.Core.Services
{
    public interface IRegattaService
    {
        Task<IList<Model.Regatta>> GetAllRegattasAsync(
            Guid clubId);
        Task<IList<Model.Regatta>> GetRegattasDuringSpanAsync(
            DateTime start,
            DateTime end);
        Task<Regatta> GetRegattaAsync(Guid regattaId);
        Task<Core.Model.Regatta> GetRegattaAsync(
            string clubInitials,
            string seasonName,
            string regattaName);
        Task<Guid> SaveNewRegattaAsync(Regatta regatta);
        Task<Guid> UpdateAsync(Regatta model);
        Task AddRaceToRegattaAsync(Race race, Guid regattaId);

        // As above, into the given series of the regatta when there is one (a team racing stage:
        // a regatta can have several series in one fleet).
        Task AddRaceToRegattaAsync(Race race, Guid regattaId, Guid? seriesId);
        Task DeleteAsync(Guid regattaId);
        // The date of the regatta's last race that isn't scheduled; null when there's none.
        Task<DateTime?> GetLastRaceDateAsync(Guid regattaId);
        Task AddFleetToRegattaAsync(Guid fleetId, Guid regattaId);
        Task<Regatta> GetRegattaForRace(Guid raceId);
        Task<Regatta> GetRegattaForFleet(Guid fleetId);
        // The regatta the series is in, with its season; null when it isn't a regatta series.
        Task<Regatta> GetRegattaForSeriesAsync(Guid seriesId);
        // The regatta's series for the fleet, created without races if the fleet has none yet.
        Task<Guid> EnsureFleetSeriesAsync(Guid regattaId, Guid fleetId, string updatedBy);
        Task<bool> ClubHasRegattasAsync(Guid clubId);
    }
}