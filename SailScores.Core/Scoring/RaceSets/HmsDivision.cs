using System;
using System.Collections.Generic;
using System.Linq;

namespace SailScores.Core.Scoring.RaceSets;

// One boat's result in the race before, as the division reads it.
// Place: its place in its heat's order of finishing places, or null when the result doesn't take
// a place (a code such as DNF). Points: what the result scored, but for redress with a place the
// place's points (the boat keeps its position; the Advice Notes' 16 boat example).
public sealed record DivisionResult(Guid CompetitorId, int? Place, string Code, decimal Points);

// A race's order of finishing places for the division, and the boats in it still tied after
// the tie-break: a tie split by a heat boundary needs deciding (a coin toss, HMS 1.5(a)).
public sealed class DivisionOrder
{
    public IReadOnlyList<Guid> Boats { get; init; } = [];

    public IReadOnlyList<IReadOnlyList<Guid>> Ties { get; init; } = [];
}

// What to divide, and the scorer's choices. See HmsDivision.Propose.
public sealed class DivisionRequest
{
    // Null to seed Race 1; otherwise the schedule for the race being divided.
    public HmsSchedule? Schedule { get; init; }

    // The boats in order: Race 1's seeded order (strongest first; HmsDivision.SeedingOrder), or
    // the order of finishing places of the race before (HmsDivision.Race2Order, RunOnOrder).
    // Boats still withdrawn are left out.
    public IReadOnlyList<Guid> Order { get; init; } = [];

    // Boats still tied in Order (DivisionOrder.Ties).
    public IReadOnlyList<IReadOnlyList<Guid>> Ties { get; init; } = [];

    // The number of heats, or null for PreferredHeats (the nearest the schedule lists), else the
    // fewest it lists (HMS 1.1(a): as few as possible).
    public int? Heats { get; init; }

    // The race before's number of heats (the Advice Notes: Race 2 as Race 1).
    public int? PreferredHeats { get; init; }

    // Boats that may be withdrawn: DNC in the lowest heat of the race before (HMS 1.3(a)).
    public IReadOnlyCollection<Guid> WithdrawalCandidates { get; init; } = [];

    // The candidates to withdraw, or null for those HMS 1.3(b) requires: all of them once the
    // boats able to sail in the lowest heat would be twice the promote count or fewer.
    public IReadOnlyCollection<Guid> Withdraw { get; init; }

    // Withdrawn boats returning (HMS 1.3(e)): added to the lowest heat, beyond its scheduled
    // number (1.3(f)).
    public IReadOnlyList<Guid> Returning { get; init; } = [];
}

public sealed class DivisionProposal
{
    // The boats scheduled in each heat, top heat first, in the order of the division.
    public IReadOnlyList<IReadOnlyList<Guid>> Heats { get; init; } = [];

    // The candidates withdrawn by this division.
    public IReadOnlyList<Guid> Withdrawn { get; init; } = [];

    // HMS 1.3(b) requires withdrawing the candidates.
    public bool WithdrawalRequired { get; init; }

    // The numbers of heats to choose from for the boats to divide.
    public IReadOnlyList<int> HeatCountOptions { get; init; } = [];

    // Ties (DivisionRequest.Ties) whose boats are in different heats: the scorer decides which
    // boats stay up.
    public IReadOnlyList<IReadOnlyList<Guid>> TiesAcrossHeats { get; init; } = [];

    // Why there is no division, when Heats is empty.
    public string Problem { get; init; }
}

// Divides the fleet into heats for the next race (HMS 2.1, 3.1, 3.5, 1.3). Pure: the scorer's
// services read the race before and store the confirmed division.
public static class HmsDivision
{
    // HMS 2.3 and 3.3(b): codes go to the bottom of their heat in this order.
    public static readonly IReadOnlyList<string> CodeOrder =
        ["DNF", "NSC", "RET", "OCS", "DNS", "DNC", "UFD", "BFD", "DSQ", "DNE"];

    // Race 1: the seeded boats in order, then the rest sorted by sail number: national letters,
    // then the number ascending (the Advice Notes' method for boats of unknown ability).
    public static IReadOnlyList<Guid> SeedingOrder(
        IReadOnlyList<Guid> seeded,
        IEnumerable<(Guid Id, string SailNumber)> everyBoat)
    {
        var order = (seeded ?? []).Distinct().ToList();
        var placed = order.ToHashSet();
        order.AddRange((everyBoat ?? [])
            .Where(b => !placed.Contains(b.Id))
            .OrderBy(b => SailNumberKey(b.SailNumber).Letters, StringComparer.OrdinalIgnoreCase)
            .ThenBy(b => SailNumberKey(b.SailNumber).Number)
            .ThenBy(b => b.SailNumber, StringComparer.OrdinalIgnoreCase)
            .Select(b => b.Id));
        return order;
    }

