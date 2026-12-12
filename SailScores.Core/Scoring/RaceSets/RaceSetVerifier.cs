using System;
using System.Collections.Generic;
using System.Linq;
using SailScores.Core.Model;

namespace SailScores.Core.Scoring.RaceSets;

// One finding of RaceSetVerifier: a problem to fix, or something to look at.
public sealed record RaceSetCheck(bool IsProblem, string Message);

// A format's limits (HMS 1.1: 5 heats, 24 boats a heat, 84 boats in the event). The rules limit how
// an event is run, so going over them is noted, not refused.
public sealed record RaceSetLimits(int MaxHeats, int MaxBoatsPerHeat, int MaxBoats);

// Checks a RaceSet's heat results as the MYA workbook's Verify does (HMS): every boat in the event
// has a result, each boat is in the heats it can be in, and the boats that moved up are the first
// finishers of the heat below (HmsPromotion). Scoring doesn't need any of this; it scores whatever
// is recorded.
public static class RaceSetVerifier
{
    private const int NamesListed = 5;

    // raceSet.Races are its heats with their scores. eventBoatIds are the boats in the event (the
    // series' competitors); boatName gives the name shown for a boat (its sail number). entries:
    // a confirmed heat division's entries by race, when there is one; results are then checked
    // against who was scheduled in each heat. promotion: the boats moving up from a heat (null:
    // HmsPromotion without a tie-break, so a tie split by the promote count is left to decide).
    public static IReadOnlyList<RaceSetCheck> Verify(
        RaceSet raceSet,
        IEnumerable<Guid> eventBoatIds,
        int promoteCount,
        string heatLabel,
        Func<Guid, string> boatName,
        RaceSetLimits limits = null,
        IDictionary<Guid, IList<RaceEntry>> entries = null,
        Func<Race, PromotionResult> promotion = null)
    {
        promotion ??= heat => HmsPromotion.MovingUp(heat.Scores, promoteCount);
        ArgumentNullException.ThrowIfNull(raceSet);
        var heats = (raceSet.Races ?? [])
            .Where(r => r.State != Api.Enumerations.RaceState.Abandoned)
            .OrderBy(r => r.StartRank)
            .ToList();
        if (heats.Count == 0)
        {
            return [];
        }
        var heatScoring = raceSet.Settings?.HeatScoring ?? RaceSetSettings.DefaultHeatScoring(raceSet.Number);
        var boatsIn = heats.Select(h => (h.Scores ?? []).Select(s => s.CompetitorId).ToHashSet()).ToList();
        string Heat(int index) => $"{heatLabel} {heats[index].StartName}";
        string Names(IEnumerable<Guid> ids) => List(ids.Select(boatName).OrderBy(n => n, StringComparer.CurrentCulture));

        var problems = new List<RaceSetCheck>();
        var notes = new List<RaceSetCheck>();

        // Heats each boat has a result in.
        var heatsByBoat = boatsIn
            .SelectMany((boats, index) => boats.Select(boat => (boat, index)))
            .GroupBy(x => x.boat, x => x.index)
            .ToDictionary(g => g.Key, g => g.OrderBy(i => i).ToList());

        if (heatScoring == HeatScoring.Separately)
        {
            foreach (var (boat, indexes) in heatsByBoat.Where(kv => kv.Value.Count > 1))
            {
                problems.Add(new(true, $"{boatName(boat)} has results in {List(indexes.Select(Heat))}. "
                    + $"In this race each boat sails one {heatLabel.ToLowerInvariant()}."));
            }
        }
        else
        {
            // A boat moves up one heat at a time, so its heats are next to each other.
            foreach (var (boat, indexes) in heatsByBoat)
            {
                var skipped = Enumerable.Range(indexes[0], indexes[^1] - indexes[0] + 1).Except(indexes).ToList();
                if (skipped.Count > 0)
                {
                    problems.Add(new(true, $"{boatName(boat)} has results in {List(indexes.Select(Heat))} "
                        + $"but not {List(skipped.Select(Heat))}."));
                }
            }

            // The boats that moved up from each heat: its first finishers (HmsPromotion).
            for (int lower = 1; lower < heats.Count; lower++)
            {
                if (boatsIn[lower].Count == 0)
                {
                    continue;
                }
                var promoted = promotion(heats[lower]);
                var tied = promoted.Tied.ToHashSet();
                if (boatsIn[lower - 1].Count == 0)
                {
                    // The heat above is still to sail: a tie the tie-break can't break needs a
                    // decision before it starts.
                    if (tied.Count > 0)
                    {
                        notes.Add(new(false, TiedText(promoted, Names(tied), Heat(lower), Heat(lower - 1))
                            + " The race officer decides which (a coin toss, HMS 1.5(a)) before "
                            + $"{Heat(lower - 1)} starts."));
                    }
                    continue;
                }
                var movedUp = boatsIn[lower].Where(boatsIn[lower - 1].Contains).ToHashSet();
                var first = promoted.MovingUp.ToHashSet();
                var extra = movedUp.Except(first).Except(tied).ToList();
                var stayed = first.Except(movedUp).ToList();
                if (extra.Count > 0)
                {
                    notes.Add(new(false, $"{Names(extra)} moved up from {Heat(lower)} to {Heat(lower - 1)} "
                        + $"without finishing in its first {promoteCount}."));
                }
                if (stayed.Count > 0)
                {
                    notes.Add(new(false, $"{Names(stayed)} finished in the first {promoteCount} of {Heat(lower)} "
                        + $"but {(stayed.Count == 1 ? "has" : "have")} no result in {Heat(lower - 1)}."));
                }
                if (tied.Count > 0)
                {
                    int tiedUp = tied.Count(movedUp.Contains);
                    if (tiedUp != promoted.TiedPlaces)
                    {
                        notes.Add(new(false, TiedText(promoted, Names(tied), Heat(lower), Heat(lower - 1))
                            + $" {promoted.TiedPlaces} of them should sail in {Heat(lower - 1)}; "
                            + $"{(tiedUp == 0 ? "none" : tiedUp.ToString())} {(tiedUp == 1 ? "has" : "have")} a result in it."));
                    }
                }
            }
        }

        if (limits != null)
        {
            var heatWord = heatLabel.ToLowerInvariant();
            if (heats.Count > limits.MaxHeats)
            {
                notes.Add(new(false, $"This race has {heats.Count} {heatWord}s; the rules allow {limits.MaxHeats}."));
            }
            for (int i = 0; i < heats.Count; i++)
            {
                if (boatsIn[i].Count > limits.MaxBoatsPerHeat)
                {
                    notes.Add(new(false, $"{Heat(i)} has {boatsIn[i].Count} boats; the rules allow {limits.MaxBoatsPerHeat} a {heatWord}."));
                }
            }
            var eventBoats = (eventBoatIds ?? []).Distinct().Count();
            if (eventBoats > limits.MaxBoats)
            {
                notes.Add(new(false, $"The event has {eventBoats} boats; the rules allow {limits.MaxBoats}."));
            }
        }

        // Against the division: scheduled boats need a result in their heat, withdrawn boats a
        // WDN, and a boat in a heat should be scheduled in it or have moved up from the one below.
        var withdrawn = new HashSet<Guid>();
        if (entries != null && heats.Any(h => entries.ContainsKey(h.Id)))
        {
            for (int i = 0; i < heats.Count; i++)
            {
                var heatEntries = entries.TryGetValue(heats[i].Id, out var list) ? list : [];
                withdrawn.UnionWith(heatEntries
                    .Where(e => e.Reason == Api.Enumerations.RaceEntryReason.Withdrawn)
                    .Select(e => e.CompetitorId));
                if (boatsIn[i].Count == 0)
                {
                    continue;
                }
                var scheduled = heatEntries
                    .Where(e => e.Reason != Api.Enumerations.RaceEntryReason.Withdrawn)
                    .Select(e => e.CompetitorId)
                    .ToHashSet();
                var absent = scheduled.Where(b => !boatsIn[i].Contains(b)).ToList();
                if (absent.Count > 0)
                {
                    problems.Add(new(true, $"{Names(absent)} {(absent.Count == 1 ? "is" : "are")} scheduled in "
                        + $"{Heat(i)} but {(absent.Count == 1 ? "has" : "have")} no result in it."));
                }
                var movedUpFromBelow = heatScoring == HeatScoring.RunOn && i + 1 < heats.Count
                    ? boatsIn[i + 1]
                    : [];
                var unexpected = boatsIn[i]
                    .Where(b => !scheduled.Contains(b) && !movedUpFromBelow.Contains(b) && !withdrawn.Contains(b))
                    .ToList();
                if (unexpected.Count > 0)
                {
                    notes.Add(new(false, $"{Names(unexpected)} {(unexpected.Count == 1 ? "isn't" : "aren't")} scheduled "
                        + $"in {Heat(i)} and didn't move up from the {heatLabel.ToLowerInvariant()} below."));
                }
            }
        }

        var waiting = Enumerable.Range(0, heats.Count).Where(i => boatsIn[i].Count == 0).ToList();
        if (waiting.Count > 0)
        {
            if (waiting.Count < heats.Count)
            {
                notes.Add(new(false, $"{List(waiting.Select(Heat))} {(waiting.Count == 1 ? "has" : "have")} no results yet."));
            }
        }
        else
        {
            var withdrawnMissing = withdrawn.Where(b => !heatsByBoat.ContainsKey(b)).ToList();
            if (withdrawnMissing.Count > 0)
            {
                problems.Add(new(true, $"{Names(withdrawnMissing)} {(withdrawnMissing.Count == 1 ? "is" : "are")} "
                    + $"withdrawn: enter {(withdrawnMissing.Count == 1 ? "it" : "them")} as WDN in {Heat(heats.Count - 1)}."));
            }
            var missing = (eventBoatIds ?? []).Distinct()
                .Where(b => !heatsByBoat.ContainsKey(b) && !withdrawn.Contains(b))
                .ToList();
            if (missing.Count > 0)
            {
                // Scored DNC, with no heat shown: the boat didn't sail one.
                problems.Add(new(true, $"{Names(missing)} {(missing.Count == 1 ? "has" : "have")} no result in this race."));
            }
        }

        return problems.Concat(notes).ToList();
    }

    // "A and B are tied for the last place moving up from Heat B to Heat A, and the tie-break
    // doesn't separate them."
    private static string TiedText(PromotionResult promoted, string names, string from, string to) =>
        $"{names} are tied for the last {(promoted.TiedPlaces == 1 ? "place" : $"{promoted.TiedPlaces} places")} "
        + $"moving up from {from} to {to}, and the tie-break doesn't separate them.";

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
