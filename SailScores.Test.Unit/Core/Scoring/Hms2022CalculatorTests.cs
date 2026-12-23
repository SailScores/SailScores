using System.Linq;
using SailScores.Api.Enumerations;
using SailScores.Core.Model;
using SailScores.Core.Scoring;
using SailScores.Core.Scoring.RaceSets;
using SailScores.Test.Unit.Core.Scoring.Scenarios;
using Xunit;

namespace SailScores.Test.Unit.Core.Scoring;

// HMS 2022 (docs/ScoringSystems/Hms2022.md) through the whole calculator, with the shared base
// system's score codes. Each RaceSet is one column. RaceSetScorerTests covers the heat rules
// in detail; these check that a series scores them.
public class Hms2022CalculatorTests
{
    private static Scenario Hms() => Scenario.With(ScoringCalculatorType.Hms2022);

    [Fact]
    public void Registration_Hms2022_HeatsWithPromoteCountAndRaceCountDiscards()
    {
        var registration = ScoringCalculatorRegistry.Get(ScoringCalculatorType.Hms2022);

        Assert.Equal(ScoringCalculatorType.Hms2022, registration.CalculatorType);
        Assert.Equal(RaceStructure.Heats, registration.RaceStructure);
        Assert.Equal("Race", registration.RaceSetLabel);
        Assert.Equal("Heat", registration.RaceLabel);
        Assert.Equal(new[] { DiscardMethod.RaceCountPattern }, registration.AllowedDiscardMethods);
        Assert.Equal(nameof(ScoringSystemSettings.PromoteCount), Assert.Single(registration.Fields).PropertyName);
    }

    [Fact]
    public void Registration_OtherSystems_SingleStart()
    {
        Assert.Equal(RaceStructure.SingleStart,
            ScoringCalculatorRegistry.Get(ScoringCalculatorType.AppendixA).RaceStructure);
    }

    [Fact]
    public void BaseSystem_PromoteCountFourAndHms16Discards()
    {
        var system = Hms().System;

        Assert.Equal(4, system.EffectiveSettings.PromoteCount);
        var pattern = system.EffectiveDiscardPattern.Split(',');
        Assert.Equal(new[] { "0", "0", "0", "1" }, pattern.Take(4));
        Assert.Equal("2", pattern[7]);
        Assert.Equal("3", pattern[15]);
        Assert.Equal("4", pattern[23]);
        Assert.Equal("3", pattern[22]);
    }

    [Fact]
    public void Score_Race1_EachHeatPlacedSeparatelyAndCodesScoreLargestHeatPlusOne()
    {
        var results = Hms()
            .RaceSet("A1:1 A2:2 A3:3 A4:DNF", "B1:1 B2:2 B3:DNC")
            .Score();

        Assert.Single(results.Results.Races);
        ScenarioAssert.Scores(results, "A1", "1");
        ScenarioAssert.Scores(results, "B1", "1");
        ScenarioAssert.Scores(results, "B2", "2");
        ScenarioAssert.Scores(results, "A4", "DNF 5");
        ScenarioAssert.Scores(results, "B3", "DNC 5");
        Assert.Equal("B", results.Heats("B1"));
    }

    // DPI: the boat keeps its place in the heat, plus the points entered; the boats behind keep theirs.
    [Fact]
    public void Score_DiscretionaryPenalty_PlacePlusPointsEntered()
    {
        var results = Hms()
            .RaceSet("A1:1 A2:DPI@2=1.5 A3:3", "B1:1 B2:2")
            .Score();

        ScenarioAssert.Scores(results, "A2", "DPI 3.5");
        ScenarioAssert.Scores(results, "A3", "3");
    }

    // A mistake to fix (RaceSetVerifier says so), but the series still scores: the boat is
    // scored by its result in the higher heat, and the lower heat's places stand.
    [Fact]
    public void Score_Race1_BoatInTwoHeats_ScoredInTheHigherHeat()
    {
        var results = Hms()
            .RaceSet("A1:1 X:2 A3:3", "B1:1 X:2 B3:3")
            .Score();

        ScenarioAssert.Scores(results, "X", "2");
        ScenarioAssert.Scores(results, "B3", "3");
        Assert.Equal("A", results.Heats("X"));
    }

    // Heat B sails first; its top two sail again in heat A. Eleven boats in the event.
    [Fact]
    public void Score_RunOn_PromotedBoatsScoredInHeatAAndLowerHeatContinues()
    {
        var results = Hms()
            .RaceSet(HeatScoring.RunOn,
                "A1:1 B1:2 A2:3 B2:4 A3:DSQ A4:DNC",
                "B1:1 B2:2 B3:3 B4:4 B5:DNF B6:DNC B7:WDN")
            .Score();

        ScenarioAssert.Scores(results, "A1", "1");
        ScenarioAssert.Scores(results, "B1", "2");
        ScenarioAssert.Scores(results, "B2", "4");
        // Heat A: DNC scores the heat's last + 1 (3.4(a)); DSQ the event + 1 (3.4(d)).
        ScenarioAssert.Scores(results, "A4", "DNC 7");
        ScenarioAssert.Scores(results, "A3", "DSQ 12");
        // Heat B continues from heat A's six scheduled boats.
        ScenarioAssert.Scores(results, "B3", "7");
        ScenarioAssert.Scores(results, "B4", "8");
        // Lowest heat: DNF the heat's last + 1, WDN not counted in it (3.4(b), 1.3); DNC and
        // WDN the event + 1 (3.4(d)).
        ScenarioAssert.Scores(results, "B5", "DNF 11");
        ScenarioAssert.Scores(results, "B6", "DNC 12");
        ScenarioAssert.Scores(results, "B7", "WDN 12");
        Assert.Equal("A", results.Heats("B1"));
        Assert.Equal("B", results.Heats("B3"));
    }

