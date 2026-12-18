namespace SailScores.Web.Models.SailScores;

// The race form's quick-add buttons mark the boats of another race of the fleet that day
// (#517). Loaded by Scripts/raceEditor.ts when the fleet, date or race number changes.
public class SameDayRaceViewModel
{
    public int RaceNumber { get; set; }
    public IList<Guid> CompetitorIds { get; set; } = [];
}
