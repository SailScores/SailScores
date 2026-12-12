using System;
using System.Collections.Generic;
using System.Linq;
using SailScores.Core.Scoring.RaceSets;
using Xunit;

namespace SailScores.Test.Unit.Core.Scoring.RaceSets;

// SHRS qualifying heats (docs/ScoringSystems/Shrs2026.md): heat count, Race 1's seeding and the
// Heat Movement Table.
public class ShrsMovementTests
{
    // SHRS Part II, Table 1, transcribed as printed: for each number of heats, places 1 to 20,
    // each row the next heat for a boat at that place in heat 1, 2, ...
    public static readonly TheoryData<int, string> Table1 = new()
    {
        { 2, "12 21 12 21 12 21 12 21 12 21 12 21 12 21 12 21 12 21 12 21" },
        { 3, "123 312 231 123 312 231 123 312 231 123 312 231 123 312 231 123 312 231 123 312" },
        { 4, "1234 4123 3412 2341 1234 4123 3412 2341 1234 4123 3412 2341 1234 4123 3412 2341 1234 4123 3412 2341" },
        { 5, "12345 51234 45123 34512 23451 12345 51234 45123 34512 23451 12345 51234 45123 34512 23451 12345 51234 45123 34512 23451" }
    };

    private readonly Dictionary<string, Guid> _boats = new();

    private Guid Boat(string name)
    {
        if (!_boats.TryGetValue(name, out var id))
        {
            id = Guid.NewGuid();
            _boats[name] = id;
        }
        return id;
    }

    private string[] Names(IEnumerable<Guid> ids) =>
        ids.Select(id => _boats.Single(kv => kv.Value == id).Key).ToArray();

    // "A:1 B:DNF C:ZFP@3": a place, a code, or a code keeping a place. The name is the sail number.
    private IReadOnlyList<ShrsHeatResult> Heat(string results) =>
        results.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(r =>
        {
            var colon = r.IndexOf(':');
            var name = r[..colon];
            var result = r[(colon + 1)..];
            if (int.TryParse(result, out var place))
            {
                return new ShrsHeatResult(Boat(name), place, null, name);
            }
            if (result.Split('@') is [var code, var kept])
            {
                return new ShrsHeatResult(Boat(name), int.Parse(kept), code, name);
            }
            return new ShrsHeatResult(Boat(name), null, result, name);
        }).ToList();

    [Theory]
    [MemberData(nameof(Table1))]
    public void NextHeat_EveryCellOfTable1_MatchesThePrintedTable(int heats, string rows)
    {
        var table = rows.Split(' ');
        Assert.Equal(20, table.Length);
        for (int place = 1; place <= 20; place++)
        {
            for (int heat = 1; heat <= heats; heat++)
            {
                int printed = table[place - 1][heat - 1] - '0';
                Assert.Equal(printed, ShrsMovement.NextHeat(heat, place, heats));
            }
        }
    }

    [Theory]
    // Part II's worked examples, all from heat 2.
    [InlineData(2, "2 1 2")]
    [InlineData(3, "2 1 3")]
    [InlineData(4, "2 1 4 3")]
    [InlineData(5, "2 1 5 4 3")]
    public void NextHeat_WorkedExamplesFromHeat2_MatchPartII(int heats, string expected)
    {
        var next = expected.Split(' ').Select(int.Parse).ToList();
        for (int place = 1; place <= next.Count; place++)
        {
            Assert.Equal(next[place - 1], ShrsMovement.NextHeat(2, place, heats));
        }
    }

    [Fact]
    public void NextHeat_SixHeatsAndPlacesBeyond20_SamePrinciple()
    {
        Assert.Equal(6, ShrsMovement.NextHeat(1, 2, 6));
        Assert.Equal(3, ShrsMovement.NextHeat(6, 4, 6));
        // Place 21 in 3 heats is place 18's heat again (every third place).
        Assert.Equal(ShrsMovement.NextHeat(2, 18, 3), ShrsMovement.NextHeat(2, 21, 3));
    }

    [Fact]
    public void NextHeat_OddEvenWithTwoHeats_OddPlacesToHeat1()
    {
        Assert.Equal(1, ShrsMovement.NextHeat(2, 1, 2, ShrsMovementMethod.OddEven));
        Assert.Equal(2, ShrsMovement.NextHeat(2, 2, 2, ShrsMovementMethod.OddEven));
        Assert.Equal(1, ShrsMovement.NextHeat(1, 3, 2, ShrsMovementMethod.OddEven));
        Assert.Equal(2, ShrsMovement.NextHeat(1, 4, 2, ShrsMovementMethod.OddEven));
    }

    [Fact]
    public void NextHeat_OddEvenWithThreeHeats_UsesTheTable()
    {
        Assert.Equal(ShrsMovement.NextHeat(1, 2, 3), ShrsMovement.NextHeat(1, 2, 3, ShrsMovementMethod.OddEven));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(20, 1)]
    [InlineData(21, 2)]
    [InlineData(40, 2)]
    [InlineData(41, 3)]
    [InlineData(80, 4)]
    [InlineData(101, 6)]
    public void HeatCount_Boats_FewestHeatsOfTwentyOrFewer(int boats, int heats)
    {
        Assert.Equal(heats, ShrsMovement.HeatCount(boats));
    }

