namespace SailScores.Database.Entities;

// A team in one team racing event (a regatta). Teams aren't kept from one event to the next.
// Its boats are competitors (TeamMember); a team may have more boats than sail in a race.
// See docs/Features-EventFormats-Teams.md.
public class Team
{
    public Guid Id { get; set; }
    public Guid ClubId { get; set; }

    public Guid RegattaId { get; set; }
    public Regatta Regatta { get; set; }

    [Required]
    [StringLength(100)]
    public String Name { get; set; }

    // A short form for grids and race cards ("RTYC"); null uses the name.
    [StringLength(20)]
    public String ShortName { get; set; }

    // The team's position in the event's list: its seed or draw.
    public int Order { get; set; }

    public IList<TeamMember> Members { get; set; }
}