    [Fact]
    public void Score_HeatScoringStored_UsedWhateverTheRaceSetNumber()
    {
        var results = Hms()
            .RaceSet("X:1 Y:2", "Z:1 W:2")
            .RaceSet(HeatScoring.Separately, "X:1 Y:2", "Z:1 W:2")
            .Score();

        ScenarioAssert.Scores(results, "Z", "1 1");
        ScenarioAssert.Scores(results, "W", "2 2");
    }

    [Fact]
    public void Score_BoatWithNoResultInARaceSet_DncInTheLowestHeat()
    {
        var results = Hms()
            .RaceSet("X:1 Y:2 Z:3")
            .RaceSet("X:1", "Y:1")
            .Score();

        ScenarioAssert.Scores(results, "Z", "3 DNC 4");
        Assert.Equal("A -", results.Heats("Z"));
    }

    // A boat with no result wasn't withdrawn, so it counts as scheduled in the lowest heat: one
    // heat scores as Appendix A, every code the boats in the event + 1.
    [Fact]
    public void Score_OneHeatBoatWithNoResult_CountsAmongTheBoatsInTheHeat()
    {
        var results = Hms()
            .Competitors("a", "b", "c", "d")
            .RaceSet("a:1 b:2 c:DNF")
            .RaceSet("b:1 a:2 c:DNF")
            .Score();

        ScenarioAssert.Scores(results, "c", "DNF 5 DNF 5");
        ScenarioAssert.Scores(results, "d", "DNC 5 DNC 5");
    }

    [Fact]
    public void Score_Race1HeatsBoatWithNoResult_CountsInTheLowestHeat()
    {
        var results = Hms()
            .Competitors("A1", "A2", "B1", "B2", "X")
            .RaceSet("A1:1 A2:DNF", "B1:1 B2:DNF")
            .Score();

        // Heat B has 3 scheduled with X, the largest heat: codes score 4.
        ScenarioAssert.Scores(results, "A2", "DNF 4");
        ScenarioAssert.Scores(results, "X", "DNC 4");
    }

    [Fact]
    public void Score_RaceNotInARaceSetBoatWithNoResult_CountsAsABoatInTheRace()
    {
        var results = Hms()
            .Competitors("a", "b", "c", "d")
            .Race("a:1 b:2 c:DNF")
            .Score();

        ScenarioAssert.Scores(results, "c", "DNF 5");
        ScenarioAssert.Scores(results, "d", "DNC 5");
    }

    [Fact]
    public void Score_FourRaces_OneDiscardButNotDne()
    {
        var results = Hms()
            .RaceSet("X:1 Y:2 Z:3")
            .RaceSet("X:1 Y:2 Z:3")
            .RaceSet("X:1 Y:2 Z:3")
            .RaceSet("X:DNE Y:1 Z:2")
            .Score();

        ScenarioAssert.Scores(results, "X", "(1) 1 1 DNE 4");
        ScenarioAssert.Scores(results, "Y", "(2) 2 2 1");
        ScenarioAssert.Totals(results, ("X", 6m), ("Y", 5m));
    }

    // X, Y and b tie on 7. With Race 1 (two heats) left out, X's 1, 3 beats Y's and b's 2, 4,
    // and b beats Y in the last race. With Race 1, Y and b would beat X.
    [Fact]
    public void Score_TiedTotals_Race1WithHeatsLeftOutThenLastRace()
    {
        var results = Hms()
            .RaceSet("Y:1 a:2 X:3", "b:1 c:2 d:3")
            .RaceSet("X:1 Y:2 a:3", "b:1 c:2 d:3")
            .RaceSet("a:1 b:2 X:3", "Y:1 c:2 d:3")
            .Score();

        ScenarioAssert.Totals(results, ("X", 7m), ("Y", 7m), ("b", 7m));
        ScenarioAssert.Ranks(results, "a", "X", "b", "Y", "c", "d");
    }

    // A single-heat Race 1 counts in ties: all three have 1, 2, 3, so the last race decides.
    [Fact]
    public void Score_TiedTotals_SingleHeatRace1Included()
    {
        var results = Hms()
            .RaceSet("X:1 Y:2 Z:3")
            .RaceSet("Y:1 Z:2 X:3")
            .RaceSet("Z:1 X:2 Y:3")
            .Score();

        ScenarioAssert.Ranks(results, "Z", "X", "Y");
    }

