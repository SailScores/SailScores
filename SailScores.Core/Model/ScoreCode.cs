using System;
using System.ComponentModel.DataAnnotations;

namespace SailScores.Core.Model
{
    public class ScoreCode
    {
        public Guid Id { get; set; }
        public Guid ClubId { get; set; }
        public Guid ScoringSystemId { get; set; }
        [StringLength(20)]
        public String Name { get; set; }
        [StringLength(1000)]
        public String Description { get; set; }

        // Formula can be:
        // COD - Use value of ScoreLike to find another code to use
        // FIN+ - competitors who finished this race + FormulaValue
        // SER+ - competitors in this series + FormulaValue
        // CTS+ - competitors who came to start + FormulaValue
        // STR+ - competitors who started (no code, or a code marked Started) + FormulaValue
        // In high point percentage and linear high point systems, FIN+, SER+, CTS+ and STR+ score the points for a place
        // FormulaValue places behind the last of those boats (HighPointPlacesBehindFormula)
        // HEAT+, HEAT+ LOW, EVT+ - boat counts from the score's heat in a RaceSet + FormulaValue
        //   (Scoring/Formulas/HeatPlusFormulas.cs)
        // AVE - average of all non-average races
        // AVE ND - average of all non-discarded races
        // AVE P - average of prior races
        // PLC% - Place + xx% of DNF score (xx is stored FormulaValue)
        // PLC+ - Place + the points the scorer entered (DPI), no more than the DNF score
        // MAN - allow scorer to enter score manually
        // FIX - always use the value supplied in FormulaValue for this result
        // TIE - Tied with previous finisher
        public string Formula { get; set; }
        public decimal? FormulaValue { get; set; }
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
        public bool? CountAsParticipation { get; set; }
        // Averaging calculators: include this score in the average? Null uses the calculator's rule.
        public bool? IncludeInAverage { get; set; }

    }
}
