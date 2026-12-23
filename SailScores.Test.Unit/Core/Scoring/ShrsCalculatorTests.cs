using System.Linq;
using SailScores.Api.Enumerations;
using SailScores.Core.Model;
using SailScores.Core.Scoring;
using SailScores.Core.Scoring.Systems;
using SailScores.Test.Unit.Core.Scoring.Scenarios;
using Xunit;

namespace SailScores.Test.Unit.Core.Scoring;

// SHRS 2026 (docs/ScoringSystems/Shrs2026.md) through the whole calculator, with the shared base
// system's score codes. Qualifying races are RaceSets of heats; finals races are RaceSets with a
// heat per finals fleet (Scenario.FinalRace).
public class ShrsCalculatorTests
{
    private static Scenario Shrs() => Scenario.With(ScoringCalculatorType.Shrs2026);

    [Fact]
    public void Registration_Shrs2026_HeatsWithStagesColumnsAndShrsDivision()
    {
        var registration = ScoringCalculatorRegistry.Get(ScoringCalculatorType.Shrs2026);

        Assert.Equal(RaceStructure.Heats, registration.RaceStructure);
        Assert.Equal("Race", registration.RaceSetLabel);
        Assert.Equal("Heat", registration.RaceLabel);
        Assert.True(registration.ShrsHeatDivision);
        Assert.False(registration.HmsHeatDivision);
        Assert.False(registration.Promotes);
        Assert.Equal(20, registration.RaceSetLimits.MaxBoatsPerHeat);
        Assert.Equal(new[] { DiscardMethod.RaceCountPattern }, registration.AllowedDiscardMethods);
        Assert.Equal(new[] { Shrs2026.QualifyingKey, Shrs2026.FinalKey }, registration.Columns.Select(c => c.Key));
        Assert.IsType<ShrsCalculator>(ScoringCalculatorRegistry.CreateCalculator(
            ScoringCalculatorType.Shrs2026, Shrs().System));
    }

    [Fact]
    public void BaseSystem_EveryCodeHeatPlusOneAndShrsDiscards()
    {
        var system = Shrs().System;

        foreach (var code in new[] { "DNF", "RET", "NSC", "OCS", "DNS", "DNC", "UFD", "BFD", "DSQ", "DNE" })
        {
            var scoreCode = system.ScoreCodes.Single(c => c.Name == code);
            Assert.Equal("HEAT+", scoreCode.Formula);
            Assert.Equal(1, scoreCode.FormulaValue);
        }
        Assert.DoesNotContain(system.ScoreCodes, c => c.Name == "WTH");
        Assert.False(system.ScoreCodes.Single(c => c.Name == "DNE").Discardable);
        var pattern = system.EffectiveDiscardPattern.Split(',');
        Assert.Equal(new[] { "0", "0", "0", "1" }, pattern.Take(4));
        Assert.Equal("2", pattern[7]);
        Assert.Equal("3", pattern[15]);
    }

    // DPI: the boat keeps its place in the heat, plus the points entered.
    [Fact]
    public void Score_DiscretionaryPenalty_PlacePlusPointsEntered()
    {
        var results = Shrs()
            .RaceSet("A:1 B:DPI@2=1 C:3", "D:1 E:2 F:3")
            .Score();

        ScenarioAssert.Scores(results, "B", "DPI 3");
        ScenarioAssert.Scores(results, "C", "3");
    }

    [Fact]
    public void Score_SingleHeatRaces_AppendixAWithCodesBoatsPlusOneAndA8()
    {
        var results = Shrs()
            .Race("A:1 B:2 C:DNF")
            .Race("A:2 B:1 C:3")
            .Score();

        ScenarioAssert.Scores(results, "C", "DNF 4 3");
        ScenarioAssert.Totals(results, ("A", 3m), ("B", 3m), ("C", 7m));
        // Tied: A8.1 equal, A8.2 the last race.
        ScenarioAssert.Ranks(results, "B", "A", "C");
    }