    // Race 2 (HMS 3.1): Race 1's heat winners, then the second placed boats and so on, heat A's
    // first at each place. heats: Race 1's results, top heat first. tieBreak (HMS 1.5(a)) orders
    // boats a heat records equally, such as two DNCs; negative puts the first boat ahead.
    public static DivisionOrder Race2Order(
        IReadOnlyList<IReadOnlyList<DivisionResult>> heats,
        Comparison<Guid> tieBreak = null)
    {
        var ties = new List<IReadOnlyList<Guid>>();
        var ordered = (heats ?? []).Select(heat =>
        {
            var (order, heatTies) = Sort(
                (heat ?? []).Where(r => r != null).Select(r => (r.CompetitorId, InHeatKey(0, 0, r))),
                tieBreak);
            ties.AddRange(heatTies);
            return order;
        }).ToList();

        var boats = new List<Guid>();
        int longest = ordered.Select(h => h.Count).DefaultIfEmpty(0).Max();
        for (int place = 0; place < longest; place++)
        {
            boats.AddRange(ordered.Where(h => place < h.Count).Select(h => h[place]));
        }
        return new DivisionOrder { Boats = boats.Distinct().ToList(), Ties = ties };
    }

    // Race 3 and later (HMS 3.5): the race before's order of finishing places. heats: each
    // boat's scored result (in the highest heat it sailed), top heat first. Boats go by points,
    // so one scored as the event's boats + 1 (DSQ, say) goes below the lower heats' boats, as in
    // the Advice Notes' 16 boat example; equal points go by heat, then by place in the heat
    // (3.3(b), (c)), then by tieBreak (HMS 1.5(a); the scorer instructions, 6.7).
    public static DivisionOrder RunOnOrder(
        IReadOnlyList<IReadOnlyList<DivisionResult>> heats,
        Comparison<Guid> tieBreak = null)
    {
        var (boats, ties) = Sort(
            (heats ?? []).SelectMany((heat, heatIndex) => (heat ?? [])
                .Where(r => r != null)
                .Select(r => (r.CompetitorId, InHeatKey(r.Points, heatIndex, r)))),
            tieBreak);
        return new DivisionOrder { Boats = boats.Distinct().ToList(), Ties = ties };
    }

    // HMS 1.5(a) between boats of the event, from their records so far: the most first places,
    // then second places and so on, then the better score in the last race in which they
    // differ. records: each boat's races in order (Race 1 left out when it had more than one
    // heat), each with its place when it was scored by place and its points. A boat without a
    // record loses to one with. 0: still tied (a coin toss).
    public static Comparison<Guid> EventTieBreak(
        IReadOnlyDictionary<Guid, IReadOnlyList<(int? Place, decimal? Points)>> records)
    {
        return (x, y) =>
        {
            var xr = records?.GetValueOrDefault(x) ?? [];
            var yr = records?.GetValueOrDefault(y) ?? [];
            int byPlaces = CompareByPlaces(xr, yr);
            return byPlaces != 0 ? byPlaces : CompareByLastDifferentRace(xr, yr);
        };
    }

    // The most first places, then second places and so on; a missing place loses.
    private static int CompareByPlaces(
        IReadOnlyList<(int? Place, decimal? Points)> xr,
        IReadOnlyList<(int? Place, decimal? Points)> yr)
    {
        var xPlaces = xr.Where(r => r.Place > 0).Select(r => r.Place.Value).Order().ToList();
        var yPlaces = yr.Where(r => r.Place > 0).Select(r => r.Place.Value).Order().ToList();
        for (int i = 0; i < Math.Max(xPlaces.Count, yPlaces.Count); i++)
        {
            int xp = i < xPlaces.Count ? xPlaces[i] : int.MaxValue;
            int yp = i < yPlaces.Count ? yPlaces[i] : int.MaxValue;
            if (xp != yp)
            {
                return xp < yp ? -1 : 1;
            }
        }
        return 0;
    }

    // The better score in the last race in which they differ; a missing score loses.
    private static int CompareByLastDifferentRace(
        IReadOnlyList<(int? Place, decimal? Points)> xr,
        IReadOnlyList<(int? Place, decimal? Points)> yr)
    {
        for (int i = Math.Max(xr.Count, yr.Count) - 1; i >= 0; i--)
        {
            decimal xs = PointsAt(xr, i);
            decimal ys = PointsAt(yr, i);
            if (xs != ys)
            {
                return xs < ys ? -1 : 1;
            }
        }
        return 0;
    }

