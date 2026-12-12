using System.ComponentModel.DataAnnotations.Schema;

namespace SailScores.Database.Entities;

public class ScoreCode
{
    public Guid Id { get; set; }
    public Guid ScoringSystemId { get; set; }
    [StringLength(20)]
    public String Name { get; set; }
    [StringLength(1000)]
    public String Description { get; set; }
    [StringLength(100)]
    public string Formula { get; set; }
    [Column("FormulaValue_Decimal", TypeName = "decimal(6,3)")]
    public decimal? FormulaValueDecimal { get; set; }
    public int? FormulaValue { get; set; }
    public string ScoreLike { get; set; }
    public bool? Discardable { get; set; }
    public bool? CameToStart { get; set; }
    public bool? Started { get; set; }
    public bool? Finished { get; set; }
    public bool? PreserveResult { get; set; }
    // True (or not set): a boat with this code doesn't count as a finisher ahead, so where
    // places are worked out from the boats ahead, the boats behind it move up a place (DSQ).
    // False: it counts as a finisher ahead and the boats behind keep their places (RDG, TIE).
    public bool? AdjustOtherScores { get; set; }
    // high point: count as participation even if not CameToStart
    public bool? CountAsParticipation { get; set; }
    // Averaging calculators: include this score in the average? Null uses the calculator's rule.
    public bool? IncludeInAverage { get; set; }

}
