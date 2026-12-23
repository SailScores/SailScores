using SailScores.Api.Enumerations;
using SailScores.Core.Model;
using SailScores.Core.Scoring.RaceSets;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace SailScores.Web.Models.SailScores;

// The scorer's page for a heats series (HMS): its RaceSets ("Race 3") and their starts
// ("Heat B"), in the words of the series' scoring system.
public class RaceSetIndexViewModel
{
    public string ClubInitials { get; set; }
    public Guid SeriesId { get; set; }
    public string SeriesName { get; set; }
    public string SeriesPath { get; set; }
    // When the series is in a regatta: SeriesPath is then the regatta page.
    public string RegattaName { get; set; }

    // "Race" and "Heat" for HMS.
    public string RaceSetLabel { get; set; }
    public string RaceLabel { get; set; }

    // The scoring system's promote count (HMS: 4); a RaceSet may change it.
    public int? DefaultPromoteCount { get; set; }

    public IList<RaceSetItemViewModel> RaceSets { get; set; } = [];

    // The heat to score next, for an event under way: the first RaceSet with a heat still to
    // score, and in it the lowest such heat (heats sail lowest first, HMS 1.2). Null when every
    // heat has results.
    public RaceSetHeatViewModel NextHeat { get; set; }
    public int? NextHeatRaceSetNumber { get; set; }

    // "Race 3", or "Final 2" (SHRS).
    public string NextHeatRaceSetTitle { get; set; }

    // For "Add race".
    public IList<Fleet> FleetOptions { get; set; } = [];
    public Guid? DefaultFleetId { get; set; }
    public DateTime DefaultDate { get; set; }
    public int DefaultStartCount { get; set; } = 2;
    public int MaxStarts { get; set; }

    // HMS heat division: the RaceSet "Divide the fleet" makes (the next, or the last while it
    // has no results), and whether it replaces that RaceSet's heats.
    public bool CanDivide { get; set; }
    public int DivideNumber { get; set; }
    public bool DivideReplaces { get; set; }

    // SHRS pre-assignment (3.2): the race that can be planned after the last qualifying race,
    // while that one is divided but has no results; null when none can.
    public int? AheadNumber { get; set; }

    // SHRS (docs/ScoringSystems/Shrs2026.md): RaceSets in two sections, Qualifying and Finals;
    // every race's heats scored separately, so no heat scoring or promotion settings.
    public bool IsShrs { get; set; }

    // SHRS: "Add race" adds the next qualifying race, with heats named 1, 2, 3 (or A, B, C).
    public int NextQualifyingNumber { get; set; }
    public bool LetteredHeats { get; set; }

    // SHRS: Final in the Add box, a box for each fleet, the ones to sail it ticked.
    public int NextFinalNumber { get; set; }
    public IList<RaceSetFleetOptionViewModel> FinalsFleets { get; set; } = [];

    // SHRS: the Add box opens on Final: the finals have started, or the planned qualifying
    // races are all there.
    public bool AddFinalFirst { get; set; }

    // SHRS: the scoring system's number of qualifying races (1.4), when it's set.
    public int? QualifyingRaces { get; set; }

    // "Races 1–6", "Races 1, 2 and 4", "Race 3", or "Race 6 and Final 1" when the words differ.
    public static string Names(IList<string> titles)
    {
        if (titles.Count < 2)
        {
            return titles.FirstOrDefault() ?? "";
        }
        var parts = titles.Select(t =>
        {
            var space = t.LastIndexOf(' ');
            return (Word: space > 0 ? t[..space] : null,
                Number: space > 0 && Int32.TryParse(t[(space + 1)..], out var n) ? n : (int?)null);
        }).ToList();
        if (parts.Any(p => p.Word == null || p.Number == null) || parts.Select(p => p.Word).Distinct().Count() > 1)
        {
            return $"{String.Join(", ", titles.Take(titles.Count - 1))} and {titles[^1]}";
        }
        var numbers = parts.Select(p => p.Number.Value).ToList();
        var word = $"{parts[0].Word}s";
        bool runOfThree = numbers.Count > 2
            && numbers.Zip(numbers.Skip(1)).All(pair => pair.Second == pair.First + 1);
        return runOfThree
            ? $"{word} {numbers[0]}–{numbers[^1]}"
            : $"{word} {String.Join(", ", numbers.Take(numbers.Count - 1))} and {numbers[^1]}";
    }
}

