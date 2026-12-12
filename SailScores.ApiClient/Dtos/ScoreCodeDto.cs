using System;
using System.ComponentModel.DataAnnotations;

namespace SailScores.Api.Dtos
{
    public class ScoreCodeDto
    {
        public Guid Id { get; set; }
        public Guid ClubId { get; set; }
        [StringLength(20)]
        public string Name { get; set; }
        [StringLength(1000)]
        public String Description { get; set; }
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

    }
}
