using SailScores.Web.Models.SailScores;

namespace SailScores.Web.Services.Interfaces;

// The scorer's "Divide the fleet" page for an HMS series: propose the next race's heats from
// the race before (or seed Race 1), let the scorer change them, and store them.
public interface IHeatDivisionPageService
{
    // Null when the club has no such series.
    Task<HeatDivisionViewModel> GetAsync(string clubInitials, Guid seriesId, HeatDivisionQuery query);

    // Stores the posted heats as the next race's division and rescores the series. A sail number
    // that isn't one boat, or a division the rules refuse, throws RaceSetRuleException. Returns
    // the RaceSet's number.
    Task<int> ConfirmAsync(string clubInitials, Guid seriesId, HeatDivisionForm form, string updatedBy);
}