    [Fact]
    public void Score_Heats_EachPlacedSeparatelyAndCodesScoreTheLargestHeatPlusOne()
    {
        var results = Shrs()
            .RaceSet("A:1 B:2 C:DNF", "D:1 E:2")
            .RaceSet("D:1 A:2", "B:1 C:2 E:3")
            .Score();

        // Race 2 is scored separately too, whatever the RaceSet stores: B wins its heat.
        ScenarioAssert.Scores(results, "B", "2 1");
        ScenarioAssert.Scores(results, "C", "DNF 4 2");
        ScenarioAssert.Scores(results, "E", "2 3");
        Assert.Equal(new[] { "A", "B" }, new[] { results.Score("B", 1).StartName, results.Score("B", 2).StartName });
    }

    [Fact]
    public void Score_FourQualifyingRaces_OneDiscard()
    {
        var results = Shrs()
            .RaceSet("A:1 B:2", "C:1 D:2")
            .RaceSet("A:1 C:2", "B:1 D:2")
            .RaceSet("A:1 D:2", "B:1 C:2")
            .RaceSet("A:2 B:1", "C:1 D:2")
            .Score();

        ScenarioAssert.Scores(results, "A", "1 1 1 (2)");
        ScenarioAssert.Totals(results, ("A", 3m));
    }

    [Fact]
    public void Score_NoFinals_RankedOnTheQualifyingSeriesWithoutStageColumns()
    {
        var results = Shrs()
            .RaceSet("A:1 B:2", "C:1 D:2")
            .RaceSet("A:2 C:1", "B:1 D:2")
            .Score();

        ScenarioAssert.Ranks(results, "C", "A", "B", "D");
        Assert.Empty(results.For("A").ColumnValues);
    }

    [Fact]
    public void Score_Finals_FleetsSailDifferentRacesAndGoldRanksAboveSilver()
    {
        var results = Shrs()
            .RaceSet("A:1 B:2 C:3", "D:1 E:2 F:3")
            .FinalRace(("Gold", "A:1 D:2 B:3"), ("Silver", "E:1 C:2 F:3"))
            .FinalRace(("Gold", "D:1 A:2 B:3"))
            .Score();

        Assert.Equal(3, results.Results.Races.Count);
        // Silver didn't sail the second finals race: no score there, not DNC.
        ScenarioAssert.Scores(results, "E", "2 1 -");
        ScenarioAssert.Totals(results, ("A", 4m), ("D", 4m), ("B", 8m), ("E", 3m), ("C", 5m), ("F", 6m));
        // E has fewer points than any Gold boat but is in Silver. A and D met only in the finals:
        // equal there, then D won the last race.
        ScenarioAssert.Ranks(results, "D", "A", "B", "E", "C", "F");
        Assert.Equal(1m, results.For("A").ColumnValues[Shrs2026.QualifyingKey].Value);
        Assert.Equal(3m, results.For("A").ColumnValues[Shrs2026.FinalKey].Value);
        // Listed under their fleets, with the columns titled by stage.
        Assert.Equal("Gold", results.For("A").Group);
        Assert.Equal("Silver", results.For("E").Group);
        Assert.Equal(new[] { "Race 1", "Final 1", "Final 2" }, results.Results.Races.Select(r => r.Name));
        Assert.Equal("B", results.Score("E", 1).StartName);
        Assert.Null(results.Score("E", 2).StartName);
    }

    [Fact]
    public void Score_FinalsCodes_ScoreTheFleetsOwnHeatPlusOne()
    {
        var results = Shrs()
            .RaceSet("A:1 B:2 C:3 G:4", "D:1 E:2 F:3")
            .FinalRace(("Gold", "A:1 B:2 D:3 G:4"), ("Silver", "E:1 F:2 C:DNF"))
            .Score();

        // Silver has 3 boats, so DNF scores 4, not Gold's 5.
        ScenarioAssert.Scores(results, "C", "3 DNF 4");
    }

