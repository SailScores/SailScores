namespace SailScores.Core.Scoring.RaceSets;

// How a RaceSet's heats are scored. See docs/Features-EventFormats.md.
public enum HeatScoring
{
    // Each heat is its own race, scored by place within the heat (HMS Race 1, HMS 2.3; split
    // fleets).
    Separately,

    // One order of finishing places from the top heat down: a lower heat's places continue from
    // the heat above (HMS Race 2 and later, HMS 3.3).
    RunOn
}

// The boat counts a RaceSet gives the formulas for a score in one of its heats (HEAT+,
// HEAT+ LOW, EVT+; docs/ScoringSystems/Hms2022.md, "RaceSet formulas").
//
// HeatLast: the score the heat's last scheduled boat would have had if every scheduled boat had
// finished correctly. Run on, that counts on from the heats above (HMS 3.4(a), (b)); scored
// separately, it is the heat's scheduled boats.
// LargestHeat: the scheduled boats in the RaceSet's largest heat (HMS 2.4).
// IsLowestHeat: the heat is the lowest one with any boat scheduled (HMS 3.4(b), (d)).
// EventBoats: the boats competing in the event (the series' competitors).
public sealed record HeatCounts(
    HeatScoring Scoring,
    int HeatLast,
    int LargestHeat,
    bool IsLowestHeat,
    int EventBoats);

// The stage of an event a RaceSet is in (SHRS: the Qualifying Series or the Final Series). Both
// stages are in one series; see docs/ScoringSystems/Shrs2026.md.
public enum RaceSetStage
{
    Qualifying,
    Final
}
