namespace SailScores.Web.Models.SailScores;

// A regatta fleet whose races are heats (HMS): the scorer's buttons and the public fleet board
// link in the fleet's section of the regatta page.
public class RegattaFleetHeatsViewModel
{
    public Guid RegattaId { get; set; }
    public Guid FleetId { get; set; }

    // Null until the fleet's series exists: the regatta creates it with the first race, or
    // when the scorer first opens the fleet's heats.
    public Guid? SeriesId { get; set; }

    // The format's words ("Race", "Heat").
    public string RaceSetLabel { get; set; }
    public string RaceLabel { get; set; }

    // Whether the format divides the fleet into heats (HMS), the RaceSet the next division is
    // for, and whether it replaces that RaceSet's heats.
    public bool CanDivide { get; set; }
    public int DivideNumber { get; set; }
    public bool DivideReplaces { get; set; }

    // Null until the fleet has heats.
    public FleetBoardLinkViewModel FleetBoard { get; set; }
}
