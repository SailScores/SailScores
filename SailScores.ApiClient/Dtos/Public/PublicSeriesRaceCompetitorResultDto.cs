using System;
using System.ComponentModel.DataAnnotations;

namespace SailScores.Api.Dtos.Public
{
    public class PublicSeriesRaceCompetitorResultDto
    {
        [Required]
        public Guid CompetitorId { get; set; }

        [Range(1, int.MaxValue)]
        public int? Place { get; set; }

        [StringLength(20)]
        public string Code { get; set; }

        // In a RaceSet: the start the boat was scored in (HMS: its heat, "B").
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public string StartName { get; set; }

        public decimal? ScoreValue { get; set; }

        public decimal? PerfectScoreValue { get; set; }

        public bool Discard { get; set; }

        public TimeSpan? ElapsedTime { get; set; }

        public DateTimeOffset? FinishTimeUtc { get; set; }
    }
}
