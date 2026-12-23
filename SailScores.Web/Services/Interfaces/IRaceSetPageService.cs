using SailScores.Core.Model;
using SailScores.Core.Scoring.RaceSets;
using SailScores.Web.Models.SailScores;

namespace SailScores.Web.Services.Interfaces;

// The scorer's RaceSet page for a heats series (HMS). Every change rescores the series. A
// series or RaceSet that isn't the club's throws UnauthorizedAccessException; an action the
// RaceSet doesn't allow throws RaceSetRuleException with a message for the scorer.
public interface IRaceSetPageService
{
    // Null when the club has no such series.
    Task<RaceSetIndexViewModel> GetIndexAsync(string clubInitials, Guid seriesId);

    // Whether the series' scoring system scores RaceSets of heats (HMS).
    Task<bool> UsesHeatsAsync(Series series);

    // SHRS: the next qualifying race, its heats named 1, 2, 3 (or A, B, C when the system
    // letters them), every race's heats scored separately.
    Task CreateAsync(string clubInitials, Guid seriesId, int startCount, Guid fleetId, DateTime date,
        string updatedBy);

    // SHRS: the next finals race, with a heat for each of these fleets ("Gold"): the fleets the
    // finals already have, or for the first finals race the SHRS fleet names in order.
    Task CreateFinalAsync(string clubInitials, Guid seriesId, IList<string> fleets, Guid fleetId, DateTime date,
        string updatedBy);

    // Each returns the RaceSet's series.
    Task<Guid> AddHeatAsync(string clubInitials, Guid raceSetId, string updatedBy);
    Task<Guid> DeleteAsync(string clubInitials, Guid raceSetId, string updatedBy);
    // The public page for a RaceSet; null when the club has no such RaceSet.
    Task<RaceSetDetailsViewModel> GetDetailsAsync(string clubInitials, Guid raceSetId);

    // Verify's checks for one RaceSet, as the scorer's page shows them.
    Task<IList<RaceSetCheckViewModel>> GetChecksAsync(string clubInitials, Guid seriesId, Guid raceSetId);

    // Verify's findings for every race of a heats series, for its results page; null when none.
    Task<RaceSetChecksSummaryViewModel> GetSeriesChecksAsync(string clubInitials, Guid seriesId);

    // Makes the RaceSet's Preliminary heats Raced and rescores the series.
    Task<Guid> MakeFinalAsync(string clubInitials, Guid raceSetId, string updatedBy);

    // The same for every RaceSet of the series that's ready (CanMakeFinal), rescoring once.
    // finals: SHRS's finals races (true) or qualifying races (false); null for all. Returns the
    // titles of the RaceSets changed.
    Task<IList<string>> MakeAllFinalAsync(string clubInitials, Guid seriesId, bool? finals, string updatedBy);

    // The heat details for the race form; null when the race isn't a start of the RaceSet.
    Task<HeatEntryViewModel> GetHeatEntryAsync(string clubInitials, Guid raceSetId, Guid raceId);

    // The public fleet board; null when the club has no such heats series.
    Task<FleetBoardViewModel> GetFleetBoardAsync(string clubInitials, Guid seriesId);

    // The link to the series' fleet board; null when it isn't a heats series or has no races.
    Task<FleetBoardLinkViewModel> GetFleetBoardLinkAsync(string clubInitials, Series series);

    // The link from a series to its regatta's page; null when the series isn't in a regatta.
    Task<RegattaLinkViewModel> GetRegattaLinkAsync(string clubInitials, Series series);

    // The regatta's fleets whose races are heats, by fleet id. A fleet without a series yet
    // counts when the regatta's scoring system scores heats.
    Task<IDictionary<Guid, RegattaFleetHeatsViewModel>> GetRegattaFleetHeatsAsync(string clubInitials,
        Regatta regatta);

    // True when a race of the regatta can be one start, one results column: a fleet isn't in
    // fleetHeats (from GetRegattaFleetHeatsAsync), or, with no fleets yet, the regatta's scoring
    // system doesn't score heats. The regatta page offers New Race only then.
    Task<bool> TakesSingleStartRacesAsync(Regatta regatta, IDictionary<Guid, RegattaFleetHeatsViewModel> fleetHeats);

    // The regatta fleet's heats series, created when the fleet has none yet. Throws
    // InvalidOperationException when the fleet's races aren't heats.
    Task<Guid> EnsureRegattaFleetSeriesAsync(string clubInitials, Guid regattaId, Guid fleetId,
        string updatedBy);

    // A warning for the scorer when a scoring system change would score the series' heats as
    // separate races; null when it wouldn't. A null new system is "use default": the series is
    // then scored by its regatta's system, else the season's default, else the club's.
    Task<string> GetSeriesHeatsAsRacesWarningAsync(Series series, Guid? newScoringSystemId);

    // As above for a regatta's change, over the series that follow the regatta's system (a fleet
    // with its own system keeps it). A null new system is the season's default (newSeasonId, or
    // the regatta's season), else the club's.
    Task<string> GetRegattaHeatsAsRacesWarningAsync(Regatta regatta, Guid? newScoringSystemId, Guid? newSeasonId);

    Task<Guid> UpdateSettingsAsync(string clubInitials, Guid raceSetId, HeatScoring heatScoring,
        int? promoteCount, string updatedBy);
}
