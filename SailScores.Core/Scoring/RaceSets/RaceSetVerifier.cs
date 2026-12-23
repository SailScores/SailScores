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

// What RaceSetVerifier.Verify checks besides the results. Limits: the format's, noted when gone
// over. Entries: a confirmed heat division's entries by race, when there is one; results are then
// checked against who was scheduled in each heat. Promotion: the boats moving up from a heat
// (null: HmsPromotion without a tie-break, so a tie split by the promote count is left to decide).
public sealed record RaceSetVerifyOptions(
    RaceSetLimits Limits = null,
    IDictionary<Guid, IList<RaceEntry>> Entries = null,
    Func<Race, PromotionResult> Promotion = null);

// Checks a RaceSet's heat results as the MYA workbook's Verify does (HMS): every boat in the event
// has a result, each boat is in the heats it can be in, and the boats that moved up are the first
// finishers of the heat below (HmsPromotion). Scoring doesn't need any of this; it scores whatever
// is recorded.
public static class RaceSetVerifier
{
    private const int NamesListed = 5;

    // raceSet.Races are its heats with their scores. eventBoatIds are the boats in the event (the
    // series' competitors); boatName gives the name shown for a boat (its sail number).
    public static IReadOnlyList<RaceSetCheck> Verify(
        RaceSet raceSet,
        IEnumerable<Guid> eventBoatIds,
        int promoteCount,
        string heatLabel,
        Func<Guid, string> boatName,
        RaceSetVerifyOptions options = null)
    {
        ArgumentNullException.ThrowIfNull(raceSet);
        options ??= new RaceSetVerifyOptions();
        var heats = (raceSet.Races ?? [])
            .Where(r => r.State != Api.Enumerations.RaceState.Abandoned)
            .OrderBy(r => r.StartRank)
            .ToList();
        if (heats.Count == 0)
        {
            return [];
        }
        var heatScoring = raceSet.Settings?.HeatScoring ?? RaceSetSettings.DefaultHeatScoring(raceSet.Number);
        var checks = new Checks(heats, promoteCount, heatLabel, boatName);

        if (heatScoring == HeatScoring.Separately)
        {
            checks.OneHeatEach();
        }
        else
        {
            checks.HeatsNextToEachOther();
            checks.MovedUp(options.Promotion ?? (heat => HmsPromotion.MovingUp(heat.Scores, promoteCount)));
        }
        if (options.Limits != null)
        {
            checks.WithinLimits(options.Limits, eventBoatIds);
        }
        var withdrawn = checks.AgainstDivision(options.Entries, heatScoring);
        checks.EveryBoatHasAResult(eventBoatIds, withdrawn);
        return checks.Results();
    }

    // The checks of one RaceSet. Problems come before notes, each in the order found.
    private sealed class Checks
    {
        private readonly List<Race> _heats;
        private readonly int _promoteCount;
        private readonly string _heatLabel;
        private readonly Func<Guid, string> _boatName;
        // The boats with a result in each heat, and the heats each boat has a result in.
        private readonly List<HashSet<Guid>> _boatsIn;
        private readonly Dictionary<Guid, List<int>> _heatsByBoat;
        private readonly List<RaceSetCheck> _problems = [];
        private readonly List<RaceSetCheck> _notes = [];
        // Scheduled boats already reported with no result, so the event-wide check skips them.
        private readonly HashSet<Guid> _reportedMissing = [];

        public Checks(List<Race> heats, int promoteCount, string heatLabel, Func<Guid, string> boatName)
        {
            _heats = heats;
            _promoteCount = promoteCount;
            _heatLabel = heatLabel;
            _boatName = boatName;
            _boatsIn = heats.Select(h => (h.Scores ?? []).Select(s => s.CompetitorId).ToHashSet()).ToList();
            _heatsByBoat = _boatsIn
                .SelectMany((boats, index) => boats.Select(boat => (boat, index)))
                .GroupBy(x => x.boat, x => x.index)
                .ToDictionary(g => g.Key, g => g.OrderBy(i => i).ToList());
        }

        public IReadOnlyList<RaceSetCheck> Results() => _problems.Concat(_notes).ToList();

        private string HeatWord => _heatLabel.ToLowerInvariant();

        private string Heat(int index) => $"{_heatLabel} {_heats[index].StartName}";

        private string Names(IEnumerable<Guid> ids) =>
            List(ids.Select(_boatName).OrderBy(n => n, StringComparer.CurrentCulture));

        private void Problem(string message) => _problems.Add(new(true, message));

        private void Note(string message) => _notes.Add(new(false, message));

        // Heats scored separately: each boat sails one heat.
        public void OneHeatEach()
        {
            foreach (var (boat, indexes) in _heatsByBoat.Where(kv => kv.Value.Count > 1))
            {
                Problem($"{_boatName(boat)} has results in {List(indexes.Select(Heat))}. "
                    + $"In this race each boat sails one {HeatWord}.");
            }
        }

