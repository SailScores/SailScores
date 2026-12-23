using System.ComponentModel.DataAnnotations;

namespace SailScores.Web.Models.SailScores;

public class ScoreCodeViewModel
{

    public Guid Id { get; set; }
    public Guid ClubId { get; set; }
    public Guid ScoringSystemId { get; set; }
    [StringLength(20)]
    public String Name { get; set; }
    [StringLength(1000)]
    public String Description { get; set; }

    // can be:
    // COD - Use value of ScoreLike to find another code to use
    // FIN+ - competitors who finished this race + FormulaValue
    // SER+ - competitors in this series + FormulaValue
    // CTS+ - competitors who came to start + FormulaValue
    // STR+ - competitors who started (no code, or a code marked Started) + FormulaValue
    // In high point percentage and linear high point systems, FIN+, SER+, CTS+ and STR+ score the points for a place
    // FormulaValue places behind the last of those boats (HighPointPlacesBehindFormula)
    // AVE - average of all non-discarded races
    // AVE P - average of prior races only
    // AVE ND - average excluding discards
    // AVE W - average of all non-discarded races, rounded to whole number
    // AVE W P - average of prior races only, rounded to whole number
    // AVE W ND - average excluding discards, rounded to whole number
    // PLC% - Place + xx% of DNF score (xx is stored FormulaValue)
    // PLC+ - Place + the points the scorer entered (DPI), no more than the DNF score
    // MAN - allow scorer to enter score manually
    // TIE - Tied with previous finisher
    public string Formula { get; set; }

    [Display(Name = "Formula Value")]
    [Range(0, 999.999, ErrorMessage = "Formula Value must be between 0 and 999.999.")]
    [DisplayFormat(DataFormatString = "{0:0.###}", ApplyFormatInEditMode = true)]
    public decimal? FormulaValue { get; set; }
    [Display(Name = "Score like another code:")]
    public string ScoreLike { get; set; }
    [Display(Name = "Result can be discarded")]
    public bool Discardable { get; set; }

    // These next three could be rolled up into one value with four options:
    // Competitor made it to:
    //   None
    //   Came To Start
    //   Started but did not finish
    //   Finished
    [Display(Name = "Came To Start")]
    public bool CameToStart { get; set; }
    public bool Started { get; set; }
    public bool Finished { get; set; }
    [Display(Name = "Preserve the finish place")]
    public bool PreserveResult { get; set; }

    // True (or not set): a boat with this code doesn't count as a finisher ahead, so where
    // places are worked out from the boats ahead, the boats behind it move up a place (DSQ).
    // False: it counts as a finisher ahead and the boats behind keep their places (RDG, TIE).
    [Display(Name = "Adjust other competitors finishing after this score")]
    public bool AdjustOtherScores { get; set; }

    // For High Point scoring, even if not "Came To Start" count this as a race
    // towards participation
    [Display(Name = "Count as Participation (For codes not set as \"Came To Start\")")]
    public bool CountAsParticipation { get; set; }

    // Only used by average-based scoring systems. Null uses the scoring system's rule.
    [Display(Name = "Include in average")]
    public bool? IncludeInAverage { get; set; }

}
