using System;
using System.Collections.Generic;
using System.Linq;

namespace SailScores.Core.Scoring.RaceSets;

// One boat's score in one race, as the SHRS tie-break reads it. Race: the race's place in the
// event, from the first. Heat: the heat (or finals fleet) the boat was scored in, null when it
// has none (no result). Discarded: excluded from the boat's series score.
public sealed record ShrsRaceScore(int Race, string Heat, decimal? Score, bool Discarded);

// SHRS 5.7: breaking ties between boats with the same event score (docs/ScoringSystems/
// Shrs2026.md).
//   Single heat events: RRS A8.1 (discards left out), then A8.2.
//   Multiple heat events: A8.1 and A8.2 over only the races in which all the tied boats sailed in
//   the same heat, with excluded scores used. The best placed boats are found first, then the
//   rule is applied again to the boats left (5.7 ii 3, decision 3). Boats that never sailed in
//   the same heat: A8.1 and A8.2 unmodified.
// A tie that remains stands.
public static class ShrsTies
{
    // tied: boats with the same event score. records: each boat's race scores. Returns the boats
    // in groups, best first; the boats in a group are still tied.
    public static IReadOnlyList<IReadOnlyList<Guid>> Order(
        IReadOnlyList<Guid> tied,
        IReadOnlyDictionary<Guid, IReadOnlyList<ShrsRaceScore>> records,
        bool multipleHeats)
    {
        var boats = (tied ?? []).Distinct().ToList();
        if (boats.Count <= 1)
        {
            return boats.Count == 0 ? [] : [boats];
        }

        var sameHeat = multipleHeats ? SameHeatRaces(boats, records) : [];
        Comparison<Guid> compare = sameHeat.Count > 0
            ? (x, y) => Compare(Scores(records, x, sameHeat), Scores(records, y, sameHeat), useDiscarded: true)
            : (x, y) => Compare(Scores(records, x, null), Scores(records, y, null), useDiscarded: false);

        var sorted = boats.OrderBy(b => b, Comparer<Guid>.Create(compare)).ToList();
        var best = sorted.TakeWhile(b => compare(b, sorted[0]) == 0).ToList();
        if (best.Count == boats.Count)
        {
            return [boats];
        }
        var rest = sorted.Skip(best.Count).ToList();
        return [.. Order(best, records, multipleHeats), .. Order(rest, records, multipleHeats)];
    }

    // Races in which every tied boat has a score in the same heat.
    public static IReadOnlyCollection<int> SameHeatRaces(
        IReadOnlyCollection<Guid> boats,
        IReadOnlyDictionary<Guid, IReadOnlyList<ShrsRaceScore>> records)
    {
        HashSet<int> races = null;
        var heatOf = new Dictionary<int, string>();
        foreach (var boat in boats)
        {
            var mine = (records?.GetValueOrDefault(boat) ?? [])
                .Where(r => r != null && !String.IsNullOrWhiteSpace(r.Heat))
                .GroupBy(r => r.Race)
                .ToDictionary(g => g.Key, g => g.First().Heat);
            races = races == null
                ? mine.Keys.ToHashSet()
                : races.Where(r => mine.TryGetValue(r, out var heat)
                    && String.Equals(heat, heatOf[r], StringComparison.OrdinalIgnoreCase)).ToHashSet();
            foreach (var (race, heat) in mine)
            {
                heatOf.TryAdd(race, heat);
            }
        }
        return races ?? [];
    }

    private static IReadOnlyList<ShrsRaceScore> Scores(
        IReadOnlyDictionary<Guid, IReadOnlyList<ShrsRaceScore>> records, Guid boat, IReadOnlyCollection<int> races) =>
        (records?.GetValueOrDefault(boat) ?? [])
            .Where(r => r != null && (races == null || races.Contains(r.Race)))
            .ToList();

    // A8.1: scores best first, the first difference decides (discards left out unless
    // useDiscarded); then A8.2: the last race, then the one before, discards included.
    private static int Compare(IReadOnlyList<ShrsRaceScore> x, IReadOnlyList<ShrsRaceScore> y, bool useDiscarded)
    {
        int bestFirst = CompareBestFirst(BestFirst(x, useDiscarded), BestFirst(y, useDiscarded));
        return bestFirst != 0 ? bestFirst : CompareLastRaceFirst(x, y);
    }

    // A8.1: the first difference, a missing score losing.
    private static int CompareBestFirst(List<decimal> xBest, List<decimal> yBest)
    {
        for (int i = 0; i < Math.Max(xBest.Count, yBest.Count); i++)
        {
            decimal xs = i < xBest.Count ? xBest[i] : decimal.MaxValue;
            decimal ys = i < yBest.Count ? yBest[i] : decimal.MaxValue;
            if (xs != ys)
            {
                return xs < ys ? -1 : 1;
            }
        }
        return 0;
    }

    // A8.2: the last race, then the one before, a missing score losing.
    private static int CompareLastRaceFirst(IReadOnlyList<ShrsRaceScore> x, IReadOnlyList<ShrsRaceScore> y)
    {
        var races = x.Select(r => r.Race).Union(y.Select(r => r.Race)).OrderByDescending(r => r);
        foreach (var race in races)
        {
            decimal xs = x.FirstOrDefault(r => r.Race == race)?.Score ?? decimal.MaxValue;
            decimal ys = y.FirstOrDefault(r => r.Race == race)?.Score ?? decimal.MaxValue;
            if (xs != ys)
            {
                return xs < ys ? -1 : 1;
            }
        }
        return 0;
    }

    private static List<decimal> BestFirst(IEnumerable<ShrsRaceScore> scores, bool useDiscarded) =>
        scores.Where(s => useDiscarded || !s.Discarded)
            .Select(s => s.Score ?? decimal.MaxValue)
            .Order()
            .ToList();
}