    private static decimal PointsAt(IReadOnlyList<(int? Place, decimal? Points)> record, int i) =>
        i < record.Count ? record[i].Points ?? decimal.MaxValue : decimal.MaxValue;

    // A heat's order of finishing places: places, then codes in HMS order, then other results
    // without a place.
    public static IEnumerable<DivisionResult> HeatOrder(IEnumerable<DivisionResult> heat) =>
        (heat ?? [])
            .Where(r => r != null)
            .Select((r, i) => (r, i))
            .OrderBy(x => InHeatKey(0, 0, x.r))
            .ThenBy(x => x.i)
            .Select(x => x.r);

    private static (decimal Points, int Heat, int NoPlace, int Place, int Code) InHeatKey(
        decimal points, int heatIndex, DivisionResult r) =>
        (points, heatIndex, r.Place == null ? 1 : 0, r.Place ?? 0, r.Place == null ? CodeRank(r.Code) : 0);

    // Sorted by key, equal keys by tieBreak; the groups still tied.
    private static (List<Guid> Order, List<IReadOnlyList<Guid>> Ties) Sort<TKey>(
        IEnumerable<(Guid Id, TKey Key)> items,
        Comparison<Guid> tieBreak)
    {
        var order = new List<Guid>();
        var ties = new List<IReadOnlyList<Guid>>();
        var comparer = tieBreak == null ? null : Comparer<Guid>.Create(tieBreak);
        foreach (var group in items.OrderBy(x => x.Key).GroupBy(x => x.Key))
        {
            var ids = group.Select(x => x.Id).ToList();
            if (comparer != null)
            {
                ids = ids.OrderBy(id => id, comparer).ToList();
            }
            var run = new List<Guid>();
            foreach (var id in ids)
            {
                if (run.Count > 0 && comparer != null && comparer.Compare(run[^1], id) != 0)
                {
                    AddTie(run);
                    run = [];
                }
                run.Add(id);
            }
            AddTie(run);
            order.AddRange(ids);
        }
        return (order, ties);

        void AddTie(List<Guid> run)
        {
            if (run.Count > 1)
            {
                ties.Add(run);
            }
        }
    }

    // The heat counts to offer for this many boats: the schedule's, or for Race 1 those A4
    // lists (so Race 2 can keep the same number).
    public static IReadOnlyList<int> HeatCountOptions(HmsSchedule? schedule, int boats) =>
        HmsSchedules.HeatCounts(schedule ?? HmsSchedule.A4, boats);

    // The division for the race: Race 1 seeded (no schedule), or by the schedule.
    public static DivisionProposal Propose(DivisionRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Schedule is not HmsSchedule schedule)
        {
            return ProposeSeeding(request.Order, request.Heats);
        }
        var order = (request.Order ?? []).Distinct().ToList();
        var returning = (request.Returning ?? []).Where(id => !order.Contains(id)).Distinct().ToList();
        var candidates = (request.WithdrawalCandidates ?? []).Where(order.Contains).ToHashSet();

        int? heats = ChooseHeats(schedule, order.Count, request.Heats, request.PreferredHeats);
        if (heats == null)
        {
            return NoDivision(schedule, order.Count);
        }

        bool required = false;
        List<Guid> withdrawn;
        if (request.Withdraw != null)
        {
            withdrawn = order.Where(id => request.Withdraw.Contains(id) && candidates.Contains(id)).ToList();
        }
        else
        {
            withdrawn = [];
            if (!HmsSchedules.IsForRace2(schedule) && heats > 1 && candidates.Count > 0)
            {
                var sizes = HmsSchedules.HeatSizes(schedule, order.Count, heats.Value);
                var lowest = order.Skip(order.Count - sizes[^1]).ToList();
                int able = lowest.Count(id => !candidates.Contains(id));
                if (able <= 2 * HmsSchedules.PromoteCount(schedule))
                {
                    required = true;
                    withdrawn = order.Where(candidates.Contains).ToList();
                }
            }
        }

        if (withdrawn.Count > 0)
        {
            order = order.Except(withdrawn).ToList();
            // Fewer boats may not have the number of heats asked for; keep it when listed.
            heats = ChooseHeats(schedule, order.Count, request.Heats ?? heats, request.PreferredHeats);
            if (heats == null)
            {
                return NoDivision(schedule, order.Count);
            }
        }

