using SailScores.Api.Enumerations;

namespace SailScores.Database.Entities;

// One of the two teams sailing a team race, and its side. A race has one team on each side.
public class RaceTeam
{
    public Guid Id { get; set; }

    public Guid RaceId { get; set; }
    public Race Race { get; set; }

    public Guid TeamId { get; set; }
    public Team Team { get; set; }

    [StringLength(20)]
    public TeamSide Side { get; set; }
}
