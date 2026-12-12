namespace SailScores.Web.Models.SailScores;

// A regatta's dates, so the race form can warn when a club race falls during one.
public class RegattaDateOption
{
    public Guid Id { get; set; }
    public string Name { get; set; }
    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }
}