        var heatSizes = HmsSchedules.HeatSizes(schedule, order.Count, heats.Value);
        var divided = new List<IReadOnlyList<Guid>>();
        int taken = 0;
        foreach (var size in heatSizes)
        {
            divided.Add(order.Skip(taken).Take(size).ToList());
            taken += size;
        }
        // Returning boats join the lowest heat.
        divided[^1] = divided[^1].Concat(returning).ToList();

        var heatOf = divided
            .SelectMany((heat, i) => heat.Select(id => (id, i)))
            .ToDictionary(x => x.id, x => x.i);
        var split = (request.Ties ?? [])
            .Select(tie => (IReadOnlyList<Guid>)tie.Where(heatOf.ContainsKey).ToList())
            .Where(tie => tie.Select(id => heatOf[id]).Distinct().Count() > 1)
            .ToList();

        return new DivisionProposal
        {
            Heats = divided,
            Withdrawn = withdrawn,
            WithdrawalRequired = required,
            HeatCountOptions = HeatCountOptions(schedule, order.Count),
            TiesAcrossHeats = split
        };
    }

    // Race 1: the seeded order dealt to heats A, B, .. E, E, .. A and so on (the Advice Notes),
    // so each heat has boats of mixed ability and the sizes differ by at most one.
    public static IReadOnlyList<IReadOnlyList<Guid>> Seed(IReadOnlyList<Guid> order, int heats)
    {
        ArgumentNullException.ThrowIfNull(order);
        ArgumentOutOfRangeException.ThrowIfLessThan(heats, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(heats, Math.Max(1, order.Count));
        var divided = Enumerable.Range(0, heats).Select(_ => new List<Guid>()).ToList();
        for (int i = 0; i < order.Count; i++)
        {
            divided[SnakeHeat(i, heats)].Add(order[i]);
        }
        return divided;
    }

    private static DivisionProposal ProposeSeeding(IReadOnlyList<Guid> order, int? heats)
    {
        var boats = (order ?? []).Distinct().ToList();
        var chosen = ChooseHeats(null, boats.Count, heats, null);
        if (chosen == null)
        {
            return NoDivision(null, boats.Count);
        }
        return new DivisionProposal
        {
            Heats = Seed(boats, chosen.Value),
            HeatCountOptions = HeatCountOptions(null, boats.Count)
        };
    }

    private static int SnakeHeat(int index, int heats)
    {
        int round = index / heats;
        int within = index % heats;
        return round % 2 == 0 ? within : heats - 1 - within;
    }

    private static int? ChooseHeats(HmsSchedule? schedule, int boats, int? asked, int? preferred)
    {
        var options = HeatCountOptions(schedule, boats);
        if (asked is int a && options.Contains(a))
        {
            return a;
        }
        if (options.Count == 0)
        {
            return null;
        }
        // The race before's number of heats, or the nearest listed (fewer on a tie); with none,
        // the fewest (HMS 1.1(a)).
        return preferred is int p
            ? options.OrderBy(o => Math.Abs(o - p)).ThenBy(o => o).First()
            : options[0];
    }

    private static DivisionProposal NoDivision(HmsSchedule? schedule, int boats) =>
        new() { Problem = NoDivisionProblem(schedule, boats) };

    private static string NoDivisionProblem(HmsSchedule? schedule, int boats)
    {
        if (boats == 0)
        {
            return "There are no boats to divide.";
        }
        if (schedule is HmsSchedule s)
        {
            return $"Schedule {s} doesn't list {boats} boats.";
        }
        return $"{boats} boats is more than the rules allow ({HmsSchedules.MaxBoats}, "
            + $"{HmsSchedules.MaxHeats} heats of {HmsSchedules.MaxBoatsPerHeat}).";
    }

    private static int CodeRank(string code)
    {
        if (String.IsNullOrWhiteSpace(code))
        {
            return -1;
        }
        int i = CodeOrder.ToList().FindIndex(c => String.Equals(c, code.Trim(), StringComparison.OrdinalIgnoreCase));
        return i < 0 ? CodeOrder.Count : i;
    }

    // "GBR 123" -> ("GBR", 123); "123" -> ("", 123); no number sorts last.
    internal static (string Letters, long Number) SailNumberKey(string sailNumber)
    {
        var s = (sailNumber ?? "").Trim();
        var letters = new string(s.TakeWhile(c => !Char.IsDigit(c)).ToArray()).Trim();
        var digits = new string(s.SkipWhile(c => !Char.IsDigit(c)).TakeWhile(Char.IsDigit).ToArray());
        return (letters, Int64.TryParse(digits, out var n) ? n : long.MaxValue);
    }
}
