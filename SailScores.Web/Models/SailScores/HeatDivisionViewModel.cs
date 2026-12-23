using SailScores.Core.Model;
using SailScores.Core.Scoring.RaceSets;
using SailScores.Core.Services;

namespace SailScores.Web.Models.SailScores;

// The scorer's choices for a heat division, from the query string; empty for the defaults.
public class HeatDivisionQuery
{
    public HmsSchedule? Schedule { get; set; }
    public int? Heats { get; set; }
    public Guid? FleetId { get; set; }

    // Race 1: the seeded boats, strongest first.
    public IList<Guid> Seeded { get; set; } = [];

    // Whether Withdraw is the scorer's choice; otherwise HMS 1.3(b) decides.
    public bool WithdrawChosen { get; set; }
    public IList<Guid> Withdraw { get; set; } = [];
    public IList<Guid> Returning { get; set; } = [];

    // SHRS: the movement method with two heats, and whether to divide into finals (null: once
    // the planned qualifying races are complete).
    public ShrsMovementMethod? Method { get; set; }
    public bool? Finals { get; set; }

    // SHRS: plan the race after the last qualifying race, which has no results yet (3.2).
    public bool Ahead { get; set; }
}

// The confirmed division as posted, and the choices it was made with. Each boat is one
// Placement, in order: "{heat index}:{competitor id}" (0 is the top heat), or
// "W:{competitor id}" for a withdrawn boat. A boat left out posts an empty value.
public class HeatDivisionForm : HeatDivisionQuery
{
    public const string WithdrawnKey = "W";

    public IList<string> Placement { get; set; } = [];
    public DateTime? Date { get; set; }
}

public class HeatDivisionViewModel
{
    public string ClubInitials { get; set; }
    public Guid SeriesId { get; set; }
    public string SeriesName { get; set; }
    public string IndexPath { get; set; }
    public string RaceSetLabel { get; set; }
    public string RaceLabel { get; set; }

    public int TargetNumber { get; set; }
    public bool ReplacesExisting { get; set; }

    // Re-dividing: the heats shown are the ones confirmed, not a new division.
    public bool ShowsSaved { get; set; }
    public int? FromNumber { get; set; }
    public HeatDivisionKind Kind { get; set; }

    public string Problem { get; set; }
    public string Error { get; set; }

    public HeatDivisionQuery Query { get; set; } = new();
    public HmsSchedule? Schedule { get; set; }
    public IList<HmsSchedule> ScheduleOptions { get; set; } = [];
    public int HeatCount { get; set; }
    public IList<int> HeatCountOptions { get; set; } = [];
    public IList<Fleet> FleetOptions { get; set; } = [];
    public Guid? FleetId { get; set; }
    public DateTime Date { get; set; }

    public IList<HeatDivisionBoatViewModel> Candidates { get; set; } = [];
    public IList<HeatDivisionBoatViewModel> Withdrawn { get; set; } = [];
    public bool WithdrawalRequired { get; set; }

    // Notes for the scorer: ties a heat boundary splits.
    public IList<string> Notes { get; set; } = [];

    // Race 1's seeded boats, strongest first.
    public IList<HeatDivisionBoatViewModel> SeededBoats { get; set; } = [];

    // The proposed heats, top first, editable before confirming.
    public IList<HeatDivisionHeatViewModel> Heats { get; set; } = [];
    public IList<HeatDivisionBoatViewModel> WithdrawnBoats { get; set; } = [];

    // The fleet's boats in no heat and not withdrawn: late entries, and boats the scorer took
    // out. They aren't posted, so they don't sail the race.
    public IList<HeatDivisionBoatViewModel> UnplacedBoats { get; set; } = [];

    // Every boat the scorer can put in a heat or seed: the event's, and the fleet's for a late
    // entry. The page adds and pastes only these.
    public IList<HeatDivisionBoatViewModel> FleetBoats { get; set; } = [];

    // SHRS (docs/ScoringSystems/Shrs2026.md): Race 1 seeding, movement by the table, or the
    // finals fleets. No withdrawn list: a withdrawn boat stays in its heat and is scored DNC.
    public bool IsShrs { get; set; }
    public ShrsDivisionKind ShrsKind { get; set; }
    public string TargetTitle { get; set; }
    public string FromTitle { get; set; }
    public ShrsMovementMethod Method { get; set; }
    public IList<ShrsMovementMethod> MethodOptions { get; set; } = [];
    public bool CanDivideIntoFinals { get; set; }
    public bool QualifyingComplete { get; set; }
    public IList<string> IncompleteQualifying { get; set; } = [];

    // SHRS finals: the qualifying ranking the fleets are cut from, best first.
    public IList<HeatDivisionRankingRowViewModel> Ranking { get; set; } = [];
    public IList<string> RankingRaces { get; set; } = [];
    public int RankingDiscards { get; set; }
    public bool TemporaryDiscard { get; set; }

    public string Title
    {
        get
        {
            if (!IsShrs)
            {
                return $"{Divide} the fleet for {RaceSetLabel} {TargetNumber}";
            }
            return ShrsKind == ShrsDivisionKind.Finals ? "Divide into finals fleets" : $"{Divide} the fleet for {TargetTitle}";
        }
    }

    // The hyphen marks that the heats are made again.
    private string Divide => ReplacesExisting ? "Re-divide" : "Divide";
}

// SHRS finals: a boat's place in the qualifying ranking.
public class HeatDivisionRankingRowViewModel
{
    public int Rank { get; set; }
    public string Label { get; set; }
    public decimal Total { get; set; }

    // The qualifying races whose scores the ranking excludes ("Race 2").
    public IList<string> Excluded { get; set; } = [];
    public string Fleet { get; set; }
    public bool Withdrawn { get; set; }
}

public class HeatDivisionBoatViewModel
{
    public Guid Id { get; set; }
    public string Label { get; set; }
    // What a pasted line is matched on: the sail number, or the name for a boat without one.
    public string Key { get; set; }
    public string AlternativeKey { get; set; }
    public bool Selected { get; set; }

    // SHRS movement: the boat's result in the race before ("2nd in heat 1"), or "new".
    public string Detail { get; set; }
}

public class HeatDivisionHeatViewModel
{
    public string StartName { get; set; }

    // "Heat B", or an SHRS finals fleet's name ("Gold").
    public string Title { get; set; }
    public IList<HeatDivisionBoatViewModel> Boats { get; set; } = [];
    public int Count => Boats.Count;
}
