using System;
using System.Collections.Generic;
using System.Linq;
using SailScores.Api.Enumerations;
using SailScores.Core.Model;

namespace SailScores.Core.Scoring.RaceSets;

// Checks an SHRS event's RaceSets for the Races and heats page (docs/ScoringSystems/Shrs2026.md).
// Qualifying races get RaceSetVerifier's checks for heats scored separately (a boat in two heats,
// a scheduled boat without a result, a boat with no result) and SHRS's: heats within one boat of
// each other (2.3), and an incomplete race that won't count once finals have results. Finals
// races are checked by fleet: a boat in two fleets, in another fleet than before, or scheduled in
// its fleet without a result, and fleet sizes in order (4.1). Scoring doesn't need any of this.
public static class ShrsVerifier
{
    // raceSets: the series' RaceSets with their heats and scores. eventBoatIds: the boats in the
    // event. Returns the findings for each RaceSet by Id, problems first.
    public static IReadOnlyDictionary<Guid, IReadOnlyList<RaceSetCheck>> Verify(
        IReadOnlyList<RaceSet> raceSets,
        IEnumerable<Guid> eventBoatIds,
        string heatLabel,
        Func<Guid, string> boatName,
        RaceSetLimits limits = null,
        IDictionary<Guid, IList<RaceEntry>> entries = null)
    {
        var all = (raceSets ?? []).Where(rs => rs != null).OrderBy(rs => rs.Number).ToList();
        var context = new Context((eventBoatIds ?? []).Distinct().ToList(), heatLabel, boatName, limits, entries);

        var finals = all.Where(ShrsEvent.IsFinal).ToList();
        bool finalsStarted = finals.Any(rs => (rs.Races ?? []).Any(h => Counts(h) && h.Scores?.Count > 0));
        var result = new Dictionary<Guid, IReadOnlyList<RaceSetCheck>>();

        foreach (var raceSet in all.Where(rs => !ShrsEvent.IsFinal(rs)))
        {
            result[raceSet.Id] = QualifyingChecks(raceSet, finalsStarted, context);
        }

        // A boat's fleet in each finals RaceSet before this one, for "another fleet than before".
        var fleetBefore = new Dictionary<Guid, (string Fleet, string Race)>();
        for (int f = 0; f < finals.Count; f++)
        {
            result[finals[f].Id] = FinalsChecks(finals[f], $"Final {f + 1}", fleetBefore, context);
        }

        if (FleetSizesCheck(finals) is { } fleetSizes)
        {
            var first = finals[0].Id;
            result[first] = result[first].Append(fleetSizes).ToList();
        }

        return result;
    }

    private sealed record Context(
        IReadOnlyList<Guid> EventBoats,
        string HeatLabel,
        Func<Guid, string> BoatName,
        RaceSetLimits Limits,
        IDictionary<Guid, IList<RaceEntry>> Entries)
    {
        public string HeatWord => HeatLabel.ToLowerInvariant();

        public string Names(IEnumerable<Guid> ids) =>
            RaceSetVerifier.List(ids.Select(BoatName).OrderBy(n => n, StringComparer.CurrentCulture));
    }

    // RaceSetVerifier's checks for heats scored separately, then heat sizes (2.3) and whether an
    // incomplete race still counts.
    private static List<RaceSetCheck> QualifyingChecks(RaceSet raceSet, bool finalsStarted, Context context)
    {
        var checks = RaceSetVerifier.Verify(
                WithHeatsSeparately(raceSet), context.EventBoats, 0, context.HeatLabel, context.BoatName,
                new RaceSetVerifyOptions(context.Limits, context.Entries))
            .ToList();
        var heats = (raceSet.Races ?? []).Where(h => h.State != RaceState.Abandoned).ToList();
        var complete = heats.Count > 0 && heats.All(h => Counts(h) && h.Scores?.Count > 0);
        if (complete && heats.Count > 1)
        {
            var sizes = heats.OrderBy(h => h.StartRank).Select(h => h.Scores.Select(s => s.CompetitorId).Distinct().Count()).ToList();
            if (sizes.Max() - sizes.Min() > 1)
            {
                checks.Add(new(false, $"The {context.HeatWord}s have {RaceSetVerifier.List(sizes.Select(n => n.ToString()))} boats. "
                    + $"SHRS {context.HeatWord}s are within one boat of each other (2.3)."));
            }
        }
        var incomplete = (raceSet.Races ?? []).Any(h => !Counts(h) || !(h.Scores?.Count > 0));
        if (finalsStarted && incomplete)
        {
            checks.Add(new(false, "This race isn't complete and the finals have results, so it doesn't count: "
                + "the Qualifying Series ends with the last race every heat completed."));
        }
        return checks.OrderByDescending(c => c.IsProblem).ToList();
    }

