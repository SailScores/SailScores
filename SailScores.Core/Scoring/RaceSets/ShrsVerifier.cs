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
    private const int NamesListed = 5;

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
        var eventBoats = (eventBoatIds ?? []).Distinct().ToList();
        string Names(IEnumerable<Guid> ids) => List(ids.Select(boatName).OrderBy(n => n, StringComparer.CurrentCulture));
        var heatWord = heatLabel.ToLowerInvariant();

        var finals = all.Where(ShrsEvent.IsFinal).ToList();
        bool finalsStarted = finals.Any(rs => (rs.Races ?? []).Any(h => Counts(h) && h.Scores?.Count > 0));
        var result = new Dictionary<Guid, IReadOnlyList<RaceSetCheck>>();

        foreach (var raceSet in all.Where(rs => !ShrsEvent.IsFinal(rs)))
        {
            var checks = RaceSetVerifier.Verify(
                    WithHeatsSeparately(raceSet), eventBoats, 0, heatLabel, boatName, limits, entries)
                .ToList();
            var heats = (raceSet.Races ?? []).Where(h => h.State != RaceState.Abandoned).ToList();
            var complete = heats.Count > 0 && heats.All(h => Counts(h) && h.Scores?.Count > 0);
            if (complete && heats.Count > 1)
            {
                var sizes = heats.OrderBy(h => h.StartRank).Select(h => h.Scores.Select(s => s.CompetitorId).Distinct().Count()).ToList();
                if (sizes.Max() - sizes.Min() > 1)
                {
                    checks.Add(new(false, $"The {heatWord}s have {List(sizes.Select(n => n.ToString()))} boats. "
                        + $"SHRS {heatWord}s are within one boat of each other (2.3)."));
                }
            }
            var incomplete = (raceSet.Races ?? []).Any(h => !Counts(h) || !(h.Scores?.Count > 0));
            if (finalsStarted && incomplete)
            {
                checks.Add(new(false, $"This race isn't complete and the finals have results, so it doesn't count: "
                    + "the Qualifying Series ends with the last race every heat completed."));
            }
            result[raceSet.Id] = checks.OrderByDescending(c => c.IsProblem).ToList();
        }

        // A boat's fleet in each finals RaceSet before this one, for "another fleet than before".
        var fleetBefore = new Dictionary<Guid, (string Fleet, string Race)>();
        for (int f = 0; f < finals.Count; f++)
        {
            var raceSet = finals[f];
            var title = $"Final {f + 1}";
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
            foreach (var (boat, indexes) in fleetsByBoat.Where(kv => kv.Value.Count > 1))
            {
                problems.Add(new(true, $"{boatName(boat)} has results in {List(indexes.Select(i => heats[i].StartName))}. "
                    + "Each boat sails in one finals fleet."));
            }

            var moved = new List<string>();
            foreach (var (boat, indexes) in fleetsByBoat.Where(kv => kv.Value.Count == 1))
            {
                var fleet = heats[indexes[0]].StartName;
                if (fleetBefore.TryGetValue(boat, out var before)
                    && !String.Equals(before.Fleet, fleet, StringComparison.OrdinalIgnoreCase))
                {
                    moved.Add($"{boatName(boat)} sailed in {before.Fleet} in {before.Race} but in {fleet} here");
                }
            }
            if (moved.Count > 0)
            {
                problems.Add(new(true, List(moved) + ". A boat stays in its finals fleet."));
            }

            for (int i = 0; i < heats.Count; i++)
            {
                if (boatsIn[i].Count == 0)
                {
                    continue;
                }
                var scheduled = entries != null && entries.TryGetValue(heats[i].Id, out var list)
                    ? list.Where(e => e.Reason != RaceEntryReason.Withdrawn).Select(e => e.CompetitorId).ToList()
                    : [];
                var absent = scheduled.Where(b => !boatsIn[i].Contains(b)).Distinct().ToList();
                if (absent.Count > 0)
                {
                    problems.Add(new(true, $"{Names(absent)} {(absent.Count == 1 ? "is" : "are")} in {heats[i].StartName} "
                        + $"but {(absent.Count == 1 ? "has" : "have")} no result in it. Enter DNC for a boat that didn't start."));
                }
                if (limits != null && boatsIn[i].Count > limits.MaxBoatsPerHeat)
                {
                    notes.Add(new(false, $"{heats[i].StartName} has {boatsIn[i].Count} boats; the rules allow "
                        + $"{limits.MaxBoatsPerHeat} a {heatWord}."));
                }
            }

            var waiting = heats.Where((h, i) => boatsIn[i].Count == 0).Select(h => h.StartName).ToList();
            if (waiting.Count > 0 && waiting.Count < heats.Count)
            {
                notes.Add(new(false, $"{List(waiting)} {(waiting.Count == 1 ? "has" : "have")} no results yet."));
            }

            foreach (var (boat, indexes) in fleetsByBoat.Where(kv => kv.Value.Count == 1))
            {
                fleetBefore[boat] = (heats[indexes[0]].StartName, title);
            }
            result[raceSet.Id] = problems.Concat(notes).ToList();
        }

        // Fleet sizes (4.1): each no larger than the one above. On the first finals RaceSet.
        if (finals.Count > 0)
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
            var outOfOrder = sizes.Zip(sizes.Skip(1)).Where(p => p.Second.Count > p.First.Count).ToList();
            if (outOfOrder.Count > 0)
            {
                var first = finals[0].Id;
                result[first] = result[first]
                    .Append(new RaceSetCheck(false, $"The fleets have {List(sizes.Select(s => $"{s.Count} in {s.Name}"))}. "
                        + "Each finals fleet is no larger than the one above it (4.1)."))
                    .ToList();
            }
        }

        return result;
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

    private static string List(IEnumerable<string> names)
    {
        var all = names.ToList();
        var shown = all.Take(NamesListed).ToList();
        var more = all.Count - shown.Count;
        if (more > 0)
        {
            return $"{String.Join(", ", shown)} and {more} more";
        }
        return shown.Count switch
        {
            0 => "",
            1 => shown[0],
            _ => $"{String.Join(", ", shown.Take(shown.Count - 1))} and {shown[^1]}"
        };
    }
}