    // HMS 1.5(a) counts places. A code counts as the place its points stand for: X's DNC in
    // heat A scores 4, the place of heat B's winner, so it beats Y's 5th. Race 1 (two heats) is
    // left out. Counting the DNC as no place would rank Y ahead.
    [Fact]
    public void Score_TiedTotals_CodeCountsAsThePlaceItScores()
    {
        var results = Hms()
            .RaceSet("a:1 X:2 b:3", "Y:1 d:2 c:3")
            .RaceSet("a:1 b:2 X:DNC", "c:1 Y:2 d:3")
            .Score();

        ScenarioAssert.Scores(results, "X", "2 DNC 4");
        ScenarioAssert.Totals(results, ("X", 6m), ("Y", 6m));
        ScenarioAssert.Ranks(results, "a", "b", "X", "Y", "c", "d");
    }

    // Redress points that aren't a whole number aren't a place: X's 1 and 3 beat Y's RDG 1.5
    // and 2.5, though Y has the better last race.
    [Fact]
    public void Score_TiedTotals_FractionalRedressIsNotAPlace()
    {
        var results = Hms()
            .RaceSet("X:1 Y:RDG=1.5 a:2 b:3")
            .RaceSet("a:1 b:2 X:3 Y:RDG=2.5")
            .Score();

        ScenarioAssert.Totals(results, ("X", 4m), ("Y", 4m));
        ScenarioAssert.Ranks(results, "a", "X", "Y", "b");
    }

    [Fact]
    public void Score_RedressAverage_LeavesOutRace1WithHeats()
    {
        var results = Hms()
            .RaceSet("p:1 X:2", "q:1 r:2")
            .RaceSet("X:1 p:2", "q:1 r:2")
            .RaceSet("X:RDGAve p:1", "q:1 r:2")
            .Score();

        ScenarioAssert.Scores(results, "X", "2 1 RDGAve 1");
        ScenarioAssert.Scores(results, "q", "1 3 3");
    }

    [Fact]
    public void Score_HeatStillToSail_RaceSetPreliminaryWithTheHeatsSailed()
    {
        var results = Hms()
            .RaceSet("X:1 Y:2", "Z:1 W:2")
            .HeatState("B", RaceState.Scheduled)
            .Score();

        Assert.Equal(RaceState.Preliminary, Assert.Single(results.Results.Races).State);
        ScenarioAssert.Scores(results, "X", "1");
        ScenarioAssert.Scores(results, "Z", "DNC 3");
    }

    [Fact]
    public void Score_RaceSetNotSailed_NotScored()
    {
        var results = Hms()
            .RaceSet("X:1 Y:2")
            .RaceSet(null, RaceState.Scheduled, "X:1", "Y:1")
            .Score();

        Assert.Single(results.Results.SailedRaces);
        ScenarioAssert.Totals(results, ("X", 1m), ("Y", 2m));
    }

    [Fact]
    public void Score_RaceNotInARaceSet_ScoredAsARace()
    {
        var results = Hms()
            .Race("X:2 Y:1")
            .RaceSet("X:1", "Y:1")
            .Score();

        Assert.Equal(2, results.Results.Races.Count);
        Assert.Single(results.Results.Races.OfType<RaceSetColumn>());
    }

    [Fact]
    public void Score_TrendPreviousRace_ComparesWithTheRaceSetBefore()
    {
        var results = Hms()
            .Trend(TrendOption.PreviousRace)
            .RaceSet("X:1 Y:2 Z:3")
            .RaceSet("X:1 Y:2 Z:3")
            .RaceSet("Y:1 Z:2 X:DNF")
            .Score();

        ScenarioAssert.Ranks(results, "Y", "X", "Z");
        Assert.Equal(1, results.For("Y").Trend);
    }

    // A summary series of its child series' races takes one result per RaceSet, whatever its
    // own scoring system (decided 2026-11-21).
    [Fact]
    public void Score_SummaryOfChildRaces_OneResultPerRaceSet()
    {
        var scenario = Scenario.With(ScoringCalculatorType.AppendixA)
            .RaceSet(HeatScoring.RunOn, "X:1 Y:2", "Z:1 W:2");
        var series = scenario.BuildSeries();
        series.Type = SeriesType.Summary;
        series.SummaryRollupMode = SummaryRollupMode.ChildRaces;

        var results = ScoringCalculatorRegistry
            .CreateCalculator(ScoringCalculatorType.AppendixA, scenario.System)
            .CalculateResults(series);

        var column = Assert.Single(results.Races);
        Assert.IsType<RaceSetColumn>(column);
        Assert.Equal(3m, results.Results[series.Competitors.Single(c => c.Name == "Z")]
            .CalculatedScores[column].ScoreValue);
    }

    // The golden rule: a calculator that doesn't score RaceSets scores each heat as a race.
    [Fact]
    public void Score_AppendixA_HeatsScoredAsRaces()
    {
        var results = Scenario.With(ScoringCalculatorType.AppendixA)
            .RaceSet("X:1 Y:2", "Z:1 W:2")
            .Score();

        Assert.Equal(2, results.Results.Races.Count);
        Assert.Empty(results.Results.Races.OfType<RaceSetColumn>());
    }
}
