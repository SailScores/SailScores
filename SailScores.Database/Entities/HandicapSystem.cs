namespace SailScores.Database.Entities;

public class HandicapSystem
{
    public Guid Id { get; set; }

    // null = site-wide standard system; never modified by clubs
    public Guid? ClubId { get; set; }

    [Required]
    [StringLength(100)]
    public string Name { get; set; }

    public Guid? ParentSystemId { get; set; }

    [ForeignKey("ParentSystemId")]
    public HandicapSystem ParentSystem { get; set; }

    public HandicapSystemType SystemType { get; set; }

    [StringLength(2000)]
    public string Description { get; set; }

    // PHRF Time-on-Time factors: corrected = elapsed × A / (B + rating). Null = 600.
    // B is the default for races that don't set their own. Shared systems leave both null.
    public decimal? PhrfTotA { get; set; }
    public decimal? PhrfTotB { get; set; }

    public IList<CompetitorHandicap> CompetitorHandicaps { get; set; }
    public IList<Club> DefaultForClubs { get; set; }
    public IList<Fleet> DefaultForFleets { get; set; }
    public IList<Series> DefaultForSeries { get; set; }
}

public enum HandicapSystemType
{
    // PHRF Time-on-Distance: corrected = elapsed_sec - (rating × distance_nm)
    PhrfToD = 1,
    // PHRF Time-on-Time: corrected = elapsed_sec × A / (B + rating); A and B default to 600
    PhrfToT = 2,
    // Portsmouth Yardstick: corrected = elapsed_sec / PY × 1000
    Portsmouth = 3,
    // Generic Time-on-Time with a multiplier (covers IRC/ORC when TCC is stored as Value)
    TimeOnTime = 4,
    // D-PY North American Portsmouth Yardstick: corrected = elapsed_sec / PY × 100
    PortsmouthDpy = 5,
}
