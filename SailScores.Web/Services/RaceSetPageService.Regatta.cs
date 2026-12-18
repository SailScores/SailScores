using SailScores.Core.Model;
using SailScores.Core.Scoring;
using SailScores.Core.Utility;
using SailScores.Web.Models.SailScores;

namespace SailScores.Web.Services;

// Heats in a regatta: each fleet of the regatta is its own heats series, and the regatta page
// is where the scorer starts.
public partial class RaceSetPageService
{
    public async Task<IDictionary<Guid, RegattaFleetHeatsViewModel>> GetRegattaFleetHeatsAsync(
        string clubInitials, Regatta regatta)
    {
        var result = new Dictionary<Guid, RegattaFleetHeatsViewModel>();
        if (regatta?.Fleets == null || regatta.Fleets.Count == 0)
        {
            return result;
        }
        // A fleet without a series yet gets the regatta's scoring system when its series is made.
        var regattaRegistration = await GetRegattaRegistrationAsync(regatta);

        foreach (var fleet in regatta.Fleets)
        {
            var series = regatta.Series?.FirstOrDefault(s => s.FleetId == fleet.Id);
            var registration = series == null ? regattaRegistration : await GetRegistrationAsync(series);
            if (registration?.RaceStructure != RaceStructure.Heats
                || series?.Type == SeriesType.Summary)
            {
                continue;
            }
            var raceSets = series == null
                ? new List<RaceSet>()
                : await _raceSetService.GetRaceSetsAsync(series.Id) ?? [];
            var (divideNumber, divideReplaces) = NextDivision(raceSets, registration.ShrsHeatDivision);
            result[fleet.Id] = new RegattaFleetHeatsViewModel
            {
                RegattaId = regatta.Id,
                FleetId = fleet.Id,
                SeriesId = series?.Id,
                RaceSetLabel = registration.RaceSetLabel ?? DefaultRaceSetLabel,
                RaceLabel = registration.RaceLabel ?? DefaultRaceLabel,
                // SHRS: until the finals start; each finals race is added on the heats page.
                CanDivide = registration.HmsHeatDivision
                    || (registration.ShrsHeatDivision && !raceSets.Any(Core.Scoring.RaceSets.ShrsEvent.IsFinal)),
                DivideNumber = divideNumber,
                DivideReplaces = divideReplaces,
                FleetBoard = series == null ? null : await GetFleetBoardLinkAsync(clubInitials, series)
            };
        }
        return result;
    }

    public async Task<bool> TakesSingleStartRacesAsync(Regatta regatta,
        IDictionary<Guid, RegattaFleetHeatsViewModel> fleetHeats)
    {
        if (regatta == null)
        {
            return false;
        }
        if (regatta.Fleets?.Count > 0)
        {
            return regatta.Fleets.Any(f => fleetHeats?.ContainsKey(f.Id) != true);
        }
        // No fleets yet: the fleets added score by the regatta's system.
        return (await GetRegattaRegistrationAsync(regatta))?.RaceStructure != RaceStructure.Heats;
    }

    private async Task<ScoringCalculatorRegistration> GetRegattaRegistrationAsync(Regatta regatta)
    {
        var systemId = await RegattaSystemIdAsync(regatta.ClubId, regatta.ScoringSystemId, regatta.Season?.Id);
        var system = systemId.HasValue
            ? await _scoringService.GetScoringSystemAsync(systemId.Value)
            : null;
        return system == null ? null : ScoringCalculatorRegistry.Find(system.CalculatorType);
    }

    // The system a regatta's series that follow it are scored by: the regatta's, or with "Use
    // Default", the season's default, else the club's (as scoring resolves it).
    private async Task<Guid?> RegattaSystemIdAsync(Guid clubId, Guid? regattaSystemId, Guid? seasonId) =>
        NotEmpty(regattaSystemId) ?? await _scoringService.GetDefaultScoringSystemIdAsync(clubId, NotEmpty(seasonId));

    private static Guid? NotEmpty(Guid? id) => id == Guid.Empty ? null : id;

    public async Task<Guid> EnsureRegattaFleetSeriesAsync(string clubInitials, Guid regattaId, Guid fleetId,
        string updatedBy)
    {
        var clubId = await _clubService.GetClubId(clubInitials);
        var regatta = await _regattaService.GetRegattaAsync(regattaId);
        if (regatta == null || regatta.ClubId != clubId)
        {
            throw new UnauthorizedAccessException("The regatta isn't the club's.");
        }
        var heats = await GetRegattaFleetHeatsAsync(clubInitials, regatta);
        if (!heats.TryGetValue(fleetId, out var fleetHeats))
        {
            throw new Core.Services.RaceSetRuleException("The fleet's races in this regatta aren't heats.");
        }
        return fleetHeats.SeriesId
            ?? await _regattaService.EnsureFleetSeriesAsync(regattaId, fleetId, updatedBy);
    }

