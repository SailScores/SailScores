using System;
using System.Collections.Generic;
using System.Linq;
using SailScores.Core.Scoring.RaceSets;
using Xunit;

namespace SailScores.Test.Unit.Core.Scoring;

// HMS heat division (docs/ScoringSystems/Hms2022.md, "Heat division"). Boats are named; results
// are written "A1:1" (a place), "A4:DSQ:17" (a code and its points) or "A8:8:RDG:7" (redress with
// a place).
public class HmsDivisionTests
{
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

    private IReadOnlyList<Guid> Boats(string names) =>
        names.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(Boat).ToList();

    // Run on: points as the place unless given.
    private IReadOnlyList<DivisionResult> Heat(string results) =>
        results.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(r =>
        {
            var p = r.Split(':');
            var id = Boat(p[0]);
            if (int.TryParse(p[1], out var place))
            {
                var code = p.Length > 2 ? p[2] : null;
                var points = p.Length > 3 ? decimal.Parse(p[3]) : place;
                return new DivisionResult(id, place, code, points);
            }
            return new DivisionResult(id, null, p[1], p.Length > 2 ? decimal.Parse(p[2]) : 99);
        }).ToList();

    [Fact]
    public void Propose_Race1_DealtBySnake()
    {
        var proposal = HmsDivision.Propose(new DivisionRequest
        {
            Order = Enumerable.Range(1, 22).Select(i => Boat($"s{i}")).ToList(),
            Heats = 3
        });

        Assert.Equal(new[] { "s1", "s6", "s7", "s12", "s13", "s18", "s19" }, Names(proposal.Heats[0]));
        Assert.Equal(new[] { "s2", "s5", "s8", "s11", "s14", "s17", "s20" }, Names(proposal.Heats[1]));
        Assert.Equal(new[] { "s3", "s4", "s9", "s10", "s15", "s16", "s21", "s22" }, Names(proposal.Heats[2]));
    }

    // Race 1's options are those Race 2 can keep (A4): 13 boats is one or two heats.
    [Fact]
    public void Propose_Race1HeatsNotOffered_Fewest()
    {
        var proposal = HmsDivision.Propose(new DivisionRequest { Order = Boats("a b c d e f g h i j k l m"), Heats = 3 });

        Assert.Equal(new[] { 1, 2 }, proposal.HeatCountOptions);
        Assert.Single(proposal.Heats);
    }

    [Fact]
    public void SeedingOrder_SeededFirst_ThenBySailNumber()
    {
        var order = HmsDivision.SeedingOrder(Boats("x"), new[]
        {
            (Boat("x"), "GBR 5"),
            (Boat("g12"), "GBR 12"),
            (Boat("g9"), "GBR 9"),
            (Boat("f100"), "FRA 100"),
            (Boat("n3"), "3")
        });

        Assert.Equal(new[] { "x", "n3", "f100", "g9", "g12" }, Names(order));
    }

    // HMS 3.1 and the Advice Notes' 80 boat table: winners A1 B1 C1 D1 E1, then the seconds..
    [Fact]
    public void Race2Order_HeatWinnersThenSeconds()
    {
        var order = HmsDivision.Race2Order(new[]
        {
            Heat("a1:1 a2:2 a3:3"),
            Heat("b2:2 b1:1 b3:DNC"),
            Heat("c1:1 c2:DNF")
        });

        Assert.Equal(new[] { "a1", "b1", "c1", "a2", "b2", "c2", "a3", "b3" }, Names(order.Boats));
        Assert.Empty(order.Ties);
    }

    // HMS 2.3: codes at the bottom of the heat, in this order.
    [Fact]
    public void HeatOrder_Codes_InHmsOrder()
    {
        var order = HmsDivision.HeatOrder(Heat("d:DSQ n:NSC f:DNF p:2 c:DNC q:1"));

        Assert.Equal(new[] { "q", "p", "f", "n", "c", "d" }, Names(order.Select(r => r.CompetitorId)));
    }

