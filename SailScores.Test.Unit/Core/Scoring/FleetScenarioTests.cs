using System.Linq;
using SailScores.Api.Enumerations;
using SailScores.Core.Model;
using SailScores.Test.Unit.Core.Scoring.Scenarios;
using Xunit;

namespace SailScores.Test.Unit.Core.Scoring;

// Series scored for one fleet (Series.FleetId set), with and without UseFullRaceScores, and
// other club-system branches the coverage pass found unexercised.
public class FleetScenarioTests
{
    // Day minimum of four boats: five boats raced, but only A, B and C are in the fleet.
    [Theory]
    [InlineData(true, "1 1")]
    [InlineData(false, "(1) (1)")]
    public void Wawasee_FleetSeries_DayMinimumCountsFleetBoatsUnlessFullRaceScores(bool useFullRaceScores, string expected)
    {
        var results = Scenario.With(ScoringCalculatorType.Wawasee2026)
            .Settings(s => s.PenaltyScoreValue = 8m)
            .Participation(0)
            .Fleet(useFullRaceScores, "A", "B", "C")
            .Race("A:1 X:2 B:3 Y:4 C:5")
            .Race("A:1 X:2 B:3 Y:4 C:5")
            .Score();

        ScenarioAssert.Scores(results, "A", expected);
    }

    [Fact]
    public void AppendixA_FleetSeries_RecalculatesPlacesWithinFleet()
    {
        var results = Scenario.With(ScoringCalculatorType.AppendixA)
            .Discards("0")
            .Fleet(false, "A", "B", "C")
            .Race("A:1 X:2 B:3 Y:4 C:5 Z:DNF")
            .Score();

        ScenarioAssert.Scores(results, "B", "3:2");
        ScenarioAssert.Scores(results, "C", "5:3");
    }

    // VARC 2026: a race needs two boats that came to the start. With fewer than five
    // boats, Top X scores a win 100 − (5 − boats racing): full race 3 and 2 boats, fleet 2 and 1.
    [Theory]
    [InlineData(true, "1:98 1:97")]
    [InlineData(false, "1:97 (1:96)")]
    public void Varc_FleetSeries_MinimumBoatsCountsFleetBoatsUnlessFullRaceScores(bool useFullRaceScores, string expected)
    {
        var results = Scenario.With(ScoringCalculatorType.Varc2026)
            .Fleet(useFullRaceScores, "A", "B")
            .Race("A:1 B:2 X:3")
            .Race("A:1 X:2")
            .Score();

        ScenarioAssert.Scores(results, "A", expected);
    }

    [Fact]
    public void Varc_NoScoresToCount_EveryScoreCounts()
    {
        var results = Scenario.With(ScoringCalculatorType.Varc2026Shorthanded)
            .Settings(s => s.ScoresToCount = null)
            .Race("A:1 B:2").Race("A:2 B:1").Race("A:1 B:2").Race("A:2 B:1")
            .Score();

        Assert.DoesNotContain("(", results.Scores("A"));
    }

    [Fact]
    public void Varc_PresetScore_IsKept()
    {
        var results = Scenario.With(ScoringCalculatorType.Varc2026Shorthanded)
            .Race("A:1 B:=50")
            .Score();

        ScenarioAssert.Scores(results, "B", "50");
    }

    [Fact]
    public void CoxSprague_OneStarter_ScoresZero()
    {
        var results = Scenario.With(ScoringCalculatorType.CoxSprague)
            .Race("A:1 B:DNC")
            .Score();

        ScenarioAssert.Scores(results, "A", "1:0");
    }

    // RRS A6.1: boats behind a boat that retired after finishing or was disqualified move up.
    [Theory]
    [InlineData("Appendix A For Regatta")]
    [InlineData("Appendix A For Series - Rule 5.3")]
    [InlineData("Appendix A Regatta pre-2025")]
    [InlineData("Low Point Average without DNCs")]
    public void NoFleet_BoatRetiredAhead_BoatsBehindMoveUp(string system)
    {
        var results = Scenario.With(system)
            .Discards("0")
            .Race("A:1 B:RET@2 C:3 D:4")
            .Score();

        ScenarioAssert.Scores(results, "A", "1");
        ScenarioAssert.Scores(results, "C", "3:2");
        ScenarioAssert.Scores(results, "D", "4:3");
    }

