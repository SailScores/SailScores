namespace SailScores.Web.Models.SailScores;

// A fleet offered in the competitor filter on Fleet Create and Edit: picking it matches the
// competitors in that fleet (its chosen boats, or the boats of its chosen classes).
public class FleetFilterOption
{
    public Guid Id { get; set; }
    public string Name { get; set; }
    public bool IsActive { get; set; }
    public IList<Guid> CompetitorIds { get; set; } = new List<Guid>();
}