// SHRS: a finals fleet for "Add finals race".
public class RaceSetFleetOptionViewModel
{
    public string Name { get; set; }
    public int Rank { get; set; }
    public int RacesSailed { get; set; }
    public bool Selected { get; set; }
}

public class RaceSetItemViewModel
{
    public Guid Id { get; set; }
    public int Number { get; set; }
    public HeatScoring HeatScoring { get; set; }

    // "Race 3", or for SHRS "Final 2".
    public string Title { get; set; }

    // SHRS: a finals race, whose heats are the fleets sailing it ("Gold").
    public bool IsFinal { get; set; }

    // This RaceSet's own promote count; null uses the system's.
    public int? PromoteCount { get; set; }
    public int? EffectivePromoteCount { get; set; }

    // Top start first.
    public IList<RaceSetHeatViewModel> Heats { get; set; } = [];

    public bool HasResults => Heats.Any(h => h.BoatCount > 0);

    // Every heat that isn't abandoned has results and some are still Preliminary, as on the
    // race's own page.
    public bool CanMakeFinal => Heats.Any(h => h.State == RaceState.Preliminary)
        && Heats.All(h => h.State == RaceState.Abandoned || h.BoatCount > 0);

    // Verify's findings, most serious first.
    public IList<RaceSetCheckViewModel> Checks { get; set; } = [];
}

public class RaceSetHeatViewModel
{
    public Guid Id { get; set; }
    public string Name { get; set; }
    public string StartName { get; set; }
    public int? StartRank { get; set; }
    public RaceState? State { get; set; }
    public DateTime? Date { get; set; }
    public int BoatCount { get; set; }

    // Boats a confirmed heat division scheduled in the heat (not withdrawn ones).
    public int ScheduledCount { get; set; }

    // The heat to score next (RaceSetIndexViewModel.NextHeat).
    public bool IsNext { get; set; }
}

public class RaceSetCheckViewModel
{
    // True for something to fix; false for something to look at.
    public bool IsProblem { get; set; }
    public string Message { get; set; }
}

// Heat entry: what the race form shows when the race is a start of a RaceSet. Built on the
// server; never bound from the form.
[BindNever]
public class HeatEntryViewModel
{
    public string RaceSetLabel { get; set; }
    public string RaceLabel { get; set; }
    public int RaceSetNumber { get; set; }
    public string StartName { get; set; }
    public HeatScoring HeatScoring { get; set; }
    public int PromoteCount { get; set; }
    public string RaceSetPagePath { get; set; }

    // "Race 3 · Heat B"; for an SHRS finals race "Final 2 · Gold".
    public string Title { get; set; }

    // SHRS, a qualifying heat with results: each boat's heat in the next race (SHRS 3.1 ii),
    // in the heat's order. Empty otherwise, and after the last qualifying race.
    public string NextRaceTitle { get; set; }
    public IList<HeatEntryNextHeatViewModel> NextHeats { get; set; } = [];

    // The next race was planned ahead (SHRS 3.2): NextHeats give each boat's planned heat.
    public bool NextRacePlanned { get; set; }

    // Every start of the RaceSet, top first.
    public IList<RaceSetHeatViewModel> Heats { get; set; } = [];

    // Boats likely in this heat, outlined on the quick-add buttons: those a confirmed heat
    // division scheduled in it (ExpectedAreScheduled); else for HMS heats scored separately the
    // fleet's boats with no result yet in the race, and for SHRS its hint.
    public IList<Guid> ExpectedBoatIds { get; set; } = [];
    public string ExpectedFrom { get; set; }
    // The outlined buttons' tooltip when it isn't "In {ExpectedFrom}" (HMS Race 1 without a
    // division: "No result in Race 1 yet").
    public string ExpectedHint { get; set; }
    public bool ExpectedAreScheduled { get; set; }

