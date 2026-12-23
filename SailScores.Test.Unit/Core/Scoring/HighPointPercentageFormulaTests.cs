using SailScores.Api.Enumerations;
using SailScores.Core.Model;
using SailScores.Core.Scoring.Formulas;
using SailScores.Test.Unit.Core.Scoring.Scenarios;
using Xunit;

namespace SailScores.Test.Unit.Core.Scoring;

// FIN+, CTS+, STR+ and SER+ in high point percentage: the points for a place Formula Value
// places behind the last boat counted. DNF and RET are set as in VARC's "HPP A".
public class HighPointPercentageFormulaTests
{
    [Fact]
    public void FinishersPlusOne_RoundBowen_ScoresOneLessThanLastFinisher()
    {
        // VARC 2026 Full Season Div 2: 12 at the start, 2 finished, 4 RET with places, 6 DNF.
        var results = HppA()
            .Race("A:1 B:2 C:RET@3 D:RET@4 E:RET@5 F:RET@6 G:DNF H:DNF I:DNF J:DNF K:DNF L:DNF M:DNC")
            .Score();

        ScenarioAssert.Scores(results, "A", "1:12");
        ScenarioAssert.Scores(results, "B", "2:11");
        ScenarioAssert.Scores(results, "C", "RET 10");
        ScenarioAssert.Scores(results, "F", "RET 10");
        ScenarioAssert.Scores(results, "G", "DNF 10");
        ScenarioAssert.Scores(results, "M", "DNC 0");
    }

    [Fact]
    public void FinishersPlusOne_OneRetired_DoesNotBeatTheWinner()
    {
        // VARC 2026 SOAR: RET used to score 7, one more than the win.
        var results = HppA().Race("A:1 B:2 C:3 D:4 E:5 F:RET").Score();

        ScenarioAssert.Scores(results, "A", "1:6");
        ScenarioAssert.Scores(results, "E", "5:2");
        ScenarioAssert.Scores(results, "F", "RET 1");
    }

    [Fact]
    public void FinishersPlusOne_NobodyFinishes_ScoresOneLessThanAWin()
    {
        var results = HppA().Race("A:DNF B:DNF C:RET@1 D:DNF").Score();

        ScenarioAssert.Scores(results, "A", "DNF 3");
        ScenarioAssert.Scores(results, "C", "RET 3");
    }

    [Fact]
    public void FinishersPlusOne_OnlyBoatDidNotFinish_ScoresZero()
    {
        var results = HppA().Race("A:DNF B:DNC").Score();

        ScenarioAssert.Scores(results, "A", "DNF 0");
    }

    [Fact]
    public void FinishersPlusOne_RetiredAheadOfFinishers_IsNotCounted()
    {
        var results = HppA().Race("A:RET@1 B:2 C:3").Score();

        ScenarioAssert.Scores(results, "A", "RET 1");
        ScenarioAssert.Scores(results, "B", "2:3");
        ScenarioAssert.Scores(results, "C", "3:2");
    }

    [Fact]
    public void FinishersPlusOne_TiedLastFinishers_BothCounted()
    {
        var results = HppA().Race("A:1 B:2 C:2 D:DNF").Score();

        ScenarioAssert.Scores(results, "B", "2:2.5");
        ScenarioAssert.Scores(results, "D", "DNF 1");
    }

    [Theory]
    [InlineData(0, "DNF 4")]
    [InlineData(2, "DNF 2")]
    [InlineData(9, "DNF 0")]
    public void FinishersPlus_FormulaValue_IsPlacesBehindLastFinisher(int value, string expected)
    {
        var results = HppA().Code(Code("DNF", "FIN+", value))
            .Race("A:1 B:2 C:DNF D:DNF E:DNF").Score();

        ScenarioAssert.Scores(results, "B", "2:4");
        ScenarioAssert.Scores(results, "C", expected);
    }

    [Fact]
    public void PlacePlusPercent_DnfFinishersPlusOne_NoLessThanDnf()
    {
        // 20% of 6 boats is 1: C's 4 less 1 is the DNF score of 3, and D's 3 less 1 is raised to it.
        var results = HppA().Race("A:1 B:2 C:DNF D:SCP@3 E:DNF F:DNF").Score();

        ScenarioAssert.Scores(results, "D", "SCP 3");
        ScenarioAssert.Scores(results, "C", "DNF 3");
    }