    public async Task<string> GetSeriesHeatsAsRacesWarningAsync(Series series, Guid? newScoringSystemId)
    {
        if (series == null)
        {
            return null;
        }
        // No system of its own: the series is scored by its regatta's, else the defaults.
        var newSystemId = NotEmpty(newScoringSystemId);
        if (newSystemId == null)
        {
            var regatta = await _regattaService.GetRegattaForSeriesAsync(series.Id);
            newSystemId = regatta != null
                ? await RegattaSystemIdAsync(regatta.ClubId, regatta.ScoringSystemId,
                    regatta.Season?.Id ?? series.Season?.Id)
                : await _scoringService.GetDefaultScoringSystemIdAsync(series.ClubId, NotEmpty(series.Season?.Id));
        }
        return await HeatsAsRacesWarningAsync([series], newSystemId);
    }

    public async Task<string> GetRegattaHeatsAsRacesWarningAsync(Regatta regatta, Guid? newScoringSystemId,
        Guid? newSeasonId)
    {
        if (regatta == null)
        {
            return null;
        }
        // Only the series that follow the regatta move to its new system: those with no system
        // of their own, or the regatta's old one (RegattaService.UpdateAsync). A fleet scored by
        // its own system keeps it.
        var following = (regatta.Series ?? [])
            .Where(s => NotEmpty(s.ScoringSystemId) == null || s.ScoringSystemId == regatta.ScoringSystemId)
            .ToList();
        var newSystemId = await RegattaSystemIdAsync(regatta.ClubId, newScoringSystemId,
            NotEmpty(newSeasonId) ?? regatta.Season?.Id);
        return await HeatsAsRacesWarningAsync(following, newSystemId);
    }

    // The warning when the system that will score the series doesn't score heats and any of
    // them has RaceSets. Null for no system: the series aren't scored.
    private async Task<string> HeatsAsRacesWarningAsync(IEnumerable<Series> seriesList, Guid? newScoringSystemId)
    {
        if (newScoringSystemId == null || newScoringSystemId == Guid.Empty)
        {
            return null;
        }
        var newSystem = await _scoringService.GetScoringSystemAsync(newScoringSystemId.Value);
        if (newSystem == null
            || ScoringCalculatorRegistry.Find(newSystem.CalculatorType)?.RaceStructure == RaceStructure.Heats)
        {
            return null;
        }
        var names = new List<string>();
        foreach (var series in seriesList ?? [])
        {
            if (await UsesHeatsAsync(series)
                && (await _raceSetService.GetRaceSetsAsync(series.Id) ?? []).Count > 0)
            {
                names.Add(series.Name);
            }
        }
        if (names.Count == 0)
        {
            return null;
        }
        return $"{String.Join(", ", names)} {(names.Count == 1 ? "has" : "have")} heats. "
            + $"{newSystem.Name} scores each heat as a separate race, and boats get "
            + "DNC in the heats they didn't sail.";
    }

    // The RaceSet the next division is for: the last one while it has no results (dividing
    // again replaces its heats), else a new one. SHRS divides the next race to sail: the first
    // of the races at the end with no results, as later ones were planned ahead (3.2).
    private static (int Number, bool Replaces) NextDivision(IList<RaceSet> raceSets, bool shrs)
    {
        static bool HasResults(RaceSet rs) => (rs.Races ?? []).Any(r => r.Scores?.Count > 0);
        int next = raceSets.Count;
        while (next > 0 && !HasResults(raceSets[next - 1]) && (shrs || next == raceSets.Count))
        {
            next--;
        }
        return next < raceSets.Count
            ? (raceSets[next].Number, true)
            : ((raceSets.LastOrDefault()?.Number ?? 0) + 1, false);
    }

    public async Task<RegattaLinkViewModel> GetRegattaLinkAsync(string clubInitials, Series series)
    {
        // Skips the lookup for club series. Older regatta series have no type, so they look.
        if (series == null || series.Type is SeriesType.Standard or SeriesType.Summary)
        {
            return null;
        }
        var regatta = await _regattaService.GetRegattaForSeriesAsync(series.Id);
        return regatta == null || regatta.ClubId != series.ClubId
            ? null
            : new RegattaLinkViewModel(regatta.Name, RegattaPath(clubInitials, regatta));
    }

    private static string RegattaPath(string clubInitials, Regatta regatta) =>
        $"/{clubInitials}/Regatta/{regatta.Season?.UrlName}/{regatta.UrlName}";

    // The series' results page. A regatta's series show on the regatta page, in the fleet's
    // section.
    private async Task<string> ResultsPathAsync(string clubInitials, Series series) =>
        (await ResultsLinkAsync(clubInitials, series)).Path;

    // The results page, and the regatta's name when that's the regatta page.
    private async Task<(string Path, string RegattaName)> ResultsLinkAsync(string clubInitials, Series series)
    {
        var regatta = await _regattaService.GetRegattaForSeriesAsync(series.Id);
        if (regatta == null)
        {
            return ($"/{clubInitials}/{series.Season?.UrlName}/{series.UrlName}", null);
        }
        var path = RegattaPath(clubInitials, regatta);
        if (series.FleetId.HasValue)
        {
            var fleets = await _clubService.GetAllFleets(series.ClubId);
            var fleet = fleets?.FirstOrDefault(f => f.Id == series.FleetId);
            if (fleet != null)
            {
                path += $"#{UrlUtility.GetUrlName(fleet.ShortName)}";
            }
        }
        return (path, regatta.Name);
    }
}