    [Fact]
    public void Score_FinalsDiscards_EachFleetCountsItsOwnRaces()
    {
        var results = Shrs()
            .RaceSet("A:1 C:2", "B:1 D:2")
            .FinalRace(("Gold", "A:1 B:2"), ("Silver", "C:1 D:2"))
            .FinalRace(("Gold", "B:1 A:2"), ("Silver", "D:1 C:2"))
            .FinalRace(("Gold", "A:1 B:2"), ("Silver", "C:1 D:2"))
            .FinalRace(("Gold", "B:1 A:2"))
            .Score();

        // Gold sailed 4 finals races (one discard), Silver 3 (none). Qualifying has 1 race.
        ScenarioAssert.Totals(results, ("A", 5m), ("B", 5m), ("C", 6m), ("D", 7m));
        ScenarioAssert.Scores(results, "C", "2 1 2 1 -");
        Assert.Equal(1, results.For("A").CalculatedScores.Values.Count(s => s.Discard));
    }

    [Fact]
    public void Score_BoatWithNoFinalsResult_DncInTheLowestFleet()
    {
        var results = Shrs()
            .RaceSet("A:1 B:2", "C:1 D:2")
            .FinalRace(("Gold", "A:1 C:2"), ("Silver", "B:1"))
            .Score();

        // D counts in Silver's heat: two boats, so DNC scores 3.
        ScenarioAssert.Scores(results, "D", "2 DNC 3");
        ScenarioAssert.Ranks(results, "A", "C", "B", "D");
    }

    [Fact]
    public void Score_IncompleteQualifyingRace_LeftOutOnceFinalsHaveResults()
    {
        var before = Shrs()
            .RaceSet("A:1 C:2", "B:1 D:2")
            .RaceSet("A:1 C:2", "B:1 D:2")
            .HeatState("B", RaceState.Scheduled)
            .Score();
        Assert.Equal(2, before.Results.Races.Count);

        var after = Shrs()
            .RaceSet("A:1 C:2", "B:1 D:2")
            .RaceSet("A:1 C:2", "B:1 D:2")
            .HeatState("B", RaceState.Scheduled)
            .FinalRace(("Gold", "A:1 B:2"), ("Silver", "C:1 D:2"))
            .Score();

        Assert.Equal(2, after.Results.Races.Count);
        Assert.True(((SailScores.Core.Scoring.RaceSets.RaceSetColumn)after.Results.Races[1]).RaceSet.Settings.IsFinal);
    }

    [Fact]
    public void Score_EqualScores_TieBrokenOnRacesInTheSameHeat()
    {
        var results = Shrs()
            .RaceSet("B:1 X:2 A:3", "Y:1 Z:2")
            .RaceSet("A:1 Y:2 Z:3", "X:1 W:2 B:3")
            .Score();

        ScenarioAssert.Totals(results, ("A", 4m), ("B", 4m));
        // A won the last race, but they met only in race 1, where B beat A (SHRS 5.7 ii 1).
        Assert.True(results.For("B").Rank < results.For("A").Rank, ScenarioAssert.Table(results));
    }

    [Fact]
    public void Score_Trend_ComparedWithTheRaceBefore()
    {
        var results = Shrs()
            .Trend(TrendOption.PreviousRace)
            .RaceSet("A:1 B:2", "C:1 D:2")
            .RaceSet("B:1 D:2", "C:1 A:2")
            .Score();

        // After race 1: A and C tied 1st (never in the same heat), B and D tied 3rd. After race
        // 2: C 1st, then A and B on 3, A ahead (same heat in race 1), then D.
        ScenarioAssert.Ranks(results, "C", "A", "B", "D");
        Assert.Equal(new int?[] { 0, -1, 0, -1 }, new[] { "C", "A", "B", "D" }.Select(n => results.For(n).Trend));
    }
}