    // RRS A5.2: every boat that didn't start, didn't finish, retired or was disqualified scores
    // the boats entered in the series + 1, whoever moved up in the race.
    [Theory]
    [InlineData("DNC")]
    [InlineData("DNS")]
    [InlineData("OCS")]
    [InlineData("DNF")]
    [InlineData("RET@2")]
    [InlineData("DSQ@2")]
    [InlineData("DNE@2")]
    [InlineData("UFD")]
    [InlineData("BFD")]
    public void AppendixARegatta_CodedBoat_ScoresSeriesEntrantsPlusOne(string code)
    {
        var results = Scenario.With("Appendix A For Regatta")
            .Discards("0")
            .Race("A:1 B:2 C:3 D:4 E:DNC")
            .Race($"A:1 B:{code} C:3")
            .Score();

        Assert.Equal(6m, results.Score("B", 2).ScoreValue);
        Assert.Equal(6m, results.Score("D", 2).ScoreValue);
        Assert.Equal(6m, results.Score("E", 1).ScoreValue);
    }

    // RRS A7: tied boats take up the places they cover, so the next boat after two seconds is
    // fourth, whatever place was entered.
    [Theory]
    [InlineData(3, "3:4")]
    [InlineData(4, "4")]
    public void NoFleet_TieAhead_NextBoatScoresAfterTiedPlaces(int entered, string expected)
    {
        var results = Scenario.With(ScoringCalculatorType.AppendixA)
            .Discards("0")
            .Race($"A:1 B:2 C:2 D:{entered}")
            .Score();

        ScenarioAssert.Scores(results, "B", "2:2.5");
        ScenarioAssert.Scores(results, "D", expected);
    }

    // RRS 44.3(c): a scoring penalty doesn't change other boats' scores. The shared systems'
    // penalty codes don't adjust other scores, so the boats behind keep their place.
    [Theory]
    [InlineData("ZFP")]
    [InlineData("SCP")]
    [InlineData("DPI")]
    public void NoFleet_PenaltyAhead_BoatsBehindKeepTheirPlace(string code)
    {
        var results = Scenario.With(ScoringCalculatorType.AppendixA)
            .Discards("0")
            .Race($"A:1 B:{code}@2 C:3")
            .Score();

        ScenarioAssert.Scores(results, "C", "3");
    }

    // The code's Adjust Other Scores setting decides, whatever its formula.
    [Theory]
    [InlineData(true, "3:2")]
    [InlineData(false, "3")]
    public void NoFleet_PenaltyAhead_AdjustOtherScoresSettingDecides(bool adjustOtherScores, string expected)
    {
        var results = Scenario.With(ScoringCalculatorType.AppendixA)
            .Discards("0")
            .Code(new ScoreCode
            {
                Name = "ZFP", Formula = "PLC%", FormulaValue = 20, CameToStart = true, Finished = true,
                Discardable = true, AdjustOtherScores = adjustOtherScores,
            })
            .Race("A:1 B:ZFP@2 C:3")
            .Score();

        ScenarioAssert.Scores(results, "C", expected);
    }

    // Every scoring penalty (PLC% or PLC+) in the shared systems leaves other boats' scores alone
    // (RRS 44.3(c)). Fails if the fixture is refreshed from a database that still has one set
    // to adjust: run "Scoring penalties don't adjust other scores.sql" there.
    [Fact]
    public void SharedSystems_ScoringPenaltyCodes_DoNotAdjustOtherScores()
    {
        var adjusting = SharedBaseSystems.Names
            .Select(SharedBaseSystems.Create)
            .SelectMany(system => (system.ScoreCodes ?? []).Select(code => (system.Name, code)))
            .Where(x => x.code.Formula is "PLC%" or "PLC+" && x.code.AdjustOtherScores != false)
            .Select(x => $"{x.Name}: {x.code.Name}")
            .ToList();

        Assert.Empty(adjusting);
    }

    // With full race scores B keeps its whole-race place, 3.
    [Theory]
    [InlineData(ScoringCalculatorType.AppendixA, "3")]
    [InlineData(ScoringCalculatorType.LowPointAverageInclDnc, "3")]
    [InlineData(ScoringCalculatorType.LowPointAverageExclDnc, "3")]
    [InlineData(ScoringCalculatorType.Pbg, "3")]
    public void FleetWithFullRaceScores_KeepsWholeRacePlace(ScoringCalculatorType calculator, string expected)
    {
        var results = Scenario.With(calculator)
            .Discards("0")
            .Fleet(useFullRaceScores: true, "A", "B")
            .Race("A:1 X:2 B:3")
            .Score();

        ScenarioAssert.Scores(results, "B", expected);
    }

    [Theory]
    [InlineData(ScoringCalculatorType.LowPointAverageInclDnc)]
    [InlineData(ScoringCalculatorType.LowPointAverageExclDnc)]
    [InlineData(ScoringCalculatorType.Pbg)]
    public void LowPointAverage_FleetSeries_RecalculatesPlacesWithinFleet(ScoringCalculatorType calculator)
    {
        var results = Scenario.With(calculator)
            .Discards("0")
            .Fleet(false, "A", "B")
            .Race("A:1 X:2 B:3")
            .Score();

        ScenarioAssert.Scores(results, "B", "3:2");
    }
}
