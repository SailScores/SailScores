using System;
using System.Collections.Generic;
using System.Linq;

namespace SailScores.Core.Scoring.RaceSets;

// SHRS pre-assignment (3.2): a qualifying race's heats planned before the race before has
// results, "of equal size and ability". The rule gives no method, so this one keeps Race 1's
// seeding bands and mixes the boats: with N heats, Race 1's seeding puts one boat of each band
// of N seeds in each heat, and every planned race does the same, choosing which heat each band's
// boats go to so that the meetings between boats spread as evenly as they can. Pure: the
// division service reads the races and stores the confirmed heats.
public static class ShrsRotation
{
    // With more heats than this, a band's boats are placed one at a time rather than by trying
    // every arrangement. SHRS events rarely have more than 5 heats.
    private const int ExactLimit = 10;
    private const int ImprovementPasses = 10;
    private const int Starts = 40;
    private const int RandomSeed = 32;

    // firstRace: Race 1's heats, heat 1 first, each in its seeded order (a boat's position in
    // its heat is its band). pastHeats: every qualifying heat so far, planned or sailed, for the
    // meetings. heats: how many heats. otherBoats: boats not in Race 1 (late entries), which go
    // in the last bands in the order given.
    public static ShrsDivisionProposal Propose(
        IReadOnlyList<IReadOnlyList<Guid>> firstRace,
        IEnumerable<IReadOnlyList<Guid>> pastHeats,
        int heats,
        IReadOnlyList<Guid> otherBoats = null)
    {
        var order = SeedOrder(firstRace, otherBoats);
        if (order.Count == 0)
        {
            return new ShrsDivisionProposal { Problem = "There are no boats to divide." };
        }
        if (heats < 1 || heats > order.Count)
        {
            return new ShrsDivisionProposal { Problem = $"{order.Count} boats can't sail in {heats} heats." };
        }

        var meetings = Meetings(pastHeats);
        var bands = order.Chunk(heats).Select(b => b.ToList()).ToList();
        // The bands placed in seed order, then in shuffled orders; the plan with the fewest
        // repeat meetings wins. A fixed seed keeps the proposal the same each time it's drawn.
        // Not for security: the shuffle only spreads the search, and must repeat.
#pragma warning disable S2245
        var random = new Random(RandomSeed);
#pragma warning restore S2245
        var seedOrder = Enumerable.Range(0, bands.Count).ToList();
        int[][] assignment = Search(bands, seedOrder, heats, meetings);
        long best = Total(bands, assignment, meetings);
        for (int start = 1; start < Starts; start++)
        {
            var bandOrder = seedOrder.OrderBy(_ => random.Next()).ToList();
            var candidate = Search(bands, bandOrder, heats, meetings);
            long cost = Total(bands, candidate, meetings);
            if (cost < best)
            {
                best = cost;
                assignment = candidate;
            }
        }

        var result = Enumerable.Range(0, heats).Select(_ => new List<Guid>()).ToList();
        for (int b = 0; b < bands.Count; b++)
        {
            for (int i = 0; i < bands[b].Count; i++)
            {
                result[assignment[b][i]].Add(bands[b][i]);
            }
        }
        return new ShrsDivisionProposal { Heats = result };
    }

    // assignment[b][i]: the heat of band b's boat i. Each band placed in turn against the bands
    // already placed, then each again against all the others, while that lowers the cost.
    private static int[][] Search(IList<List<Guid>> bands, IList<int> bandOrder, int heats,
        Dictionary<(Guid, Guid), int> meetings)
    {
        var assignment = new int[bands.Count][];
        foreach (var b in bandOrder)
        {
            assignment[b] = Place(bands[b], b, bands, assignment, heats, meetings);
        }
        for (int pass = 0; pass < ImprovementPasses; pass++)
        {
            bool changed = false;
            foreach (var b in bandOrder)
            {
                var better = Place(bands[b], b, bands, assignment, heats, meetings);
                if (!better.SequenceEqual(assignment[b])
                    && Cost(bands[b], better, b, bands, assignment, meetings)
                        < Cost(bands[b], assignment[b], b, bands, assignment, meetings))
                {
                    assignment[b] = better;
                    changed = true;
                }
            }
            if (!changed)
            {
                break;
            }
        }
        return assignment;
    }

    // Every band's cost against the others: each pair counted from both sides.
    private static long Total(IList<List<Guid>> bands, int[][] assignment, Dictionary<(Guid, Guid), int> meetings) =>
        Enumerable.Range(0, bands.Count).Sum(b => Cost(bands[b], assignment[b], b, bands, assignment, meetings));

    // Race 1's boats strongest first: band by band (position in heat), heat 1 first in each.
    public static IReadOnlyList<Guid> SeedOrder(IReadOnlyList<IReadOnlyList<Guid>> firstRace,
        IReadOnlyList<Guid> otherBoats = null)
    {
        var heats = (firstRace ?? []).Select(h => (h ?? []).ToList()).ToList();
        int longest = heats.Count == 0 ? 0 : heats.Max(h => h.Count);
        var order = new List<Guid>();
        var seen = new HashSet<Guid>();
        for (int position = 0; position < longest; position++)
        {
            foreach (var heat in heats.Where(h => position < h.Count))
            {
                if (seen.Add(heat[position]))
                {
                    order.Add(heat[position]);
                }
            }
        }
        order.AddRange((otherBoats ?? []).Where(seen.Add));
        return order;
    }

