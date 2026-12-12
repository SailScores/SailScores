namespace SailScores.Database.Entities;

// A boat (competitor) of a team. A boat's finishes count for its team.
public class TeamMember
{
    public Guid Id { get; set; }

    public Guid TeamId { get; set; }
    public Team Team { get; set; }

    public Guid CompetitorId { get; set; }
    public Competitor Competitor { get; set; }
}