    // One finals race: each boat in one fleet, the same fleet as before, scheduled boats with a
    // result, and fleet limits. Records each boat's fleet in fleetBefore for the next race.
    private static List<RaceSetCheck> FinalsChecks(RaceSet raceSet, string title,
        Dictionary<Guid, (string Fleet, string Race)> fleetBefore, Context context)
    {
        var problems = new List<RaceSetCheck>();
        var notes = new List<RaceSetCheck>();
        var heats = (raceSet.Races ?? [])
            .Where(h => h.State != RaceState.Abandoned)
            .OrderBy(h => h.StartRank)
            .ToList();
        var boatsIn = heats.Select(h => (h.Scores ?? []).Select(s => s.CompetitorId).ToHashSet()).ToList();
        var fleetsByBoat = boatsIn
            .SelectMany((boats, i) => boats.Select(b => (Boat: b, Index: i)))
            .GroupBy(x => x.Boat, x => x.Index)
            .ToDictionary(g => g.Key, g => g.ToList());
        var fleetOf = fleetsByBoat
            .Where(kv => kv.Value.Count == 1)
            .ToDictionary(kv => kv.Key, kv => heats[kv.Value[0]].StartName);

        foreach (var (boat, indexes) in fleetsByBoat.Where(kv => kv.Value.Count > 1))
        {
            problems.Add(new(true, $"{context.BoatName(boat)} has results in "
                + $"{RaceSetVerifier.List(indexes.Select(i => heats[i].StartName))}. Each boat sails in one finals fleet."));
        }
        if (MovedFleetCheck(fleetOf, fleetBefore, context) is { } moved)
        {
            problems.Add(moved);
        }
        for (int i = 0; i < heats.Count; i++)
        {
            if (boatsIn[i].Count > 0)
            {
                FinalsHeatChecks(heats[i], boatsIn[i], context, problems, notes);
            }
        }

        var waiting = heats.Where((h, i) => boatsIn[i].Count == 0).Select(h => h.StartName).ToList();
        if (waiting.Count > 0 && waiting.Count < heats.Count)
        {
            notes.Add(new(false, $"{RaceSetVerifier.List(waiting)} {(waiting.Count == 1 ? "has" : "have")} no results yet."));
        }

        foreach (var (boat, fleet) in fleetOf)
        {
            fleetBefore[boat] = (fleet, title);
        }
        return problems.Concat(notes).ToList();
    }

    // Boats in another finals fleet than in an earlier finals race; null when none.
    private static RaceSetCheck MovedFleetCheck(Dictionary<Guid, string> fleetOf,
        Dictionary<Guid, (string Fleet, string Race)> fleetBefore, Context context)
    {
        var moved = new List<string>();
        foreach (var (boat, fleet) in fleetOf)
        {
            if (fleetBefore.TryGetValue(boat, out var before)
                && !String.Equals(before.Fleet, fleet, StringComparison.OrdinalIgnoreCase))
            {
                moved.Add($"{context.BoatName(boat)} sailed in {before.Fleet} in {before.Race} but in {fleet} here");
            }
        }
        return moved.Count > 0
            ? new RaceSetCheck(true, RaceSetVerifier.List(moved) + ". A boat stays in its finals fleet.")
            : null;
    }

    // One finals fleet with results: its scheduled boats have one, and it's within the limits.
    private static void FinalsHeatChecks(Race heat, HashSet<Guid> boatsIn, Context context,
        List<RaceSetCheck> problems, List<RaceSetCheck> notes)
    {
        var scheduled = context.Entries != null && context.Entries.TryGetValue(heat.Id, out var list)
            ? list.Where(e => e.Reason != RaceEntryReason.Withdrawn).Select(e => e.CompetitorId).ToList()
            : [];
        var absent = scheduled.Where(b => !boatsIn.Contains(b)).Distinct().ToList();
        if (absent.Count > 0)
        {
            problems.Add(new(true, $"{context.Names(absent)} {(absent.Count == 1 ? "is" : "are")} in {heat.StartName} "
                + $"but {(absent.Count == 1 ? "has" : "have")} no result in it. Enter DNC for a boat that didn't start."));
        }
        if (context.Limits != null && boatsIn.Count > context.Limits.MaxBoatsPerHeat)
        {
            notes.Add(new(false, $"{heat.StartName} has {boatsIn.Count} boats; the rules allow "
                + $"{context.Limits.MaxBoatsPerHeat} a {context.HeatWord}."));
        }
    }

    // Fleet sizes (4.1): each no larger than the one above. Null when they're in order.
    private static RaceSetCheck FleetSizesCheck(List<RaceSet> finals)
    {
        var fleetOf = new Dictionary<Guid, (string Name, int Rank)>();
        foreach (var heat in finals.SelectMany(rs => rs.Races ?? []).Where(h => h.State != RaceState.Abandoned))
        {
            foreach (var score in heat.Scores ?? [])
            {
                fleetOf.TryAdd(score.CompetitorId, (heat.StartName, heat.StartRank ?? int.MaxValue));
            }
        }
        var sizes = fleetOf.Values
            .GroupBy(v => v.Name, StringComparer.OrdinalIgnoreCase)
            .Select(g => (Name: g.Key, Rank: g.Min(v => v.Rank), Count: g.Count()))
            .OrderBy(x => x.Rank)
            .ToList();
        if (!sizes.Zip(sizes.Skip(1)).Any(p => p.Second.Count > p.First.Count))
        {
            return null;
        }
        return new RaceSetCheck(false, $"The fleets have {RaceSetVerifier.List(sizes.Select(s => $"{s.Count} in {s.Name}"))}. "
            + "Each finals fleet is no larger than the one above it (4.1).");
    }

    private static bool Counts(Race heat) =>
        (heat.State ?? RaceState.Raced) is RaceState.Raced or RaceState.Preliminary;

    // Every SHRS race's heats are scored separately, whatever the RaceSet stores.
    private static RaceSet WithHeatsSeparately(RaceSet raceSet) => new()
    {
        Id = raceSet.Id,
        ClubId = raceSet.ClubId,
        SeriesId = raceSet.SeriesId,
        Number = raceSet.Number,
        Name = raceSet.Name,
        Races = raceSet.Races,
        Settings = new RaceSetSettings { HeatScoring = HeatScoring.Separately, Stage = raceSet.Settings?.Stage }
    };
}