    // How many times each pair of boats has been in the same heat.
    private static Dictionary<(Guid, Guid), int> Meetings(IEnumerable<IReadOnlyList<Guid>> pastHeats)
    {
        var meetings = new Dictionary<(Guid, Guid), int>();
        foreach (var heat in pastHeats ?? [])
        {
            var boats = (heat ?? []).Distinct().ToList();
            for (int i = 0; i < boats.Count; i++)
            {
                for (int j = i + 1; j < boats.Count; j++)
                {
                    var key = Pair(boats[i], boats[j]);
                    meetings[key] = meetings.GetValueOrDefault(key) + 1;
                }
            }
        }
        return meetings;
    }

    private static (Guid, Guid) Pair(Guid a, Guid b) => a.CompareTo(b) < 0 ? (a, b) : (b, a);

    // What one more meeting costs a pair that has met this many times: each repeat costs more
    // than spreading the meetings, so no pair meets much more often than the rest.
    private static readonly long[] RepeatCost = [0, 1, 4, 16, 64, 256, 1024, 4096, 16384];

    private static long Repeat(int met) => RepeatCost[Math.Min(met, RepeatCost.Length - 1)];

    // What putting this boat in this heat costs: its repeat meetings with the boats already
    // there, and then the heat's size, so a short last band fills the smallest heats.
    private static long BoatCost(Guid boat, int heat, int band, IList<List<Guid>> bands, IList<int[]> placed,
        Dictionary<(Guid, Guid), int> meetings)
    {
        long met = 0;
        int size = 0;
        for (int b = 0; b < placed.Count; b++)
        {
            if (b == band || placed[b] == null)
            {
                continue;
            }
            for (int i = 0; i < placed[b].Length; i++)
            {
                if (placed[b][i] == heat)
                {
                    size++;
                    met += Repeat(meetings.GetValueOrDefault(Pair(boat, bands[b][i])));
                }
            }
        }
        return met * 1000 + size;
    }

    private static long Cost(IList<Guid> band, int[] heatsOf, int b, IList<List<Guid>> bands, IList<int[]> placed,
        Dictionary<(Guid, Guid), int> meetings)
    {
        long cost = 0;
        for (int i = 0; i < band.Count; i++)
        {
            cost += BoatCost(band[i], heatsOf[i], b, bands, placed, meetings);
        }
        return cost;
    }

    // The band's boats in different heats at the least cost, given the other bands placed so far.
    // Ties go to the lower heats in order.
    private static int[] Place(IList<Guid> band, int b, IList<List<Guid>> bands, IList<int[]> placed, int heats,
        Dictionary<(Guid, Guid), int> meetings)
    {
        var cost = new long[band.Count, heats];
        for (int i = 0; i < band.Count; i++)
        {
            for (int h = 0; h < heats; h++)
            {
                cost[i, h] = BoatCost(band[i], h, b, bands, placed, meetings);
            }
        }
        return heats <= ExactLimit ? Exact(cost, band.Count, heats) : Greedy(cost, band.Count, heats);
    }

    // Every arrangement, by the boats in order over the heats still free.
    private static int[] Exact(long[,] cost, int boats, int heats)
    {
        int states = 1 << heats;
        // best[i, used]: the least cost for boats i on with the heats in used taken; 0 for no
        // boats left (the last row stays at its default).
        var best = new long[boats + 1, states];
        var choice = new int[boats + 1, states];
        for (int i = boats - 1; i >= 0; i--)
        {
            for (int used = 0; used < states; used++)
            {
                (best[i, used], choice[i, used]) = BestHeat(cost, best, i, used, heats);
            }
        }
        var result = new int[boats];
        int state = 0;
        for (int i = 0; i < boats; i++)
        {
            result[i] = choice[i, state];
            state |= 1 << result[i];
        }
        return result;
    }

    // Boat i's best free heat, given the heats in used are taken: the least cost and the heat,
    // or long.MaxValue and -1 when no heat is free.
    private static (long Cost, int Heat) BestHeat(long[,] cost, long[,] best, int i, int used, int heats)
    {
        long least = long.MaxValue;
        int pick = -1;
        for (int h = 0; h < heats; h++)
        {
            int next = used | (1 << h);
            if ((used & (1 << h)) != 0 || best[i + 1, next] == long.MaxValue)
            {
                continue;
            }
            long total = cost[i, h] + best[i + 1, next];
            if (total < least)
            {
                least = total;
                pick = h;
            }
        }
        return (least, pick);
    }

    private static int[] Greedy(long[,] cost, int boats, int heats)
    {
        var result = new int[boats];
        var used = new bool[heats];
        for (int i = 0; i < boats; i++)
        {
            int pick = -1;
            for (int h = 0; h < heats; h++)
            {
                if (!used[h] && (pick < 0 || cost[i, h] < cost[i, pick]))
                {
                    pick = h;
                }
            }
            result[i] = pick;
            used[pick] = true;
        }
        return result;
    }
}
