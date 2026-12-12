using System;
using System.Collections.Generic;
using System.Linq;

namespace SailScores.Core.Scoring.RaceSets;

// One boat's result in a heat of the race before, as SHRS heat movement reads it. Place: its
// finishing place, or null. Code: its score code, or null.
public sealed record ShrsHeatResult(Guid CompetitorId, int? Place, string Code, string SailNumber);

// How boats move between qualifying heats (SHRS Part II).
public enum ShrsMovementMethod
{
    // The Heat Movement Table: the winner stays, 2nd goes one heat lower, 3rd two lower...
    Table,

    // Two heats only: odd places to heat 1, even places to heat 2 (the **** note).
    OddEven
}

public sealed class ShrsDivisionProposal
{
    // The boats in each heat, heat 1 first.
    public IReadOnlyList<IReadOnlyList<Guid>> Heats { get; init; } = [];

    // Why there is no division, when Heats is empty.
    public string Problem { get; init; }
}

// SHRS qualifying heats (docs/ScoringSystems/Shrs2026.md): how many, Race 1's seeding, and each
// boat's heat for the next race. Pure: the scorer's services read the race before and store the
// confirmed division.
public static class ShrsMovement
{
    // SHRS 2.3.
    public const int MaxBoatsPerHeat = 20;

    // SHRS 3.1(iii): boats without a finishing place, in this order after the finishers. Other
    // codes (DNE, a club's own) come after these.
    public static readonly IReadOnlyList<string> CodeOrder =
        ["DNF", "RET", "NSC", "OCS", "DNS", "DNC", "UFD", "BFD", "DSQ"];

    // SHRS 2.1, 2.3: as few heats as possible with at most 20 boats in each.
    public static int HeatCount(int boats) =>
        boats <= 0 ? 0 : (boats + MaxBoatsPerHeat - 1) / MaxBoatsPerHeat;

    // The heat (from 1) a boat in this position (from 1) of this heat sails in next. The Heat
    // Movement Table is ((heat - 1) - (position - 1)) mod heats + 1: the winner stays, 2nd goes
    // one heat lower (from heat 1 to the last), 3rd two lower, and so on; "the same principle"
    // for more heats or places.
    public static int NextHeat(int heat, int position, int heats,
        ShrsMovementMethod method = ShrsMovementMethod.Table)
    {
        if (heats < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(heats));
        }
        if (heat < 1 || heat > heats)
        {
            throw new ArgumentOutOfRangeException(nameof(heat));
        }
        if (position < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(position));
        }
        if (method == ShrsMovementMethod.OddEven && heats == 2)
        {
            return position % 2 == 1 ? 1 : 2;
        }
        int next = ((heat - 1) - (position - 1)) % heats;
        return (next < 0 ? next + heats : next) + 1;
    }

    // A heat's order for movement (3.1(iii), (iv)): finishers by place, then boats without a
    // finishing place in CodeOrder, then other codes; ties by national letters and sail number.
    // A result whose code is in CodeOrder goes by its code even if it keeps a place.
    public static IReadOnlyList<ShrsHeatResult> HeatOrder(IEnumerable<ShrsHeatResult> heat) =>
        (heat ?? [])
            .Where(r => r != null)
            .OrderBy(r => IsFinisher(r) ? 0 : 1)
            .ThenBy(r => IsFinisher(r) ? r.Place.Value : CodeRank(r.Code))
            .ThenBy(r => HmsDivision.SailNumberKey(r.SailNumber).Letters, StringComparer.OrdinalIgnoreCase)
            .ThenBy(r => HmsDivision.SailNumberKey(r.SailNumber).Number)
            .ThenBy(r => r.SailNumber, StringComparer.OrdinalIgnoreCase)
            .ToList();

    // Race 1 (3.1(i)): the seeded order (HmsDivision.SeedingOrder) dealt 1, 2, .. N, N, .. 1.
    // heats: null for HeatCount.
    public static ShrsDivisionProposal Seed(IReadOnlyList<Guid> order, int? heats = null)
    {
        var boats = (order ?? []).Distinct().ToList();
        if (boats.Count == 0)
        {
            return new ShrsDivisionProposal { Problem = "There are no boats to divide." };
        }
        int count = heats ?? HeatCount(boats.Count);
        if (count < 1 || count > boats.Count)
        {
            return new ShrsDivisionProposal { Problem = $"{boats.Count} boats can't sail in {count} heats." };
        }
        return new ShrsDivisionProposal { Heats = HmsDivision.Seed(boats, count) };
    }

    // The next race's heats from the race before (3.1(ii)): heatsBefore is each heat's results,
    // heat 1 first. A boat recorded in more than one heat moves from the first. newBoats (late
    // entries, boats not in the race before) join the smallest heat, the lowest of equals.
    // Each heat lists its boats by their heat in the race before, then their position there.
    public static ShrsDivisionProposal Propose(
        IReadOnlyList<IReadOnlyList<ShrsHeatResult>> heatsBefore,
        ShrsMovementMethod method = ShrsMovementMethod.Table,
        IReadOnlyList<Guid> newBoats = null)
    {
        int heats = heatsBefore?.Count ?? 0;
        if (heats == 0)
        {
            return new ShrsDivisionProposal { Problem = "The race before has no heats." };
        }
        var next = Enumerable.Range(0, heats).Select(_ => new List<Guid>()).ToList();
        var moved = new HashSet<Guid>();
        for (int h = 0; h < heats; h++)
        {
            var ordered = HeatOrder(heatsBefore[h]);
            for (int p = 0; p < ordered.Count; p++)
            {
                if (moved.Add(ordered[p].CompetitorId))
                {
                    next[NextHeat(h + 1, p + 1, heats, method) - 1].Add(ordered[p].CompetitorId);
                }
            }
        }
        foreach (var boat in newBoats ?? [])
        {
            if (moved.Add(boat))
            {
                next.OrderBy(heat => heat.Count).First().Add(boat);
            }
        }
        return new ShrsDivisionProposal { Heats = next };
    }

    private static bool IsFinisher(ShrsHeatResult r) =>
        (r.Place ?? 0) > 0 && (String.IsNullOrWhiteSpace(r.Code) || CodeIndex(r.Code) < 0);

    // Finishers before codes; a code not listed after the listed ones.
    private static int CodeRank(string code)
    {
        int i = CodeIndex(code);
        return i < 0 ? CodeOrder.Count : i;
    }

    private static int CodeIndex(string code) =>
        String.IsNullOrWhiteSpace(code)
            ? -1
            : CodeOrder.ToList().FindIndex(c => String.Equals(c, code.Trim(), StringComparison.OrdinalIgnoreCase));
}