    [Theory]
    [InlineData(false, "1:3", "3:2", "DNF 1")]
    [InlineData(true, "1:5", "3", "DNF 2")]
    public void FinishersPlusOne_FleetSeries_CountsTheBoatsFinishersAreScoredAgainst(
        bool useFullRaceScores, string first, string last, string dnf)
    {
        var results = HppA().Race("A:1 X:2 B:3 C:DNF Y:DNF")
            .Fleet(useFullRaceScores, "A", "B", "C").Score();

        ScenarioAssert.Scores(results, "A", first);
        ScenarioAssert.Scores(results, "B", last);
        ScenarioAssert.Scores(results, "C", dnf);
    }

    [Theory]
    [InlineData("CTS+", 0, "RET 1")]
    [InlineData("CTS+", 1, "RET 0")]
    [InlineData("STR+", 0, "RET 2")]
    [InlineData("STR+", 1, "RET 1")]
    [InlineData("SER+", 0, "RET 0")]
    [InlineData("SER+", 1, "RET 0")]
    public void OtherBoatCounts_ScoreThePointsForAPlace(string formula, int value, string expected)
    {
        // Five boats in the series, four at the start, three started.
        var results = HppA().Code(Code("RET", formula, value))
            .Race("A:1 B:2 C:DNS D:RET E:DNC").Score();

        ScenarioAssert.Scores(results, "A", "1:4");
        ScenarioAssert.Scores(results, "D", expected);
    }

    [Theory]
    [InlineData("SER+")]
    [InlineData("CTS+")]
    public void BoatCountForDnc_DoesNotRaiseOtherScores(string formula)
    {
        var results = HppA()
            .Code(new ScoreCode { Name = "DNC", Formula = formula, FormulaValue = 1, CameToStart = false, Discardable = true })
            .Race("A:1 B:2 C:3 D:DNC").Score();

        ScenarioAssert.Scores(results, "A", "1:3");
        ScenarioAssert.Scores(results, "C", "3:1");
        ScenarioAssert.Scores(results, "D", "DNC 0");
    }

    [Fact]
    public void SeriesCompetitorsPlusOne_FullRaceScores_NoPointsForDnc()
    {
        // More boats in the race than in the series.
        var results = HppA()
            .Code(new ScoreCode { Name = "DNC", Formula = "SER+", FormulaValue = 1, CameToStart = false, Discardable = true })
            .Race("A:1 V:2 W:3 X:4 Y:5 B:DNC")
            .Fleet(true, "A", "B").Score();

        ScenarioAssert.Scores(results, "B", "DNC 0");
    }

    [Theory]
    [InlineData("FIN+", 0, "Same as the last finisher")]
    [InlineData("FIN+", 1, "1 place behind the last finisher")]
    [InlineData("FIN+", 2, "2 places behind the last finisher")]
    [InlineData("CTS+", 1, "1 place behind last place of the boats that came to starting area")]
    [InlineData("STR+", 1, "1 place behind last place of the boats that started")]
    [InlineData("SER+", 1, "1 place behind last place of the boats entered in series")]
    public void Describe_HighPointPercentage_GivesGlossaryText(string formula, int value, string expected)
    {
        var code = Code("DNF", formula, value);

        Assert.Equal(expected, FormulaSet.HighPointPercentage.Find(formula).Describe(code));
    }

    [Theory]
    [InlineData("FIN+", FormulaStep.Race)]
    [InlineData("CTS+", FormulaStep.Race)]
    [InlineData("STR+", FormulaStep.Race)]
    [InlineData("SER+", FormulaStep.Series)]
    public void Find_BoatCount_OnlyReplacedInHighPointPercentage(string formula, FormulaStep step)
    {
        Assert.Equal(step, FormulaSet.HighPointPercentage.Find(formula).Step);
        Assert.IsType<HighPointPlacesBehindFormula>(FormulaSet.HighPointPercentage.Find(formula));
        Assert.Same(FormulaSet.Standard.Find(formula), FormulaSet.HighPoint.Find(formula));
    }

    private static Scenario HppA() => Scenario.With(ScoringCalculatorType.HighPointPercentage)
        .Code(Code("DNF", "FIN+", 1))
        .Code(Code("RET", "FIN+", 1));

    private static ScoreCode Code(string name, string formula, decimal value) => new()
    {
        Name = name,
        Formula = formula,
        FormulaValue = value,
        CameToStart = true,
        Started = true,
        Finished = name == "RET",
        PreserveResult = true,
        AdjustOtherScores = true,
        Discardable = true
    };
}