    [Fact]
    public void HeatOrder_FinishersThenCodesInSHRSOrder()
    {
        var order = ShrsMovement.HeatOrder(Heat("E:DSQ F:DNE A:2 G:DNC B:RET C:1 D:DNF H:BFD"));

        Assert.Equal(["C", "A", "D", "B", "G", "H", "E", "F"], Names(order.Select(r => r.CompetitorId)));
    }

    [Fact]
    public void HeatOrder_EqualResults_ByNationalLettersThenSailNumber()
    {
        var order = ShrsMovement.HeatOrder(Heat("GBR12:DNF AUS99:DNF AUS7:DNF X:1"));

        Assert.Equal(["X", "AUS7", "AUS99", "GBR12"], Names(order.Select(r => r.CompetitorId)));
    }

    [Fact]
    public void HeatOrder_ListedCodeKeepingAPlace_GoesByItsCode()
    {
        var order = ShrsMovement.HeatOrder(Heat("A:DSQ@1 B:2 C:ZFP@3 D:4"));

        Assert.Equal(["B", "C", "D", "A"], Names(order.Select(r => r.CompetitorId)));
    }

    [Fact]
    public void Seed_TenBoatsTwoHeats_DealtOneTwoTwoOne()
    {
        var order = Enumerable.Range(1, 10).Select(i => Boat($"S{i}")).ToList();

        var proposal = ShrsMovement.Seed(order, 2);

        Assert.Equal(["S1", "S4", "S5", "S8", "S9"], Names(proposal.Heats[0]));
        Assert.Equal(["S2", "S3", "S6", "S7", "S10"], Names(proposal.Heats[1]));
    }

    [Fact]
    public void Seed_FortyOneBoats_ThreeHeatsWithinOneOfEachOther()
    {
        var order = Enumerable.Range(1, 41).Select(i => Boat($"S{i}")).ToList();

        var proposal = ShrsMovement.Seed(order);

        // The 14th round is dealt in reverse (3, 2), so the extra boats are in heats 3 and 2.
        Assert.Equal([13, 14, 14], proposal.Heats.Select(h => h.Count));
    }

    [Fact]
    public void Seed_NoBoats_Problem()
    {
        Assert.NotNull(ShrsMovement.Seed([]).Problem);
    }

    [Fact]
    public void Propose_TwoHeats_ByTheTable()
    {
        var proposal = ShrsMovement.Propose([Heat("A:1 B:2 C:3 D:4"), Heat("E:1 F:2 G:3 H:DNF")]);

        // Heat 1: odd places stay, even places go to heat 2; heat 2 the reverse.
        Assert.Equal(["A", "C", "F", "H"], Names(proposal.Heats[0]));
        Assert.Equal(["B", "D", "E", "G"], Names(proposal.Heats[1]));
    }

    [Fact]
    public void Propose_ThreeHeats_EqualHeatsStayEqual()
    {
        var proposal = ShrsMovement.Propose([
            Heat("A1:1 A2:2 A3:3 A4:4 A5:5 A6:6"),
            Heat("B1:1 B2:2 B3:3 B4:4 B5:5 B6:6"),
            Heat("C1:1 C2:2 C3:3 C4:4 C5:5 C6:6")]);

        Assert.All(proposal.Heats, h => Assert.Equal(6, h.Count));
        Assert.Equal(["A1", "A4", "B2", "B5", "C3", "C6"], Names(proposal.Heats[0]));
    }

    [Fact]
    public void Propose_OddEven_OddPlacesToHeat1()
    {
        var proposal = ShrsMovement.Propose([Heat("A:1 B:2"), Heat("E:1 F:2")], ShrsMovementMethod.OddEven);

        Assert.Equal(["A", "E"], Names(proposal.Heats[0]));
        Assert.Equal(["B", "F"], Names(proposal.Heats[1]));
    }

    [Fact]
    public void Propose_NewBoats_JoinTheSmallestHeat()
    {
        var proposal = ShrsMovement.Propose([Heat("A:1 B:2 C:3"), Heat("E:1 F:2")], newBoats: [Boat("N1"), Boat("N2")]);

        // After movement heat 1 has A, C, F and heat 2 B, E: N1 goes to heat 2, then N2 to heat 1.
        Assert.Equal(["A", "C", "F", "N2"], Names(proposal.Heats[0]));
        Assert.Equal(["B", "E", "N1"], Names(proposal.Heats[1]));
    }

    [Fact]
    public void Propose_BoatInTwoHeats_MovesFromTheFirst()
    {
        var proposal = ShrsMovement.Propose([Heat("A:1 B:2"), Heat("A:1 F:2")]);

        Assert.Single(proposal.Heats.SelectMany(h => h), id => id == Boat("A"));
        Assert.Contains(Boat("A"), proposal.Heats[0]);
    }
}
