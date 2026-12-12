using System;
using System.Collections.Generic;
using System.Linq;

namespace SailScores.Core.Scoring.RaceSets;

public sealed class ShrsFinalsProposal
{
    // The boats in each finals fleet, Gold first, in qualifying order.
    public IReadOnlyList<IReadOnlyList<Guid>> Fleets { get; init; } = [];

    // Boats still tied after the tie-break whose fleets differ: the race officer decides.
    public IReadOnlyList<IReadOnlyList<Guid>> TiesAcrossFleets { get; init; } = [];

    // Why there is no division, when Fleets is empty.
    public string Problem { get; init; }
}

// The qualifying ranking for the finals division, with boats still tied in groups.
public sealed class ShrsRanking
{
    // Best first.
    public IReadOnlyList<Guid> Boats { get; init; } = [];

    public IReadOnlyDictionary<Guid, decimal> Totals { get; init; } = new Dictionary<Guid, decimal>();

    // Each boat's scores excluded for the ranking (the series' discards, and 4.3's).
    public IReadOnlyDictionary<Guid, IReadOnlySet<int>> Excluded { get; init; } = new Dictionary<Guid, IReadOnlySet<int>>();

    public IReadOnlyList<IReadOnlyList<Guid>> Ties { get; init; } = [];
}

// SHRS Final Series fleets (4.1–4.3; docs/ScoringSystems/Shrs2026.md). Pure.
public static class ShrsFinals
{
    // SHRS 4.1, and Anzam's Event Management note for a fifth.
    public static readonly IReadOnlyList<string> FleetNames = ["Gold", "Silver", "Bronze", "Copper", "Alloy"];

    // The fleet's name by rank (1 = Gold).
    public static string FleetName(int rank) =>
        rank >= 1 && rank <= FleetNames.Count ? FleetNames[rank - 1] : $"Fleet {rank}";

    // SHRS 4.1: as equal as possible, each no larger than the fleet above.
    public static IReadOnlyList<int> FleetSizes(int boats, int fleets)
    {
        if (fleets < 1 || boats < 0)
        {
            return [];
        }
        return Enumerable.Range(0, fleets)
            .Select(i => boats / fleets + (i < boats % fleets ? 1 : 0))
            .ToList();
    }

    // SHRS 4.3: with more than five and fewer than eight completed qualifying races, one more
    // score is excluded for the division ranking than the series excludes.
    public static int DivisionDiscards(int completedRaces, int seriesDiscards) =>
        completedRaces > 5 && completedRaces < 8 ? seriesDiscards + 1 : seriesDiscards;

    // The qualifying ranking for the division: each boat's total with its worst `discards`
    // scores excluded (scores that can't be excluded, such as DNE, are kept), lowest first,
    // ties by the SHRS tie-break (ShrsTies) with those exclusions.
    // records: each boat's qualifying race scores; Discarded is ignored and worked out here.
    // keep: for each boat, races whose score can't be excluded.
    public static ShrsRanking Rank(
        IReadOnlyDictionary<Guid, IReadOnlyList<ShrsRaceScore>> records,
        int discards,
        bool multipleHeats,
        IReadOnlyDictionary<Guid, IReadOnlySet<int>> keep = null)
    {
        var excluded = new Dictionary<Guid, IReadOnlySet<int>>();
        var totals = new Dictionary<Guid, decimal>();
        var rescored = new Dictionary<Guid, IReadOnlyList<ShrsRaceScore>>();
        foreach (var (boat, scores) in records ?? new Dictionary<Guid, IReadOnlyList<ShrsRaceScore>>())
        {
            var kept = keep?.GetValueOrDefault(boat) ?? new HashSet<int>();
            var worst = (scores ?? [])
                .Where(s => s != null && !kept.Contains(s.Race))
                .OrderByDescending(s => s.Score ?? decimal.MaxValue)
                .ThenByDescending(s => s.Race)
                .Take(Math.Max(0, discards))
                .Select(s => s.Race)
                .ToHashSet();
            excluded[boat] = worst;
            totals[boat] = (scores ?? []).Where(s => s != null && !worst.Contains(s.Race)).Sum(s => s.Score ?? 0m);
            rescored[boat] = (scores ?? []).Where(s => s != null)
                .Select(s => s with { Discarded = worst.Contains(s.Race) })
                .ToList();
        }

        var order = new List<Guid>();
        var ties = new List<IReadOnlyList<Guid>>();
        foreach (var group in totals.GroupBy(t => t.Value).OrderBy(g => g.Key))
        {
            foreach (var tied in ShrsTies.Order(group.Select(g => g.Key).ToList(), rescored, multipleHeats))
            {
                order.AddRange(tied);
                if (tied.Count > 1)
                {
                    ties.Add(tied);
                }
            }
        }
        return new ShrsRanking { Boats = order, Totals = totals, Excluded = excluded, Ties = ties };
    }

    // SHRS 4.1, 4.2: ranking (best first, boats still racing) cut into fleets of FleetSizes for
    // every boat; the withdrawn boats go to the lowest fleet, after the boats ranked there.
    public static ShrsFinalsProposal Divide(
        IReadOnlyList<Guid> ranking,
        int fleets,
        IReadOnlyList<Guid> withdrawn = null,
        IReadOnlyList<IReadOnlyList<Guid>> ties = null)
    {
        var withdrawnBoats = (withdrawn ?? []).Distinct().ToList();
        var racing = (ranking ?? []).Distinct().Where(b => !withdrawnBoats.Contains(b)).ToList();
        int boats = racing.Count + withdrawnBoats.Count;
        if (boats == 0)
        {
            return new ShrsFinalsProposal { Problem = "There are no boats to divide." };
        }
        if (fleets < 1 || fleets > boats)
        {
            return new ShrsFinalsProposal { Problem = $"{boats} boats can't sail in {fleets} fleets." };
        }
        var sizes = FleetSizes(boats, fleets);
        if (withdrawnBoats.Count > sizes[^1])
        {
            return new ShrsFinalsProposal
            {
                Problem = $"{withdrawnBoats.Count} withdrawn boats won't fit in the lowest fleet of {sizes[^1]}. "
                    + "Choose fewer fleets (SHRS 4.1)."
            };
        }

        var divided = new List<IReadOnlyList<Guid>>();
        int taken = 0;
        for (int i = 0; i < fleets; i++)
        {
            int size = i == fleets - 1 ? sizes[i] - withdrawnBoats.Count : sizes[i];
            divided.Add(racing.Skip(taken).Take(size).ToList());
            taken += size;
        }
        divided[^1] = [.. divided[^1], .. withdrawnBoats];

        var fleetOf = divided
            .SelectMany((fleet, i) => fleet.Select(id => (id, i)))
            .ToDictionary(x => x.id, x => x.i);
        var split = (ties ?? [])
            .Select(tie => (IReadOnlyList<Guid>)tie.Where(fleetOf.ContainsKey).ToList())
            .Where(tie => tie.Select(id => fleetOf[id]).Distinct().Count() > 1)
            .ToList();
        return new ShrsFinalsProposal { Fleets = divided, TiesAcrossFleets = split };
    }
}
