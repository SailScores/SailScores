using SailScores.Api.Enumerations;
using System.ComponentModel.DataAnnotations.Schema;
using System.ComponentModel.DataAnnotations;

namespace SailScores.Database.Entities;

public class Race
{
    public Guid Id { get; set; }

    public Guid ClubId { get; set; }
    [StringLength(200)]
    public String Name { get; set; }

    public DateTime? Date { get; set; }

    [StringLength(30)]
    public RaceState? State { get; set; }

    // Typically the order of the race for a given date.
    // used for display order after date. 
    public int Order { get; set; }
    [StringLength(1000)]
    public String Description { get; set; }

    [StringLength(500)]
    public String TrackingUrl { get; set; }

    public Fleet Fleet { get; set; }
    public IList<Score> Scores { get; set; }

    public IList<SeriesRace> SeriesRaces { get; set; }

    [Column("UpdatedDateUtc")]
    public DateTime? UpdatedDate { get; set; }
    [StringLength(128)]
    public String UpdatedBy { get; set; }

    public Weather Weather { get; set; }

    // New fields for timing
    public DateTime? StartTime { get; set; }
    public bool TrackTimes { get; set; } = false;

    // Course length in nautical miles; required for PHRF Time-on-Distance scoring
    public decimal? CourseDistance { get; set; }

    // PHRF Time-on-Time B factor for this race; null = the handicap system's B, else 600.
    // Not carried to the next race.
    public decimal? PhrfTotB { get; set; }

    // Set when this race is one start of a RaceSet (an HMS heat). StartName is how the
    // start is shown ("A"). StartRank ranks the starts in the set, 1 = top (HMS: heat A); it is
    // not the sailing order (HMS heats sail lowest first), which is Order and StartTime.
    public Guid? RaceSetId { get; set; }
    public RaceSet RaceSet { get; set; }
    [StringLength(20)]
    public String StartName { get; set; }
    public int? StartRank { get; set; }

    // The flight the race is in: a block of races run under one boat assignment, numbered in
    // the race's series. It never changes scores. Team racing shows a race as "Match 1.2", its
    // flight and its order in the flight. See docs/Features-EventFormats.md#racesets-and-flights.
    public int? Flight { get; set; }
}