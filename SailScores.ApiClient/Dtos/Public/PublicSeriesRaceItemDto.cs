using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace SailScores.Api.Dtos.Public
{
    public class PublicSeriesRaceItemDto
    {
        [Required]
        public Guid Id { get; set; }

        public DateTimeOffset? DateUtc { get; set; }

        public int Order { get; set; }

        [StringLength(50)]
        public string State { get; set; }

        [StringLength(30)]
        public string WindSpeed { get; set; }

        [StringLength(30)]
        public string WindSpeedUnits { get; set; }

        public decimal? WindDirectionDegrees { get; set; }

        [StringLength(50)]
        public string WeatherIcon { get; set; }

        [Required]
        [StringLength(200)]
        public string Name { get; set; }

        [Required]
        [StringLength(100)]
        public string ShortName { get; set; }

        // The race's detail. Null for a RaceSet: its starts have their own.
        [StringLength(500)]
        public string Url { get; set; }

        [StringLength(500)]
        public string HtmlUrl { get; set; }

        // A RaceSet (HMS race) scored as one column: Id is the RaceSet's id. Null for a race.
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public Guid? RaceSetId { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? RaceSetNumber { get; set; }

        // An SHRS RaceSet's stage: "Qualifying" or "Final". Null otherwise.
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string Stage { get; set; }

        // A RaceSet's starts (HMS heats), top start first.
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public IList<PublicRaceStartDto> Starts { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public IList<PublicSeriesRaceCompetitorResultDto> CompetitorResults { get; set; }

    }
}
