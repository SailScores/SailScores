using System;
using System.Collections.Generic;
using System.Linq;
using SailScores.Api.Enumerations;
using SailScores.Core.FlatModel;
using SailScores.Core.Model;
using SailScores.Core.Scoring.RaceSets;
using Xunit;

namespace SailScores.Test.Unit.Core.Scoring.RaceSets;

// HMS 3.2, 3.6 and 1.5(a): the boats moving up from a heat, ties at the promotion boundary
// included. A heat is written "a:1 b:2 c:3:TIE d:DNF": boat, place, then a code.
public class HmsPromotionTests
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

    private List<Score> Heat(string results) =>
        results.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(result =>
        {
            var parts = result.Split(':');
            var place = int.TryParse(parts[1], out var p) ? p : (int?)null;
            var code = place == null ? parts[1] : parts.Length > 2 ? parts[2] : null;
            return new Score { CompetitorId = Boat(parts[0]), Place = place, Code = code };
        }).ToList();

    // A tie-break from an order of boats, best first; boats in the same string are still tied.
    private Comparison<Guid> TieBreak(params string[] order) => (x, y) =>
    {
        int Rank(Guid id) => Array.FindIndex(order, o => o.Split(',').Contains(_boats.Single(kv => kv.Value == id).Key)) is int i and >= 0
            ? i
            : order.Length;
        return Rank(x).CompareTo(Rank(y));
    };

    [Fact]
    public void MovingUp_NoTies_FirstFinishers()
    {
        var result = HmsPromotion.MovingUp(Heat("a:1 b:2 c:3 d:4 e:5"), 4);

        Assert.Equal(["a", "b", "c", "d"], Names(result.MovingUp));
        Assert.True(result.IsDecided);
        Assert.Empty(result.UpOnTieBreak);
    }

    [Fact]
    public void MovingUp_CodeInTheFirstPlaces_NextFinisherMovesUp()
    {
        var result = HmsPromotion.MovingUp(Heat("a:1 b:DNF c:2 d:3 e:4 f:5"), 4);

        Assert.Equal(["a", "c", "d", "e"], Names(result.MovingUp));
    }

    // A TIE boat is a finisher: before, a code meant it couldn't move up.
    [Fact]
    public void MovingUp_TieInsideThePromotionPlaces_BothMoveUp()
    {
        var result = HmsPromotion.MovingUp(Heat("a:1 b:2 c:3:TIE d:4 e:5"), 4);

        Assert.Equal(["a", "b", "c", "d"], Names(result.MovingUp));
        Assert.True(result.IsDecided);
    }

    [Fact]
    public void MovingUp_TieCodeAcrossTheBoundary_TieBreakDecides()
    {
        var result = HmsPromotion.MovingUp(Heat("a:1 b:2 c:3 d:4 e:5:TIE f:6"), 4, tieBreak: TieBreak("e", "d"));

        Assert.Equal(["a", "b", "c", "e"], Names(result.MovingUp));
        Assert.Equal(["e"], Names(result.UpOnTieBreak));
        Assert.True(result.IsDecided);
    }

    [Fact]
    public void MovingUp_SamePlaceAcrossTheBoundary_TieBreakDecides()
    {
        var result = HmsPromotion.MovingUp(Heat("a:1 b:2 c:3 d:4 e:4 f:6"), 4, tieBreak: TieBreak("e", "d"));

        Assert.Equal(["a", "b", "c", "e"], Names(result.MovingUp));
    }

    [Fact]
    public void MovingUp_TieBreakCantSeparate_LeftToTheRaceOfficer()
    {
        var result = HmsPromotion.MovingUp(Heat("a:1 b:2 c:3 d:4 e:5:TIE f:6"), 4, tieBreak: TieBreak("d,e"));

        Assert.Equal(["a", "b", "c"], Names(result.MovingUp));
        Assert.Equal(["d", "e"], Names(result.Tied));
        Assert.Equal(1, result.TiedPlaces);
        Assert.False(result.IsDecided);
        Assert.True(result.MayMoveUp(Boat("e")));
        Assert.False(result.MayMoveUp(Boat("f")));
    }

    // Without a tie-break (Race 2, after Race 1 in heats), every split dead heat is undecided.
    [Fact]
    public void MovingUp_NoTieBreak_SplitDeadHeatUndecided()
    {
        var result = HmsPromotion.MovingUp(Heat("a:1 b:2 c:3 d:4 e:5:TIE"), 4);

        Assert.Equal(["d", "e"], Names(result.Tied));
        Assert.Equal(1, result.TiedPlaces);
    }

    // Three tied for third with four moving up: two of them move up.
    [Fact]
    public void MovingUp_ThreeWayTieForThird_TieBreakOrdersAll()
    {
        var heat = Heat("a:1 b:2 c:3 d:4:TIE e:5:TIE f:6");

        var result = HmsPromotion.MovingUp(heat, 4, tieBreak: TieBreak("e", "c", "d"));

        Assert.Equal(["a", "b", "e", "c"], Names(result.MovingUp));
        Assert.Equal(["e", "c"], Names(result.UpOnTieBreak));
    }

    // The tie-break puts one ahead, and the other two are still tied for the last place.
    [Fact]
    public void MovingUp_ThreeWayTiePartlyBroken_RestUndecided()
    {
        var heat = Heat("a:1 b:2 c:3 d:4:TIE e:5:TIE f:6");

        var result = HmsPromotion.MovingUp(heat, 4, tieBreak: TieBreak("e", "c,d"));

        Assert.Equal(["a", "b", "e"], Names(result.MovingUp));
        Assert.Equal(["c", "d"], Names(result.Tied));
        Assert.Equal(1, result.TiedPlaces);
    }

    [Fact]
    public void MovingUp_TieJustBelowTheBoundary_NotATie()
    {
        var heat = Heat("a:1 b:2 c:3 d:4 e:5 f:6:TIE");

        Assert.False(HmsPromotion.SplitsADeadHeat(heat, 4));
        Assert.Equal(["a", "b", "c", "d"], Names(HmsPromotion.MovingUp(heat, 4).MovingUp));
    }

    [Fact]
    public void SplitsADeadHeat_TieAcrossTheBoundary_True()
    {
        Assert.True(HmsPromotion.SplitsADeadHeat(Heat("a:1 b:2 c:3 d:4 e:5:TIE"), 4));
        Assert.False(HmsPromotion.SplitsADeadHeat(Heat("a:1 b:2 c:3:TIE d:4 e:5"), 4));
    }

    // A club may name its tie code differently; the scoring system's formula decides.
    [Fact]
    public void MovingUp_OtherTieCodeName_UsesIsTieCode()
    {
        var result = HmsPromotion.MovingUp(Heat("a:1 b:2:DH c:3"), 1, code => code == "DH");

        Assert.Empty(result.MovingUp);
        Assert.Equal(["a", "b"], Names(result.Tied));
        Assert.Equal(1, result.TiedPlaces);
        var named = HmsPromotion.MovingUp(Heat("a:1 b:2:DH c:3"), 1, code => code == "DH", TieBreak("b", "a"));
        Assert.Equal(["b"], Names(named.MovingUp));
        // DH isn't TIE by default: b is a coded boat, so c moves up after a.
        Assert.Equal(["a", "c"], Names(HmsPromotion.MovingUp(Heat("a:1 b:2:DH c:3"), 2).MovingUp));
    }

    [Fact]
    public void Ranks_TiedBoatsShareARank()
    {
        Boat("a");
        Boat("b");
        Boat("c");

        var ranks = HmsPromotion.Ranks([Boat("c"), Boat("a"), Boat("b")], TieBreak("b", "a,c"));

        Assert.Equal(0, ranks[Boat("b")]);
        Assert.Equal(1, ranks[Boat("a")]);
        Assert.Equal(1, ranks[Boat("c")]);
    }

    // Race 1 with heats is left out (HMS 1.5(c)); later races before this one count.
    [Fact]
    public void Records_RaceOneWithHeatsLeftOut_EarlierRunOnRacesCounted()
    {
        RaceSet Set(int number, int heats) => new()
        {
            Id = Guid.NewGuid(),
            Number = number,
            Races = Enumerable.Range(0, heats).Select(i => new Race
            {
                StartRank = i + 1,
                State = RaceState.Raced,
                Scores = [new Score { CompetitorId = Boat("a"), Place = 1 }]
            }).ToList()
        };
        var race1 = Set(1, 2);
        var race2 = Set(2, 2);
        var race3 = Set(3, 2);
        var results = new FlatResults
        {
            CalculatedScores =
            [
                new FlatSeriesScore
                {
                    CompetitorId = Boat("a"),
                    Scores =
                    [
                        new FlatCalculatedScore { RaceId = race1.Id, Place = 1, ScoreValue = 1 },
                        new FlatCalculatedScore { RaceId = race2.Id, Place = 3, ScoreValue = 3 },
                        new FlatCalculatedScore { RaceId = race3.Id, Code = "DNF", ScoreValue = 9 }
                    ]
                }
            ]
        };

        var forRace3 = HmsPromotion.Records(results, [race1, race2, race3], 3);
        var forRace2 = HmsPromotion.Records(results, [race1, race2, race3], 2);

        var record = Assert.Single(forRace3[Boat("a")]);
        Assert.Equal(3, record.Place);
        Assert.Equal(3m, record.Points);
        Assert.Empty(forRace2[Boat("a")]);
    }

    // A code counts as the place its whole points stand for; TIE keeps the place, and points
    // that aren't whole (redress) aren't a place.
    [Fact]
    public void Records_Codes_CountAsThePlaceTheyScore()
    {
        var sets = Enumerable.Range(2, 4).Select(n => new RaceSet
        {
            Id = Guid.NewGuid(),
            Number = n,
            Races = [new Race { StartRank = 1, State = RaceState.Raced,
                Scores = [new Score { CompetitorId = Boat("a"), Place = 1 }] }]
        }).ToList();
        var results = new FlatResults
        {
            CalculatedScores =
            [
                new FlatSeriesScore
                {
                    CompetitorId = Boat("a"),
                    Scores =
                    [
                        new FlatCalculatedScore { RaceId = sets[0].Id, Code = "DNC", ScoreValue = 4 },
                        new FlatCalculatedScore { RaceId = sets[1].Id, Code = "TIE", Place = 2, ScoreValue = 2.5m },
                        new FlatCalculatedScore { RaceId = sets[2].Id, Code = "RDG", ScoreValue = 1.5m },
                        new FlatCalculatedScore { RaceId = sets[3].Id, Place = 3, ScoreValue = 3 }
                    ]
                }
            ]
        };

        var records = HmsPromotion.Records(results, sets, 6)[Boat("a")];

        Assert.Equal(new int?[] { 4, 2, null, 3 }, records.Select(r => r.Place));
    }
}