    [Fact]
    public void Propose_Race2FromRace1_ScheduleA4Sizes()
    {
        var race1 = new[]
        {
            Heat("a1:1 a2:2 a3:3 a4:4 a5:5 a6:6 a7:7 a8:8"),
            Heat("b1:1 b2:2 b3:3 b4:4 b5:5 b6:6 b7:7 b8:8")
        };

        var proposal = HmsDivision.Propose(new DivisionRequest
        {
            Schedule = HmsSchedule.A4,
            Order = HmsDivision.Race2Order(race1).Boats,
            PreferredHeats = 2
        });

        // A4, 16 boats, 2 heats: 6 and 10.
        Assert.Equal(new[] { "a1", "b1", "a2", "b2", "a3", "b3" }, Names(proposal.Heats[0]));
        Assert.Equal(10, proposal.Heats[1].Count);
    }

    // The Advice Notes' 16 boat example: heat A's DSQ goes below heat B's boats; its DNF and DNC
    // (11 points) and redress (7, by place) stay above them.
    [Fact]
    public void Propose_AdviceNotesSixteenBoats_Division()
    {
        var race = new[]
        {
            Heat("A1:1 A2:2 A3:3 A4:DSQ:17 A5:4 A6:5 A7:6 A8:7:RDG:7 A9:DNF:11 A10:DNC:11"),
            Heat("B5:11 B6:12 B7:DSQ:17 B8:13 B9:14 B10:15")
        };

        var proposal = HmsDivision.Propose(new DivisionRequest
        {
            Schedule = HmsSchedule.B4,
            Order = HmsDivision.RunOnOrder(race).Boats,
            PreferredHeats = 2
        });

        Assert.Equal(new[] { "A1", "A2", "A3", "A5", "A6", "A7" }, Names(proposal.Heats[0]));
        Assert.Equal(new[] { "A8", "A9", "A10", "B5", "B6", "B8", "B9", "B10", "A4", "B7" }, Names(proposal.Heats[1]));
        Assert.Empty(proposal.Withdrawn);
    }

    // HMS 1.3(b): B4 lowest heat with 8 or fewer boats able to sail.
    [Fact]
    public void Propose_FewAbleInLowestHeat_CandidatesWithdrawnAndRescheduled()
    {
        var order = Boats("a b c d e f g h i j k l m n o p x1 x2 x3 x4");

        var proposal = HmsDivision.Propose(new DivisionRequest
        {
            Schedule = HmsSchedule.B4,
            Order = order,
            PreferredHeats = 2,
            WithdrawalCandidates = Boats("x1 x2 x3 x4").ToList()
        });

        // 20 boats would be 8 and 12, with 8 able in the lowest heat; 16 boats are 6 and 10.
        Assert.True(proposal.WithdrawalRequired);
        Assert.Equal(new[] { "x1", "x2", "x3", "x4" }, Names(proposal.Withdrawn));
        Assert.Equal(new[] { 6, 10 }, proposal.Heats.Select(h => h.Count));
    }

    [Fact]
    public void Propose_EnoughAbleInLowestHeat_CandidatesStay()
    {
        var order = Boats("a b c d e f g h i j k l m n o p q x1");

        var proposal = HmsDivision.Propose(new DivisionRequest
        {
            Schedule = HmsSchedule.B4,
            Order = order,
            PreferredHeats = 2,
            WithdrawalCandidates = Boats("x1").ToList()
        });

        Assert.False(proposal.WithdrawalRequired);
        Assert.Empty(proposal.Withdrawn);
        Assert.Contains(Boat("x1"), proposal.Heats[1]);
    }

    // HMS 1.3(c): the race committee may withdraw them anyway; only candidates are withdrawn.
    [Fact]
    public void Propose_WithdrawGiven_OnlyThoseCandidates()
    {
        var proposal = HmsDivision.Propose(new DivisionRequest
        {
            Schedule = HmsSchedule.B4,
            Order = Boats("a b c d e f g h i j k l m n o p q x1"),
            WithdrawalCandidates = Boats("x1").ToList(),
            Withdraw = Boats("x1 a").ToList()
        });

        Assert.Equal(new[] { "x1" }, Names(proposal.Withdrawn));
        Assert.Equal(17, proposal.Heats.Sum(h => h.Count));
    }

