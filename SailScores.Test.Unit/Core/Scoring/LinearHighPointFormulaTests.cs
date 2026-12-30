using SailScores.Api.Enumerations;
using SailScores.Core.Model;
using SailScores.Test.Unit.Core.Scoring.Scenarios;
using Xunit;

namespace SailScores.Test.Unit.Core.Scoring;

// FIN+, CTS+, STR+ and SER+ in linear high point: the points for a place Formula Value places
// behind the last boat counted. No minimum score or small-fleet reduction unless a test sets it.
public class LinearHighPointFormulaTests
{
    [Theory]
    [InlineData(ScoringCalculatorType.LinearHighPoint)]
    [InlineData(ScoringCalculatorType.VarcLinearHighPoint)]
    public void CameToStartPlusOne_SharedDnfAndRetCodes_ScoreBehindEveryBoatAtStart(ScoringCalculatorType calculator)
    {
        // The base system's own DNF and RET (CTS+ 1) and settings: seven at the start, so eighth place.
        var results = Scenario.With(calculator).Race("A:1 B:2 C:3 D:4 E:RET F:RET@5 G:DNC H:DNF").Score();

        ScenarioAssert.Scores(results, "D", "4:97");
        ScenarioAssert.Scores(results, "E", "RET 93");
        ScenarioAssert.Scores(results, "F", "RET 93");
        ScenarioAssert.Scores(results, "H", "DNF 93");
        ScenarioAssert.Scores(results, "G", "DNC 0");
    }

    [Theory]
    [InlineData("FIN+", 0, "RET 98")]
    [InlineData("FIN+", 1, "RET 97")]
    [InlineData("STR+", 1, "RET 96")]
    [InlineData("CTS+", 1, "RET 95")]
    [InlineData("SER+", 1, "RET 94")]
    public void BoatCounts_ScoreThePointsForAPlace(string formula, int value, string expected)
    {
        // Three finished, four started, five at the start, six in the series.
        var results = Linear(formula, value)
            .Code(new ScoreCode { Name = "DNS", Formula = "FIX", FormulaValue = 0, CameToStart = true, Started = false })
            .Race("A:1 B:2 C:3 D:RET E:DNS F:DNC").Score();

        ScenarioAssert.Scores(results, "C", "3:98");
        ScenarioAssert.Scores(results, "D", expected);
    }

    [Fact]
    public void FinishersPlusOne_PointStep_LosesAStep()
    {
        var results = Linear("FIN+", 1, step: 3).Race("A:1 B:2 C:RET").Score();

        ScenarioAssert.Scores(results, "B", "2:97");
        ScenarioAssert.Scores(results, "C", "RET 94");
    }

    // Finishers score by the place entered, so a count would tie or beat the last finisher.
    [Theory]
    [InlineData("FIN+")]
    [InlineData("STR+")]
    [InlineData("CTS+")]
    [InlineData("SER+")]
    public void BoatCounts_GapsInPlaces_ScoreBehindLastFinisher(string formula)
    {
        var results = Linear(formula, 1).Race("A:1 B:5 C:9 D:RET@2").Score();

        ScenarioAssert.Scores(results, "C", "9:92");
        ScenarioAssert.Scores(results, "D", "RET 91");
    }

    [Theory]
    [InlineData(false, "3:99", "RET 98")]
    [InlineData(true, "3:98", "RET 97")]
    public void FinishersPlusOne_FleetSeries_ScoresBehindLastFinisherCounted(
        bool useFullRaceScores, string last, string retired)
    {
        var results = Linear("FIN+", 1).Race("A:1 X:2 B:3 C:RET Y:RET")
            .Fleet(useFullRaceScores, "A", "B", "C").Score();

        ScenarioAssert.Scores(results, "B", last);
        ScenarioAssert.Scores(results, "C", retired);
    }

    [Fact]
    public void FinishersPlusOne_NobodyFinishes_ScoresSecondPlace()
    {
        var results = Linear("FIN+", 1).Race("A:RET B:RET C:RET").Score();

        ScenarioAssert.Scores(results, "A", "RET 99");
    }

    [Fact]
    public void FinishersPlusOne_SmallFleetAndMinimum_AppliedAsForFinishers()
    {
        // Three starters: two off every score. The step takes RET to 98 - 2 * 30 = 38, raised to 40.
        var results = Linear("FIN+", 1, step: 30, ScoringCalculatorType.VarcLinearHighPoint)
            .Settings(s => { s.ReduceForSmallFleets = true; s.MinimumScore = 40; })
            .Race("A:1 B:2 C:RET").Score();

        ScenarioAssert.Scores(results, "B", "2:68");
        ScenarioAssert.Scores(results, "C", "RET 40");
    }

    private static Scenario Linear(string formula, decimal value, int step = 1,
        ScoringCalculatorType type = ScoringCalculatorType.LinearHighPoint) =>
        Scenario.With(type)
            .Settings(s => { s.ReduceForSmallFleets = false; s.MinimumScore = null; s.LinearPointStep = step; })
            .Code(new ScoreCode
            {
                Name = "RET", Formula = formula, FormulaValue = value, CameToStart = true, Started = true,
                Finished = true, PreserveResult = true, AdjustOtherScores = true, Discardable = true
            });
}
