namespace SailScores.Database.Entities;

// Race wins deducted from a team in a stage by a protest committee (RRS D3.3(a)). Deducted wins
// aren't given to another team.
public class TeamPenalty
{
    public Guid Id { get; set; }

    public Guid SeriesId { get; set; }
    public Series Series { get; set; }

    public Guid TeamId { get; set; }
    public Team Team { get; set; }

    public decimal WinsDeducted { get; set; }

    // The race and the reason, as the scorer writes them ("Race 3.2: rule 14, damage").
    [StringLength(200)]
    public String Reason { get; set; }
}
