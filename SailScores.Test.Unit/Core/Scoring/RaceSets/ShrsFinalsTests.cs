using System;
using System.Collections.Generic;
using System.Linq;
using SailScores.Core.Scoring.RaceSets;
using Xunit;

namespace SailScores.Test.Unit.Core.Scoring.RaceSets;

// SHRS Final Series fleets (4.1–4.3; docs/ScoringSystems/Shrs2026.md).
public class ShrsFinalsTests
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

    // "3 1 5": the boat's scores in races 1, 2, 3, all in heat 1.
    private Dictionary<Guid, IReadOnlyList<ShrsRaceScore>> Records(params (string Name, string Scores)[] boats) =>
        boats.ToDictionary(
            b => Boat(b.Name),
            b => (IReadOnlyList<ShrsRaceScore>)b.Scores.Split(' ')
                .Select((s, i) => new ShrsRaceScore(i + 1, "1", decimal.Parse(s), false))
                .ToList());

    [Theory]
    [InlineData(41, 3, "14 14 13")]
    [InlineData(40, 3, "14 13 13")]
    [InlineData(10, 4, "3 3 2 2")]
    [InlineData(20, 1, "20")]
    public void FleetSizes_Boats_EqualAndNoneLargerThanTheFleetAbove(int boats, int fleets, string sizes)
    {
        Assert.Equal(sizes, string.Join(" ", ShrsFinals.FleetSizes(boats, fleets)));
    }

    [Theory]
    [InlineData(5, 1, 1)]
    [InlineData(6, 1, 2)]
    [InlineData(7, 1, 2)]
    [InlineData(8, 2, 2)]
    [InlineData(4, 1, 1)]
    public void DivisionDiscards_CompletedRaces_OneMoreAtSixAndSeven(int races, int seriesDiscards, int expected)
    {
        Assert.Equal(expected, ShrsFinals.DivisionDiscards(races, seriesDiscards));
    }

    [Theory]
    [InlineData(1, "Gold")]
    [InlineData(4, "Copper")]
    [InlineData(5, "Alloy")]
    [InlineData(6, "Fleet 6")]
    public void FleetName_Rank_SHRSNames(int rank, string name)
    {
        Assert.Equal(name, ShrsFinals.FleetName(rank));
    }

    [Fact]
    public void Rank_TemporaryDiscard_CanChangeTheOrder()
    {
        var records = Records(("A", "1 1 1 1 9 9"), ("B", "2 2 2 2 2 2"));

        // One discard: A 13, B 10. Two (4.3 with six races): A 4, B 8.
        Assert.Equal(["B", "A"], Names(ShrsFinals.Rank(records, 1, multipleHeats: true).Boats));
        Assert.Equal(["A", "B"], Names(ShrsFinals.Rank(records, 2, multipleHeats: true).Boats));
    }

    [Fact]
    public void Rank_ScoreThatCannotBeExcluded_IsKept()
    {
        var records = Records(("A", "1 1 1 1 1 21"), ("B", "3 3 3 3 3 3"));
        var keep = new Dictionary<Guid, IReadOnlySet<int>> { [Boat("A")] = new HashSet<int> { 6 } };

        var ranking = ShrsFinals.Rank(records, 1, true, keep);

        // A's DNE (21) stays: A 1+1+1+1+21 = 25 with a 1 excluded; B 15.
        Assert.Equal(25m, ranking.Totals[Boat("A")]);
        Assert.Equal(["B", "A"], Names(ranking.Boats));
    }

    [Fact]
    public void Rank_EqualTotals_TieBrokenBySHRSTies()
    {
        var records = Records(("A", "2 2 2"), ("B", "1 3 2"));

        var ranking = ShrsFinals.Rank(records, 0, true);

        Assert.Equal(["B", "A"], Names(ranking.Boats));
        Assert.Empty(ranking.Ties);
    }

    [Fact]
    public void Divide_TenBoatsThreeFleets_ByRanking()
    {
        var proposal = ShrsFinals.Divide(Boats("A B C D E F G H I J"), 3);

        Assert.Equal(["A", "B", "C", "D"], Names(proposal.Fleets[0]));
        Assert.Equal(["E", "F", "G"], Names(proposal.Fleets[1]));
        Assert.Equal(["H", "I", "J"], Names(proposal.Fleets[2]));
    }

    [Fact]
    public void Divide_WithdrawnBoats_GoToTheLowestFleet()
    {
        // B was ranked second but is withdrawn.
        var proposal = ShrsFinals.Divide(Boats("A B C D E F"), 2, withdrawn: Boats("B"));

        Assert.Equal(["A", "C", "D"], Names(proposal.Fleets[0]));
        Assert.Equal(["E", "F", "B"], Names(proposal.Fleets[1]));
    }

    [Fact]
    public void Divide_MoreWithdrawnThanTheLowestFleetHolds_Problem()
    {
        var proposal = ShrsFinals.Divide(Boats("A B C D"), 2, withdrawn: Boats("B C D"));

        Assert.Empty(proposal.Fleets);
        Assert.Contains("fewer fleets", proposal.Problem);
    }

    [Fact]
    public void Divide_TieAcrossAFleetBoundary_Reported()
    {
        var proposal = ShrsFinals.Divide(Boats("A B C D"), 2, ties: [Boats("B C")]);

        var tie = Assert.Single(proposal.TiesAcrossFleets);
        Assert.Equal(["B", "C"], Names(tie));
    }

    [Fact]
    public void Divide_TieWithinAFleet_NotReported()
    {
        var proposal = ShrsFinals.Divide(Boats("A B C D"), 2, ties: [Boats("A B")]);

        Assert.Empty(proposal.TiesAcrossFleets);
    }
}
