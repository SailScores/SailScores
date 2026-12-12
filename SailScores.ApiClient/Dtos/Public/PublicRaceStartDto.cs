using System;
using System.ComponentModel.DataAnnotations;

namespace SailScores.Api.Dtos.Public
{
    // One start of a RaceSet (an HMS heat): a race of its own, with race detail at Url.
    public class PublicRaceStartDto
    {
        [Required]
        public Guid Id { get; set; }

        // How the start is shown, e.g. "A".
        [StringLength(20)]
        public string StartName { get; set; }

        // 1 = the top start (HMS: heat A). Not the sailing order.
        public int? StartRank { get; set; }

        [StringLength(50)]
        public string State { get; set; }

        [StringLength(500)]
        public string Url { get; set; }

        [StringLength(500)]
        public string HtmlUrl { get; set; }
    }
}
