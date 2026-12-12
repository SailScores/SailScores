namespace SailScores.Database.Entities;

// The starts (Races) that score as one result, and one results column of their series.
// In HMS the MYA "Race" is a RaceSet and each MYA "Heat" is a Race in it.
// See docs/Features-EventFormats.md.
public class RaceSet
{
    public Guid Id { get; set; }
    public Guid ClubId { get; set; }

    public Guid SeriesId { get; set; }
    public Series Series { get; set; }

    // Position in the series, from 1.
    public int Number { get; set; }

    [StringLength(200)]
    public String Name { get; set; }

    // Format values as JSON (Core.Model.RaceSetSettings), e.g. {"PromoteCount":4}. Null uses
    // the format's defaults.
    [StringLength(2000)]
    public String Settings { get; set; }

    public IList<Race> Races { get; set; }

    [Column("UpdatedDateUtc")]
    public DateTime? UpdatedDate { get; set; }
    [StringLength(128)]
    public String UpdatedBy { get; set; }
}