    // The division's withdrawn boats, to enter as WDN (in the lowest heat).
    public IList<string> WithdrawnSailNumbers { get; set; } = [];

    // Heats run on: the top finishers of the heat below, moving up into this one.
    public string HeatBelowName { get; set; }
    public IList<Guid> MovingUpIds { get; set; } = [];

    // Boats of the heat below tied for its last places moving up, which the tie-break doesn't
    // separate: MovingUpTiedPlaces of them move up, as the race officer decides (a coin toss).
    public IList<Guid> MovingUpTiedIds { get; set; } = [];
    public int MovingUpTiedPlaces { get; set; }

    // Heats run on: the heat above, which this heat's top finishers move up to.
    public string HeatAboveName { get; set; }
    public bool HeatAboveHasResults { get; set; }
    public IList<Guid> HeatAboveBoatIds { get; set; } = [];

    // This heat's top finishers when it was last saved.
    public IList<Guid> SavedMovingUpIds { get; set; } = [];

    // For a dead heat the promote count splits, as the form changes: each boat's rank by the
    // tie-break (HMS 1.5(a)), 0 the best, boats it can't separate sharing a rank. Empty when no
    // earlier race counts for it (Race 2, after a Race 1 with heats), so every such tie is the
    // race officer's.
    public IDictionary<Guid, int> TieBreakRanks { get; set; } = new Dictionary<Guid, int>();

    // The score codes that tie a boat with the boat ahead (TIE).
    public IList<string> TieCodes { get; set; } = [];

    // Whether this heat's top finishers move up.
    public bool Promotes => HeatScoring == HeatScoring.RunOn && HeatAboveName != null && PromoteCount > 0;
}

// SHRS: a boat's heat in the next qualifying race.
public class HeatEntryNextHeatViewModel
{
    public int Position { get; set; }
    public string SailNumber { get; set; }
    public string Result { get; set; }
    public string NextHeat { get; set; }
}

// The public page for one RaceSet ("Race 3"): each heat's finishing order and the race result.
public class RaceSetDetailsViewModel
{
    public string ClubInitials { get; set; }
    public Guid Id { get; set; }
    public Guid SeriesId { get; set; }
    public string SeriesName { get; set; }
    public string SeriesPath { get; set; }
    public string RaceSetLabel { get; set; }
    public string RaceLabel { get; set; }
    public int Number { get; set; }
    public HeatScoring HeatScoring { get; set; }
    public DateTime? Date { get; set; }
    public bool CanEdit { get; set; }

    // Every heat has results and some are Preliminary: the scorer can mark the race not preliminary.
    public bool CanMakeFinal { get; set; }
    // Verify's checks, listed beside Mark as not preliminary; filled in for a scorer only.
    public IList<RaceSetCheckViewModel> Checks { get; set; } = [];

    // Top heat first.
    public IList<RaceSetDetailsHeatViewModel> Heats { get; set; } = [];

    // SHRS: "Final 2", or the qualifying race's number among qualifying races.
    public string DisplayTitle { get; set; }

    public string Title => DisplayTitle ?? $"{RaceSetLabel} {Number}";
}

public class RaceSetDetailsHeatViewModel
{
    public Guid Id { get; set; }
    public string StartName { get; set; }
    public RaceState? State { get; set; }

    // In finishing order; codes last.
    public IList<RaceSetDetailsResultViewModel> Results { get; set; } = [];
}

public class RaceSetDetailsResultViewModel
{
    public Guid CompetitorId { get; set; }
    public string SailNumber { get; set; }
    public string Name { get; set; }
    public string CompetitorUrlName { get; set; }
    public int? Place { get; set; }
    public string Code { get; set; }

    // The boat sailed a higher heat too, so this finish isn't scored (HMS: UP).
    public bool MovedUp { get; set; }

    // No result entered in any heat: scored DNC in the lowest heat.
    public bool NotRecorded { get; set; }

    // The boat's points for the race, on the heat it was scored in.
    public decimal? Points { get; set; }
}