    // HMS 1.3(f): returning boats join the lowest heat beyond the schedule.
    [Fact]
    public void Propose_Returning_AddedToTheLowestHeat()
    {
        var proposal = HmsDivision.Propose(new DivisionRequest
        {
            Schedule = HmsSchedule.B4,
            Order = Boats("a b c d e f g h i j k l m n o p"),
            PreferredHeats = 2,
            Returning = Boats("r").ToList()
        });

        Assert.Equal(new[] { 6, 11 }, proposal.Heats.Select(h => h.Count));
        Assert.Equal(Boat("r"), proposal.Heats[1][^1]);
    }

    [Fact]
    public void Propose_TooManyBoats_Problem()
    {
        var proposal = HmsDivision.Propose(new DivisionRequest
        {
            Schedule = HmsSchedule.B4,
            Order = Enumerable.Range(0, 85).Select(_ => Guid.NewGuid()).ToList()
        });

        Assert.Empty(proposal.Heats);
        Assert.Equal("Schedule B4 doesn't list 85 boats.", proposal.Problem);
    }

    // Two DNFs in heat A: HMS 1.5(a) decides, here b ahead.
    [Fact]
    public void RunOnOrder_EqualResults_TieBreakDecides()
    {
        var race = new[] { Heat("a:1 x:DNF:4 b:DNF:4"), Heat("c:4 d:5") };

        var order = HmsDivision.RunOnOrder(race, (p, q) => p == Boat("b") ? -1 : q == Boat("b") ? 1 : 0);

        Assert.Equal(new[] { "a", "b", "x", "c", "d" }, Names(order.Boats));
        Assert.Empty(order.Ties);
    }

    // B4, 16 boats, 2 heats: 6 and 10. Heat A's two DNFs are 6th and 7th, so one stays up.
    [Fact]
    public void Propose_TieSplitByAHeatBoundary_Reported()
    {
        var race = new[]
        {
            Heat("a1:1 a2:2 a3:3 a4:4 a5:5 x:DNF:8 y:DNF:8"),
            Heat("b1:8 b2:9 b3:10 b4:11 b5:12 b6:13 b7:14 b8:15 b9:16")
        };
        var order = HmsDivision.RunOnOrder(race);

        var proposal = HmsDivision.Propose(new DivisionRequest
        {
            Schedule = HmsSchedule.B4,
            Order = order.Boats,
            Ties = order.Ties,
            Heats = 2
        });

        Assert.Equal(new[] { "x", "y" }, Names(Assert.Single(order.Ties)));
        Assert.Equal("x", Names(proposal.Heats[0])[^1]);
        Assert.Equal(new[] { "x", "y" }, Names(Assert.Single(proposal.TiesAcrossHeats)));
    }

    // HMS 1.5(a): most first places, then the last race backwards; codes aren't places.
    [Fact]
    public void EventTieBreak_PlacesThenLastRace()
    {
        var records = new Dictionary<Guid, IReadOnlyList<(int? Place, decimal? Points)>>
        {
            [Boat("x")] = new (int?, decimal?)[] { (1, 1), (null, 20), (5, 5) },
            [Boat("y")] = new (int?, decimal?)[] { (2, 2), (1, 1), (5, 5) },
            [Boat("p")] = new (int?, decimal?)[] { (3, 3), (4, 4) },
            [Boat("q")] = new (int?, decimal?)[] { (4, 4), (3, 3) }
        };
        var compare = HmsDivision.EventTieBreak(records);

        Assert.True(compare(Boat("y"), Boat("x")) < 0);
        Assert.True(compare(Boat("q"), Boat("p")) < 0);
        Assert.Equal(0, compare(Boat("x"), Boat("x")));
    }

    // B4 lists 2 heats for 20 boats, not 3: keep as close to the race before as listed.
    [Fact]
    public void Propose_PreferredHeatsNotListed_Nearest()
    {
        var proposal = HmsDivision.Propose(new DivisionRequest
        {
            Schedule = HmsSchedule.B4,
            Order = Enumerable.Range(0, 20).Select(_ => Guid.NewGuid()).ToList(),
            PreferredHeats = 3
        });

        Assert.Equal(new[] { 8, 12 }, proposal.Heats.Select(h => h.Count));
    }
}