        // A boat moves up one heat at a time, so its heats are next to each other.
        public void HeatsNextToEachOther()
        {
            foreach (var (boat, indexes) in _heatsByBoat)
            {
                var skipped = Enumerable.Range(indexes[0], indexes[^1] - indexes[0] + 1).Except(indexes).ToList();
                if (skipped.Count > 0)
                {
                    Problem($"{_boatName(boat)} has results in {List(indexes.Select(Heat))} "
                        + $"but not {List(skipped.Select(Heat))}.");
                }
            }
        }

        // The boats that moved up from each heat: its first finishers (HmsPromotion).
        public void MovedUp(Func<Race, PromotionResult> promotion)
        {
            for (int lower = 1; lower < _heats.Count; lower++)
            {
                if (_boatsIn[lower].Count > 0)
                {
                    MovedUpFrom(lower, promotion(_heats[lower]));
                }
            }
        }

        private void MovedUpFrom(int lower, PromotionResult promoted)
        {
            var tied = promoted.Tied.ToHashSet();
            var from = Heat(lower);
            var to = Heat(lower - 1);
            if (_boatsIn[lower - 1].Count == 0)
            {
                // The heat above is still to sail: a tie the tie-break can't break needs a
                // decision before it starts.
                if (tied.Count > 0)
                {
                    Note(TiedText(promoted, Names(tied), from, to)
                        + $" The race officer decides which (a coin toss, HMS 1.5(a)) before {to} starts.");
                }
                return;
            }
            var movedUp = _boatsIn[lower].Where(_boatsIn[lower - 1].Contains).ToHashSet();
            var first = promoted.MovingUp.ToHashSet();
            var extra = movedUp.Except(first).Except(tied).ToList();
            var stayed = first.Except(movedUp).ToList();
            if (extra.Count > 0)
            {
                Note($"{Names(extra)} moved up from {from} to {to} without finishing in its first {_promoteCount}.");
            }
            if (stayed.Count > 0)
            {
                Note($"{Names(stayed)} finished in the first {_promoteCount} of {from} "
                    + $"but {Has(stayed.Count)} no result in {to}.");
            }
            int tiedUp = tied.Count(movedUp.Contains);
            if (tied.Count > 0 && tiedUp != promoted.TiedPlaces)
            {
                Note(TiedText(promoted, Names(tied), from, to)
                    + $" {promoted.TiedPlaces} of them should sail in {to}; "
                    + $"{(tiedUp == 0 ? "none" : tiedUp.ToString())} {Has(tiedUp)} a result in it.");
            }
        }

        public void WithinLimits(RaceSetLimits limits, IEnumerable<Guid> eventBoatIds)
        {
            if (_heats.Count > limits.MaxHeats)
            {
                Note($"This race has {_heats.Count} {HeatWord}s; the rules allow {limits.MaxHeats}.");
            }
            for (int i = 0; i < _heats.Count; i++)
            {
                if (_boatsIn[i].Count > limits.MaxBoatsPerHeat)
                {
                    Note($"{Heat(i)} has {_boatsIn[i].Count} boats; the rules allow {limits.MaxBoatsPerHeat} a {HeatWord}.");
                }
            }
            var eventBoats = (eventBoatIds ?? []).Distinct().Count();
            if (eventBoats > limits.MaxBoats)
            {
                Note($"The event has {eventBoats} boats; the rules allow {limits.MaxBoats}.");
            }
        }

        // Against the division: scheduled boats need a result in their heat, withdrawn boats a
        // WDN, and a boat in a heat should be scheduled in it or have moved up from the one below.
        // A boat that sailed another heat instead of its own is one finding: a note when heats are
        // scored separately (Race 1, where it changes little), otherwise a problem. Returns the
        // withdrawn boats.
        public HashSet<Guid> AgainstDivision(IDictionary<Guid, IList<RaceEntry>> entries, HeatScoring heatScoring)
        {
            var withdrawn = new HashSet<Guid>();
            if (entries == null || !_heats.Any(h => entries.ContainsKey(h.Id)))
            {
                return withdrawn;
            }
            var scheduled = _heats.Select(h => (entries.TryGetValue(h.Id, out var list) ? list : [])
                    .Where(e => e.Reason != Api.Enumerations.RaceEntryReason.Withdrawn)
                    .Select(e => e.CompetitorId)
                    .ToHashSet())
                .ToList();
            foreach (var heatEntries in _heats.Select(h => entries.TryGetValue(h.Id, out var list) ? list : []))
            {
                withdrawn.UnionWith(heatEntries
                    .Where(e => e.Reason == Api.Enumerations.RaceEntryReason.Withdrawn)
                    .Select(e => e.CompetitorId));
            }
            var otherHeat = OtherHeat(scheduled);
            for (int i = 0; i < _heats.Count; i++)
            {
                if (_boatsIn[i].Count > 0)
                {
                    AgainstHeatEntries(i, scheduled[i], heatScoring, withdrawn, otherHeat);
                }
            }
            return withdrawn;
        }

