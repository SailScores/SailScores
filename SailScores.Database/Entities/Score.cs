using System;
using System.ComponentModel.DataAnnotations;

namespace SailScores.Database.Entities;

public class Score
{
    public Guid Id { get; set; }
    public Competitor Competitor { get; set; }
    public Guid CompetitorId { get; set; }
    public Race Race { get; set; }
    public Guid RaceId { get; set; }
    public int? Place { get; set; }

    [StringLength(20)]
    public string Code { get; set; }
    public decimal? CodePoints { get; set; }

    // In a RaceSet (HMS heats): the boat's place in the RaceSet, on the score it was scored on;
    // null on its other heats' scores and when its score isn't a place (a code, redress).
    // Written when the RaceSet's own series is scored; competitor stats read it for heats.
    public int? RaceSetPlace { get; set; }

    // New fields for timing
    public DateTime? FinishTime { get; set; }
    public TimeSpan? ElapsedTime { get; set; }
}