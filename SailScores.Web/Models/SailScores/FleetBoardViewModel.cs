using System.Text.Json.Serialization;
using SailScores.Core.Scoring.RaceSets;

namespace SailScores.Web.Models.SailScores;

// The public fleet board for a heats series (HMS): the current race's heats as they sail, who
// moves up, and who is scheduled in the heats still to sail. Only confirmed heats are shown.
public class FleetBoardViewModel
{
    public string ClubInitials { get; set; }
    public Guid SeriesId { get; set; }
    public string SeriesName { get; set; }
    public string SeriesPath { get; set; }
    public string RaceSetLabel { get; set; }
    public string RaceLabel { get; set; }

    // The race on the board: the first with a heat still to sail, else the last. Null when the
    // series has no races yet.
    public int? Number { get; set; }
    public Guid? RaceSetId { get; set; }
    public HeatScoring HeatScoring { get; set; }

    // In sailing order: the lowest heat first (HMS 1.2).
    public IList<FleetBoardHeatViewModel> Heats { get; set; } = [];

    // Withdrawn boats (HMS 1.3), by sail number.
    public IList<string> Withdrawn { get; set; } = [];

    // Every heat of the race has results.
    public bool Finished { get; set; }

    // The heat sailing is the race's last to sail: the next heat is the next race's, which isn't
    // divided until this race's results are in.
    public bool NextRaceAfterSailing { get; set; }
    public int? PreviousNumber { get; set; }
    public Guid? PreviousRaceSetId { get; set; }

    // "Race 2", or for SHRS "Final 1"; and the race before's, for its result link.
    public string Title { get; set; }
    public string PreviousTitle { get; set; }

    // SHRS (docs/ScoringSystems/Shrs2026.md): heats sail from heat 1; a finals race has a heat
    // per fleet, lowest fleet first.
    public bool IsShrs { get; set; }
    public bool IsFinal { get; set; }

    // SHRS qualifying: the next race's heats by the movement table, filled in as each heat of
    // this race is scored (Anzam's SHRSRepeater). Null when there's no next qualifying race.
    public string NextRaceTitle { get; set; }
    public IList<FleetBoardNextHeatViewModel> NextHeats { get; set; } = [];

    // The next race was planned ahead (SHRS 3.2): NextHeats are its heats as set.
    public bool NextRacePlanned { get; set; }

    // The heats of this race still to be scored, so the next race's heats aren't complete.
    public IList<string> NextHeatsWaitingFor { get; set; } = [];

    // For a shared screen: large type, the heat sailing and the one after (Board?display=true).
    [JsonIgnore]
    public bool Display { get; set; }

    [JsonIgnore]
    public int RefreshSeconds { get; set; } = 30;

    // Changes whenever anything on the board does (the ETag).
    [JsonIgnore]
    public string Version { get; set; }
}

public enum FleetBoardHeatStatus
{
    Finished,
    // The lowest heat without results: sailing now, or next if score entry is up to date.
    Sailing,
    ToSail,
    Abandoned
}

// SHRS: a heat of the next qualifying race, as far as this race's results go.
public class FleetBoardNextHeatViewModel
{
    public string Title { get; set; }
    public IList<FleetBoardBoatViewModel> Boats { get; set; } = [];
}

public class FleetBoardHeatViewModel
{
    public string StartName { get; set; }

    // "Heat 2", or an SHRS finals fleet ("Gold").
    public string Title { get; set; }

    // SHRS finals: the fleet's finals races, this one included.
    public int? RacesSailed { get; set; }
    public FleetBoardHeatStatus Status { get; set; }

    // To sail: the next heat after the one sailing. The board always shows these two, so a
    // board behind on score entry still shows the heat on the water.
    public bool SailsAfter { get; set; }

    // Finished: the finishing order. To sail: the boats moving up from below, then the boats
    // scheduled by the division.
    public IList<FleetBoardBoatViewModel> Boats { get; set; } = [];

    // To sail, heat below not finished yet: how many boats will move up from it.
    public int PendingFromBelow { get; set; }

    // To sail: Boats lists boats of the heat below tied for its last places moving up (TiedForUp);
    // this many of them move up, as the race officer decides.
    public int TiedFromBelowPlaces { get; set; }
    public string BelowName { get; set; }

    // To sail, without a confirmed division.
    public bool NotListed { get; set; }
}

public class FleetBoardBoatViewModel
{
    public string SailNumber { get; set; }
    public string Name { get; set; }
    public int? Place { get; set; }
    public string Code { get; set; }

    // Moves (or moved) up to the heat above.
    public bool MovesUp { get; set; }

    // To sail: moved up from the heat below.
    public bool FromBelow { get; set; }

    // Tied for the last places moving up, and the tie-break doesn't separate them: the race
    // officer decides which move up (a coin toss).
    public bool TiedForUp { get; set; }

    // SHRS next race: where the boat comes from ("1st, heat 2").
    public string From { get; set; }
}

// The link to a series' fleet board: prominent while the event is under way.
public class FleetBoardLinkViewModel
{
    public string Url { get; set; }
    public bool IsLive { get; set; }
    public string Text { get; set; }
}