        // Boats scheduled in a heat that has results, with no result in it but results in other
        // heats, and the heat they were scheduled in.
        private Dictionary<Guid, int> OtherHeat(List<HashSet<Guid>> scheduled)
        {
            var otherHeat = new Dictionary<Guid, int>();
            for (int i = 0; i < _heats.Count; i++)
            {
                if (_boatsIn[i].Count == 0)
                {
                    continue;
                }
                foreach (var boat in scheduled[i].Where(b => !_boatsIn[i].Contains(b) && _heatsByBoat.ContainsKey(b)))
                {
                    otherHeat.TryAdd(boat, i);
                }
            }
            return otherHeat;
        }

        private void AgainstHeatEntries(int i, HashSet<Guid> scheduled, HeatScoring heatScoring,
            HashSet<Guid> withdrawn, Dictionary<Guid, int> otherHeat)
        {
            foreach (var boat in otherHeat.Where(kv => kv.Value == i).Select(kv => kv.Key)
                .OrderBy(_boatName, StringComparer.CurrentCulture))
            {
                var message = $"{_boatName(boat)} sailed in {List(_heatsByBoat[boat].Select(Heat))} "
                    + $"instead of {Heat(i)} as scheduled.";
                if (heatScoring == HeatScoring.Separately)
                {
                    Note(message);
                }
                else
                {
                    Problem(message);
                }
            }
            var absent = scheduled.Where(b => !_boatsIn[i].Contains(b) && !otherHeat.ContainsKey(b)).ToList();
            if (absent.Count > 0)
            {
                // A scheduled boat with a result in another heat is reported above, so these
                // have none in this race.
                Problem($"{Names(absent)} {Is(absent.Count)} scheduled in {Heat(i)} "
                    + $"but {Has(absent.Count)} no result in this race.");
                _reportedMissing.UnionWith(absent);
            }
            var movedUpFromBelow = heatScoring == HeatScoring.RunOn && i + 1 < _heats.Count
                ? _boatsIn[i + 1]
                : [];
            var unexpected = _boatsIn[i]
                .Where(b => !scheduled.Contains(b) && !movedUpFromBelow.Contains(b) && !withdrawn.Contains(b)
                    && !otherHeat.ContainsKey(b))
                .ToList();
            if (unexpected.Count > 0)
            {
                Note($"{Names(unexpected)} {(unexpected.Count == 1 ? "isn't" : "aren't")} scheduled "
                    + $"in {Heat(i)} and didn't move up from the {HeatWord} below.");
            }
        }

        // Once every heat has results: every boat in the event has one, withdrawn boats as WDN.
        // Until then, the heats still waiting.
        public void EveryBoatHasAResult(IEnumerable<Guid> eventBoatIds, HashSet<Guid> withdrawn)
        {
            var waiting = Enumerable.Range(0, _heats.Count).Where(i => _boatsIn[i].Count == 0).ToList();
            if (waiting.Count > 0)
            {
                if (waiting.Count < _heats.Count)
                {
                    Note($"{List(waiting.Select(Heat))} {Has(waiting.Count)} no results yet.");
                }
                return;
            }
            var withdrawnMissing = withdrawn.Where(b => !_heatsByBoat.ContainsKey(b)).ToList();
            if (withdrawnMissing.Count > 0)
            {
                Problem($"{Names(withdrawnMissing)} {Is(withdrawnMissing.Count)} withdrawn: "
                    + $"enter {(withdrawnMissing.Count == 1 ? "it" : "them")} as WDN in {Heat(_heats.Count - 1)}.");
            }
            var missing = (eventBoatIds ?? []).Distinct()
                .Where(b => !_heatsByBoat.ContainsKey(b) && !withdrawn.Contains(b) && !_reportedMissing.Contains(b))
                .ToList();
            if (missing.Count > 0)
            {
                // Scored DNC, with no heat shown: the boat didn't sail one.
                Problem($"{Names(missing)} {Has(missing.Count)} no result in this race.");
            }
        }

        private static string Has(int count) => count == 1 ? "has" : "have";

        private static string Is(int count) => count == 1 ? "is" : "are";

        // "A and B are tied for the last place moving up from Heat B to Heat A, and the tie-break
        // doesn't separate them."
        private static string TiedText(PromotionResult promoted, string names, string from, string to) =>
            $"{names} are tied for the last {(promoted.TiedPlaces == 1 ? "place" : $"{promoted.TiedPlaces} places")} "
            + $"moving up from {from} to {to}, and the tie-break doesn't separate them.";
    }

    // "a, b and c", or "a, b, c, d, e and 3 more". Shared with ShrsVerifier.
    internal static string List(IEnumerable<string> names)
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
