using System;
using System.Collections.Generic;
using System.Linq;
using SailScores.Api.Enumerations;
using SailScores.Core.Model;
using SailScores.Core.Scoring.RaceSets;
using Xunit;

namespace SailScores.Test.Unit.Core.Scoring;

// HMS Verify (docs/ScoringSystems/Hms2022.md): heats written as "A1:1 B1:2 C:DSQ D:3:TIE", boats
// named by their sail numbers.
public class RaceSetVerifierTests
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

    private string Name(Guid id) => _boats.Single(kv => kv.Value == id).Key;

    private RaceSet RaceSet(HeatScoring heatScoring, params string[] heats) => new()
    {
        Number = heatScoring == HeatScoring.Separately ? 1 : 2,
        Settings = new RaceSetSettings { HeatScoring = heatScoring },
        Races = heats.Select((heat, i) => new Race
        {
            StartName = ((char)('A' + i)).ToString(),
            StartRank = i + 1,
            State = heat.Length == 0 ? RaceState.Scheduled : RaceState.Raced,
            Scores = heat.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(result =>
            {
                var parts = result.Split(':');
                var place = int.TryParse(parts[1], out var p) ? p : (int?)null;
                var code = place == null ? parts[1] : parts.Length > 2 ? parts[2] : null;
                return new Score { CompetitorId = Boat(parts[0]), Place = place, Code = code };
            }).ToList()
        }).ToList()
    };

    private IReadOnlyList<RaceSetCheck> Verify(RaceSet raceSet, int promoteCount = 2, params string[] eventBoats) =>
        RaceSetVerifier.Verify(raceSet, eventBoats.Select(Boat), promoteCount, "Heat", Name);

    [Fact]
    public void Verify_RunOnAsExpected_NothingToCheck()
    {
        var raceSet = RaceSet(HeatScoring.RunOn, "a:1 x:2 b:3 y:4", "x:1 y:2 c:3 d:DNF");

        Assert.Empty(Verify(raceSet, 2, "a", "b", "c", "d", "x", "y"));
    }

    [Fact]
    public void Verify_EventBoatWithNoResult_ProblemDncInTheLowestHeat()
    {
        var raceSet = RaceSet(HeatScoring.Separately, "a:1 b:2", "c:1");

        var check = Assert.Single(Verify(raceSet, 2, "a", "b", "c", "d", "e"));

        Assert.True(check.IsProblem);
        Assert.Equal("d and e have no result in this race.", check.Message);
    }

    // Boats may still be in the heat to sail.
    [Fact]
    public void Verify_HeatStillToSail_NoteOnlyAndNoMissingBoats()
    {
        var raceSet = RaceSet(HeatScoring.RunOn, "", "c:1 d:2 e:3");

        var check = Assert.Single(Verify(raceSet, 2, "a", "b", "c", "d", "e"));

        Assert.False(check.IsProblem);
        Assert.Equal("Heat A has no results yet.", check.Message);
    }

    [Fact]
    public void Verify_Separately_BoatInTwoHeats_Problem()
    {
        var raceSet = RaceSet(HeatScoring.Separately, "a:1 b:2", "b:1 c:2");

        var check = Assert.Single(Verify(raceSet, 2, "a", "b", "c"));

        Assert.True(check.IsProblem);
        Assert.Equal("b has results in Heat A and Heat B. In this race each boat sails one heat.", check.Message);
    }

    [Fact]
    public void Verify_RunOn_BoatSkipsAHeat_Problem()
    {
        var raceSet = RaceSet(HeatScoring.RunOn, "a:1 e:2", "b:1", "e:1");

        var checks = Verify(raceSet, 1, "a", "b", "e");

        Assert.Contains(checks, c => c.IsProblem && c.Message == "e has results in Heat A and Heat C but not Heat B.");
    }

    // Redress or a re-promotion after a penalty: worth a look, not wrong.
    [Fact]
    public void Verify_RunOn_DifferentBoatsMovedUp_Notes()
    {
        var raceSet = RaceSet(HeatScoring.RunOn, "a:1 x:2 z:3", "x:1 y:2 z:3");

        var checks = Verify(raceSet, 2, "a", "x", "y", "z");

        Assert.All(checks, c => Assert.False(c.IsProblem));
        Assert.Equal(new[]
        {
            "z moved up from Heat B to Heat A without finishing in its first 2.",
            "y finished in the first 2 of Heat B but has no result in Heat A."
        }, checks.Select(c => c.Message));
    }

    // A penalized boat doesn't move up; the next finisher does.
    [Fact]
    public void Verify_RunOn_CodeInTheFirstPlaces_NextFinisherMovesUp()
    {
        var raceSet = RaceSet(HeatScoring.RunOn, "a:1 y:2 z:3", "x:DSQ y:2 z:3 w:4");

        Assert.Empty(Verify(raceSet, 2, "a", "w", "x", "y", "z"));
    }

    // A TIE boat is a finisher; tied inside the promotion places, both move up.
    [Fact]
    public void Verify_RunOn_TieInsideThePromotionPlaces_NothingToCheck()
    {
        var raceSet = RaceSet(HeatScoring.RunOn, "a:1 x:2 y:3", "x:1 y:2:TIE c:3");

        Assert.Empty(Verify(raceSet, 2, "a", "c", "x", "y"));
    }

    // Tied for the last place moving up, and no tie-break: either may move up.
    [Fact]
    public void Verify_RunOn_UndecidedTieOneMovedUp_NothingToCheck()
    {
        var raceSet = RaceSet(HeatScoring.RunOn, "a:1 x:2 y:3", "x:1 y:2 z:3:TIE c:4");

        Assert.Empty(Verify(raceSet, 2, "a", "c", "x", "y", "z"));
    }

    [Fact]
    public void Verify_RunOn_UndecidedTieBothMovedUp_Note()
    {
        var raceSet = RaceSet(HeatScoring.RunOn, "a:1 x:2 y:3 z:4", "x:1 y:2 z:3:TIE c:4");

        var check = Assert.Single(Verify(raceSet, 2, "a", "c", "x", "y", "z"));

        Assert.False(check.IsProblem);
        Assert.Equal("y and z are tied for the last place moving up from Heat B to Heat A, and the tie-break "
            + "doesn't separate them. 1 of them should sail in Heat A; 2 have a result in it.", check.Message);
    }

    [Fact]
    public void Verify_RunOn_UndecidedTieHeatAboveToSail_NoteToDecide()
    {
        var raceSet = RaceSet(HeatScoring.RunOn, "", "x:1 y:2 z:3:TIE c:4");

        var checks = Verify(raceSet, 2, "c", "x", "y", "z");

        Assert.Contains(checks, c => c.Message == "y and z are tied for the last place moving up from Heat B to "
            + "Heat A, and the tie-break doesn't separate them. The race officer decides which (a coin toss, "
            + "HMS 1.5(a)) before Heat A starts.");
    }

    // The tie-break put z ahead, but y moved up.
    [Fact]
    public void Verify_RunOn_TieBreakDecidedOtherBoatMovedUp_Notes()
    {
        var raceSet = RaceSet(HeatScoring.RunOn, "a:1 x:2 y:3", "x:1 y:2 z:3:TIE c:4");
        var zFirst = HmsPromotion.MovingUp(raceSet.Races[1].Scores, 2,
            tieBreak: (p, q) => (p == Boat("z") ? 0 : 1).CompareTo(q == Boat("z") ? 0 : 1));

        var checks = RaceSetVerifier.Verify(raceSet, new[] { "a", "c", "x", "y", "z" }.Select(Boat), 2, "Heat",
            Name, new RaceSetVerifyOptions(Promotion: heat => heat == raceSet.Races[1] ? zFirst : PromotionResult.None));

        Assert.Equal(
        [
            "y moved up from Heat B to Heat A without finishing in its first 2.",
            "z finished in the first 2 of Heat B but has no result in Heat A."
        ], checks.Select(c => c.Message));
    }

    [Fact]
    public void Verify_ManyMissingBoats_ListsFiveAndCountsTheRest()
    {
        var raceSet = RaceSet(HeatScoring.Separately, "a:1");

        var check = Assert.Single(Verify(raceSet, 2, "a", "b", "c", "d", "e", "f", "g", "h"));

        Assert.StartsWith("b, c, d, e, f and 2 more have no result", check.Message);
    }

    [Fact]
    public void Verify_AbandonedHeatAndNoResults_NothingToCheck()
    {
        var raceSet = RaceSet(HeatScoring.RunOn, "", "");
        raceSet.Races[0].State = RaceState.Abandoned;

        Assert.Empty(Verify(raceSet, 2, "a"));
    }
    // HMS 1.1: noted, not refused.
    [Fact]
    public void Verify_OverTheFormatsLimits_Notes()
    {
        var raceSet = RaceSet(HeatScoring.Separately, "a:1 b:2 c:3", "d:1", "e:1");
        var limits = new RaceSetLimits(MaxHeats: 2, MaxBoatsPerHeat: 2, MaxBoats: 4);

        var checks = RaceSetVerifier.Verify(raceSet, new[] { "a", "b", "c", "d", "e" }.Select(Boat), 2, "Heat", Name, new RaceSetVerifyOptions(limits));

        Assert.All(checks, c => Assert.False(c.IsProblem));
        Assert.Equal(new[]
        {
            "This race has 3 heats; the rules allow 2.",
            "Heat A has 3 boats; the rules allow 2 a heat.",
            "The event has 5 boats; the rules allow 4."
        }, checks.Select(c => c.Message));
    }

    [Fact]
    public void Registration_Hms2022_Hms11Limits()
    {
        Assert.Equal(new RaceSetLimits(5, 24, 84),
            SailScores.Core.Scoring.ScoringCalculatorRegistry.Get(ScoringCalculatorType.Hms2022).RaceSetLimits);
    }

    private static Dictionary<Guid, IList<RaceEntry>> Entries(RaceSet raceSet, params (int Heat, Guid Boat, SailScores.Api.Enumerations.RaceEntryReason Reason)[] entries) =>
        entries.GroupBy(e => raceSet.Races[e.Heat].Id).ToDictionary(
            g => g.Key,
            g => (IList<RaceEntry>)g.Select((e, i) => new RaceEntry { RaceId = g.Key, CompetitorId = e.Boat, Order = i + 1, Reason = e.Reason }).ToList());

    [Fact]
    public void Verify_WithDivision_ScheduledBoatMissingAndUnscheduledBoat()
    {
        var raceSet = RaceSet(HeatScoring.RunOn, "a:1 c:2 x:3", "c:1 d:2");
        foreach (var race in raceSet.Races) race.Id = Guid.NewGuid();
        var divided = SailScores.Api.Enumerations.RaceEntryReason.Divided;
        var entries = Entries(raceSet, (0, Boat("a"), divided), (0, Boat("b"), divided), (1, Boat("c"), divided), (1, Boat("d"), divided));

        var checks = RaceSetVerifier.Verify(raceSet, new[] { "a", "b", "c", "d", "x" }.Select(Boat), 1, "Heat", Name, new RaceSetVerifyOptions(Entries: entries));

        Assert.Contains(checks, c => c.IsProblem && c.Message == "b is scheduled in Heat A but has no result in this race.");
        Assert.DoesNotContain(checks, c => c.Message == "b has no result in this race.");
        Assert.Contains(checks, c => !c.IsProblem && c.Message == "x isn't scheduled in Heat A and didn't move up from the heat below.");
        Assert.DoesNotContain(checks, c => c.Message.StartsWith("c "));
    }

    [Fact]
    public void Verify_WithDivision_WithdrawnBoatWithoutWdn_Problem()
    {
        var raceSet = RaceSet(HeatScoring.RunOn, "a:1", "c:1");
        foreach (var race in raceSet.Races) race.Id = Guid.NewGuid();
        var entries = Entries(raceSet,
            (0, Boat("a"), SailScores.Api.Enumerations.RaceEntryReason.Divided),
            (1, Boat("c"), SailScores.Api.Enumerations.RaceEntryReason.Divided),
            (1, Boat("w"), SailScores.Api.Enumerations.RaceEntryReason.Withdrawn));

        var check = Assert.Single(RaceSetVerifier.Verify(raceSet, new[] { "a", "c", "w" }.Select(Boat), 0, "Heat", Name, new RaceSetVerifyOptions(Entries: entries)));

        Assert.True(check.IsProblem);
        Assert.Equal("w is withdrawn: enter it as WDN in Heat B.", check.Message);
    }

    // Race 1 (heats scored separately): a boat in the other heat is a note, in one sentence.
    [Fact]
    public void Verify_SeparatelyBoatInAnotherHeat_Note()
    {
        var raceSet = RaceSet(HeatScoring.Separately, "a:1 c:2", "b:1 d:2");
        foreach (var race in raceSet.Races) race.Id = Guid.NewGuid();
        var divided = SailScores.Api.Enumerations.RaceEntryReason.Divided;
        var entries = Entries(raceSet, (0, Boat("a"), divided), (0, Boat("b"), divided), (1, Boat("c"), divided), (1, Boat("d"), divided));

        var checks = RaceSetVerifier.Verify(raceSet, new[] { "a", "b", "c", "d" }.Select(Boat), 0, "Heat", Name, new RaceSetVerifyOptions(Entries: entries));

        Assert.Equal(new[]
        {
            (false, "b sailed in Heat B instead of Heat A as scheduled."),
            (false, "c sailed in Heat A instead of Heat B as scheduled.")
        }, checks.Select(c => (c.IsProblem, c.Message)));
    }

    // Later races: a boat that sailed the heat below instead of its own is a problem.
    [Fact]
    public void Verify_RunOnBoatInAnotherHeat_Problem()
    {
        var raceSet = RaceSet(HeatScoring.RunOn, "a:1 c:2", "b:1 c:2 d:3");
        foreach (var race in raceSet.Races) race.Id = Guid.NewGuid();
        var divided = SailScores.Api.Enumerations.RaceEntryReason.Divided;
        var entries = Entries(raceSet, (0, Boat("a"), divided), (0, Boat("b"), divided), (1, Boat("c"), divided), (1, Boat("d"), divided));

        var checks = RaceSetVerifier.Verify(raceSet, new[] { "a", "b", "c", "d" }.Select(Boat), 1, "Heat", Name, new RaceSetVerifyOptions(Entries: entries));

        Assert.Contains((true, "b sailed in Heat B instead of Heat A as scheduled."), checks.Select(c => (c.IsProblem, c.Message)));
        Assert.DoesNotContain(checks, c => c.Message.Contains("is scheduled in") || c.Message.Contains("isn't scheduled"));
    }
}
