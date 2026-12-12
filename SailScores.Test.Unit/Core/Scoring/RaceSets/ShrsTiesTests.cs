using System;
using System.Collections.Generic;
using System.Linq;
using SailScores.Core.Scoring.RaceSets;
using Xunit;

namespace SailScores.Test.Unit.Core.Scoring.RaceSets;

// SHRS 5.7 tie-break (docs/ScoringSystems/Shrs2026.md). Each boat's record is written
// "1:2:5 2:1:3x": race 1 in heat 2 scoring 5, race 2 in heat 1 scoring 3 (x: excluded).
public class ShrsTiesTests
{
    private readonly Dictionary<string, Guid> _boats = new();
    private readonly Dictionary<Guid, IReadOnlyList<ShrsRaceScore>> _records = new();

    private Guid Boat(string name)
    {
        if (!_boats.TryGetValue(name, out var id))
        {
            id = Guid.NewGuid();
            _boats[name] = id;
        }
        return id;
    }

    private void Record(string name, string races)
    {
        _records[Boat(name)] = races.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(r =>
        {
            var p = r.Split(':');
            bool excluded = p[2].EndsWith('x');
            return new ShrsRaceScore(int.Parse(p[0]), p[1], decimal.Parse(p[2].TrimEnd('x')), excluded);
        }).ToList();
    }

    private string Order(bool multipleHeats, params string[] names)
    {
        var groups = ShrsTies.Order(names.Select(Boat).ToList(), _records, multipleHeats);
        return string.Join(" | ", groups.Select(g =>
            string.Join(" ", g.Select(id => _boats.Single(kv => kv.Value == id).Key))));
    }

    [Fact]
    public void Order_SingleHeat_A81LeavesOutExcludedScores()
    {
        // Counted scores: A 2, 3; B 1, 4. A8.1: B's best (1) wins. A's excluded 1 isn't used.
        Record("A", "1:1:1x 2:1:2 3:1:3");
        Record("B", "1:1:4 2:1:1 3:1:9x");

        Assert.Equal("B | A", Order(false, "A", "B"));
    }

    [Fact]
    public void Order_SingleHeat_A82WhenA81Ties()
    {
        Record("A", "1:1:1 2:1:2");
        Record("B", "1:1:2 2:1:1");

        Assert.Equal("B | A", Order(false, "A", "B"));
    }

    [Fact]
    public void Order_MultipleHeats_OnlyRacesInTheSameHeatAndExcludedScoresUsed()
    {
        // Same heat only in races 2 and 3. There A has 1 (excluded) and 6; B has 2 and 5.
        // A8.1 with excluded scores: A's 1 beats B's 2. Over every race B would win (race 1).
        Record("A", "1:1:9 2:1:1x 3:2:6");
        Record("B", "1:2:1 2:1:2 3:2:5");

        Assert.Equal("A | B", Order(true, "A", "B"));
    }

    [Fact]
    public void Order_MultipleHeatsNeverMet_A8Unmodified()
    {
        // Never in the same heat: A8.1 leaves out excluded scores (A's 1), so B's 2 wins.
        Record("A", "1:1:1x 2:1:3 3:2:5");
        Record("B", "1:2:2 2:2:3 3:1:9x");

        Assert.Equal("B | A", Order(true, "A", "B"));
    }

    [Fact]
    public void Order_ThreeTied_HighestPlaceFirstThenTheRuleAgainForTheRest()
    {
        // All three in heat 1 only in race 1: A 1, B 3, C 3, so A is first. B and C were also in
        // heat 2 together in race 2, where B beat C.
        Record("A", "1:1:1 2:1:4 3:1:9");
        Record("B", "1:1:3 2:2:2 3:3:9");
        Record("C", "1:1:3 2:2:4 3:2:7");

        Assert.Equal("A | B | C", Order(true, "A", "B", "C"));
    }

    [Fact]
    public void Order_IdenticalScoresInTheSameRaces_TieStands()
    {
        Record("A", "1:1:2 2:1:3");
        Record("B", "1:1:2 2:1:3");

        Assert.Single(ShrsTies.Order([Boat("A"), Boat("B")], _records, true));
    }

    [Fact]
    public void SameHeatRaces_FinalsFleetCounts()
    {
        Record("A", "1:1:1 2:Gold:3");
        Record("B", "1:2:1 2:Gold:4");

        Assert.Equal([2], ShrsTies.SameHeatRaces([Boat("A"), Boat("B")], _records));
    }
}
