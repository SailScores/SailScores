using System;
using System.Collections.Generic;
using System.Linq;
using SailScores.Api.Enumerations;
using SailScores.Core.Model;
using SailScores.Core.Scoring.RaceSets;
using Xunit;

namespace SailScores.Test.Unit.Core.Scoring.RaceSets;

// What the SHRS scorer pages read from RaceSets (titles, fleets, next heats) and SHRS Verify.
public class ShrsEventTests
{
    private readonly Dictionary<string, Guid> _boats = [];

    private Guid Boat(string name)
    {
        if (!_boats.TryGetValue(name, out var id))
        {
            id = Guid.NewGuid();
            _boats[name] = id;
        }
        return id;
    }

    private string Name(Guid id) => _boats.Single(kv => kv.Value == id).Key;

    // heats: "A:1 B:2 C:DNF" each, named by the names given (or 1, 2, 3).
    private RaceSet RaceSet(int number, RaceSetStage stage, params (string Name, string Results)[] heats) => new()
    {
        Id = Guid.NewGuid(),
        Number = number,
        Settings = new RaceSetSettings { HeatScoring = HeatScoring.Separately, Stage = stage },
        Races = heats.Select((h, i) => new Race
        {
            Id = Guid.NewGuid(),
            StartName = h.Name,
            StartRank = stage == RaceSetStage.Final ? ShrsFinals.FleetNames.ToList().IndexOf(h.Name) + 1 : i + 1,
            State = String.IsNullOrWhiteSpace(h.Results) ? RaceState.Scheduled : RaceState.Raced,
            Scores = (h.Results ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(entry =>
            {
                var parts = entry.Split(':');
                return new Score
                {
                    CompetitorId = Boat(parts[0]),
                    Place = Int32.TryParse(parts[1], out var place) ? place : null,
                    Code = Int32.TryParse(parts[1], out _) ? null : parts[1]
                };
            }).ToList()
        }).ToList()
    };

    private RaceSet Qualifying(int number, params string[] heats) =>
        RaceSet(number, RaceSetStage.Qualifying, heats.Select((h, i) => ((i + 1).ToString(), h)).ToArray());

    private RaceSet Final(int number, params (string Fleet, string Results)[] fleets) =>
        RaceSet(number, RaceSetStage.Final, fleets);

    [Fact]
    public void Title_QualifyingAndFinals_NumberedWithinTheirStage()
    {
        var raceSets = new List<RaceSet>
        {
            Qualifying(1, "A:1"), Qualifying(2, "A:1"), Final(3, ("Gold", "A:1")), Final(4, ("Gold", ""))
        };

        Assert.Equal(new[] { "Race 1", "Race 2", "Final 1", "Final 2" },
            raceSets.Select(rs => ShrsEvent.Title(raceSets, rs, "Race")));
    }

    [Fact]
    public void Fleets_FinalsRaceSets_GoldFirstWithRacesEachSailed()
    {
        var raceSets = new List<RaceSet>
        {
            Qualifying(1, "A:1 B:2", "C:1 D:2"),
            Final(2, ("Gold", "A:1 C:2"), ("Silver", "B:1 D:2")),
            Final(3, ("Gold", "C:1 A:2"))
        };

        var fleets = ShrsEvent.Fleets(raceSets);

        Assert.Equal(new[] { ("Gold", 1, 2), ("Silver", 2, 1) }, fleets.Select(f => (f.Name, f.Rank, f.Races)));
    }

    [Fact]
    public void QualifyingHeatCount_FirstRaceFromBoatsLaterFromTheRaceBefore()
    {
        Assert.Equal(3, ShrsEvent.QualifyingHeatCount([], 41));
        Assert.Equal(1, ShrsEvent.QualifyingHeatCount([], 0));
        Assert.Equal(2, ShrsEvent.QualifyingHeatCount([Qualifying(1, "A:1", "B:1")], 41));
    }

    [Fact]
    public void NextHeats_TwoHeats_WinnerStaysSecondMovesAndCodesLast()
    {
        var heat = Qualifying(1, "B:2 C:DNF A:1 D:3").Races[0];

        var next = ShrsEvent.NextHeats(heat, 2, Name);

        // Heat 1: 1st stays in 1, 2nd to 2, 3rd to 1, 4th (DNF) to 2.
        Assert.Equal(new[] { ("A", 1, "1", 1), ("B", 2, "2", 2), ("D", 3, "3", 1), ("C", 4, "DNF", 2) },
            next.Select(n => (n.SailNumber, n.Position, n.Place, n.Heat)));
    }

    [Fact]
    public void NextHeats_NoResults_Empty()
    {
        Assert.Empty(ShrsEvent.NextHeats(Qualifying(1, "").Races[0], 2, Name));
    }

    [Fact]
    public void Verify_BoatInTwoHeats_Problem()
    {
        var raceSets = new List<RaceSet> { Qualifying(1, "A:1 B:2", "A:1 C:2") };

        var checks = ShrsVerifier.Verify(raceSets, _boats.Values, "Heat", Name)[raceSets[0].Id];

        Assert.Contains(checks, c => c.IsProblem && c.Message.StartsWith("A has results in Heat 1 and Heat 2"));
    }

    [Fact]
    public void Verify_HeatsMoreThanOneApart_Note()
    {
        var raceSets = new List<RaceSet> { Qualifying(1, "A:1 B:2 C:3 D:4", "E:1 F:2") };

        var checks = ShrsVerifier.Verify(raceSets, _boats.Values, "Heat", Name)[raceSets[0].Id];

        var note = Assert.Single(checks);
        Assert.False(note.IsProblem);
        Assert.Contains("4 and 2 boats", note.Message);
    }

    [Fact]
    public void Verify_IncompleteQualifyingRaceOnceFinalsHaveResults_NoteThatItDoesntCount()
    {
        var raceSets = new List<RaceSet>
        {
            Qualifying(1, "A:1 B:2", "C:1 D:2"),
            Qualifying(2, "A:1 C:2", ""),
            Final(3, ("Gold", "A:1 C:2"), ("Silver", "B:1 D:2"))
        };

        var checks = ShrsVerifier.Verify(raceSets, _boats.Values, "Heat", Name);

        Assert.Contains(checks[raceSets[1].Id], c => c.Message.Contains("doesn't count"));
        Assert.DoesNotContain(checks[raceSets[0].Id], c => c.Message.Contains("doesn't count"));
    }

    [Fact]
    public void Verify_FinalsBoatChangesFleet_Problem()
    {
        var raceSets = new List<RaceSet>
        {
            Qualifying(1, "A:1 B:2", "C:1 D:2"),
            Final(2, ("Gold", "A:1 C:2"), ("Silver", "B:1 D:2")),
            Final(3, ("Gold", "A:1 B:2"), ("Silver", "C:1 D:2"))
        };

        var checks = ShrsVerifier.Verify(raceSets, _boats.Values, "Heat", Name);

        Assert.Empty(checks[raceSets[1].Id]);
        var problem = Assert.Single(checks[raceSets[2].Id]);
        Assert.True(problem.IsProblem);
        Assert.Contains("B sailed in Silver in Final 1 but in Gold here", problem.Message);
        Assert.Contains("C sailed in Gold in Final 1 but in Silver here", problem.Message);
    }

    [Fact]
    public void Verify_FinalsFleetLargerThanTheOneAbove_Note()
    {
        var raceSets = new List<RaceSet>
        {
            Qualifying(1, "A:1 B:2 C:3", "D:1 E:2"),
            Final(2, ("Gold", "A:1 B:2"), ("Silver", "C:1 D:2 E:3"))
        };

        var checks = ShrsVerifier.Verify(raceSets, _boats.Values, "Heat", Name)[raceSets[1].Id];

        Assert.Contains(checks, c => !c.IsProblem && c.Message.Contains("2 in Gold and 3 in Silver"));
    }

    [Fact]
    public void Verify_ScheduledInFleetWithoutResult_Problem()
    {
        var final = Final(2, ("Gold", "A:1"));
        var raceSets = new List<RaceSet> { Qualifying(1, "A:1 B:2"), final };
        var entries = new Dictionary<Guid, IList<RaceEntry>>
        {
            [final.Races[0].Id] = [new RaceEntry { CompetitorId = Boat("A") }, new RaceEntry { CompetitorId = Boat("B") }]
        };

        var checks = ShrsVerifier.Verify(raceSets, _boats.Values, "Heat", Name, entries: entries)[final.Id];

        Assert.Contains(checks, c => c.IsProblem && c.Message.StartsWith("B is in Gold but has no result in it"));
    }

    [Fact]
    public void Verify_FinalsBoatInTwoFleets_Problem()
    {
        var raceSets = new List<RaceSet>
        {
            Qualifying(1, "A:1 B:2", "C:1 D:2"),
            Final(2, ("Gold", "A:1 B:2"), ("Silver", "A:1 C:2 D:3"))
        };

        var checks = ShrsVerifier.Verify(raceSets, _boats.Values, "Heat", Name)[raceSets[1].Id];

        Assert.Contains(checks, c => c.IsProblem
            && c.Message == "A has results in Gold and Silver. Each boat sails in one finals fleet.");
    }

    [Fact]
    public void Verify_FinalsFleetWaiting_Note()
    {
        var raceSets = new List<RaceSet>
        {
            Qualifying(1, "A:1 B:2", "C:1 D:2"),
            Final(2, ("Gold", "A:1 B:2"), ("Silver", ""))
        };

        var check = Assert.Single(ShrsVerifier.Verify(raceSets, _boats.Values, "Heat", Name)[raceSets[1].Id]);

        Assert.False(check.IsProblem);
        Assert.Equal("Silver has no results yet.", check.Message);
    }

    // Every finals check at once, to pin each message and their order: problems first.
    [Fact]
    public void Verify_FinalsWithSeveralFindings_ProblemsThenNotes()
    {
        var final2 = Final(3, ("Gold", "A:1 B:2 D:3"), ("Silver", "D:1"), ("Bronze", ""));
        var raceSets = new List<RaceSet>
        {
            Qualifying(1, "A:1 B:2", "C:1 D:2"),
            Final(2, ("Gold", "A:1 C:2"), ("Silver", "B:1 D:2")),
            final2
        };
        var entries = new Dictionary<Guid, IList<RaceEntry>>
        {
            [final2.Races[0].Id] = [new RaceEntry { CompetitorId = Boat("A") }, new RaceEntry { CompetitorId = Boat("C") }]
        };

        var checks = ShrsVerifier.Verify(raceSets, _boats.Values, "Heat", Name, new RaceSetLimits(5, 2, 84), entries)[final2.Id];

        Assert.Equal(new[]
        {
            (true, "D has results in Gold and Silver. Each boat sails in one finals fleet."),
            (true, "B sailed in Silver in Final 1 but in Gold here. A boat stays in its finals fleet."),
            (true, "C is in Gold but has no result in it. Enter DNC for a boat that didn't start."),
            (false, "Gold has 3 boats; the rules allow 2 a heat."),
            (false, "Bronze has no results yet.")
        }, checks.Select(c => (c.IsProblem, c.Message)));
    }
}
