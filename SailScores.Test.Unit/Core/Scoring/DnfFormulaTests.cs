using System;
using System.Linq;
using SailScores.Api.Enumerations;
using SailScores.Core.Model;
using SailScores.Core.Scoring;
using SailScores.Test.Unit.Core.Scoring.Scenarios;
using Xunit;

namespace SailScores.Test.Unit.Core.Scoring;

// DNF scored with PLC% or PLC+, which need the DNF score. Scoring used to recurse until the
// stack overflowed, so a failure here can end the test run instead of failing one test.
public class DnfFormulaTests
{
    [Theory]
    [InlineData(ScoringCalculatorType.AppendixA, "PLC%", null, "DNF 4")]
    [InlineData(ScoringCalculatorType.AppendixA, "PLC+", null, "DNF 4")]
    [InlineData(ScoringCalculatorType.AppendixA, "COD", "ZFP", "DNF 4")]
    [InlineData(ScoringCalculatorType.AppendixA, "COD", "DPI", "DNF 4")]
    [InlineData(ScoringCalculatorType.HighPointPercentage, "PLC%", null, "DNF 0")]
    [InlineData(ScoringCalculatorType.HighPointPercentage, "PLC+", null, "DNF 0")]
    [InlineData(ScoringCalculatorType.HighPointPercentage, "COD", "ZFP", "DNF 0")]
    public void CalculateResults_DnfDependsOnDnfScore_ScoresDefaultDnf(
        ScoringCalculatorType calculator, string formula, string scoreLike, string expected)
    {
        var results = Scenario.With(calculator).Code(Code("DNF", formula, scoreLike))
            .Race("A:1 B:2 C:DNF").Score();

        ScenarioAssert.Scores(results, "C", expected);
        ScenarioAssert.Ranks(results, "A", "B", "C");
    }

    [Theory]
    [InlineData(ScoringCalculatorType.AppendixA, "ZFP 2.8")]
    [InlineData(ScoringCalculatorType.HighPointPercentage, "ZFP 1")]
    public void CalculateResults_PenaltyWhenDnfDependsOnDnfScore_UsesDefaultDnf(
        ScoringCalculatorType calculator, string expected)
    {
        var results = Scenario.With(calculator).Code(Code("DNF", "COD", "ZFP"))
            .Race("A:1 B:ZFP@2 C:3").Score();

        ScenarioAssert.Scores(results, "B", expected);
    }

    // An undefined DNF is looked up as DNC.
    [Theory]
    [InlineData(ScoringCalculatorType.AppendixA, "DNC 3")]
    [InlineData(ScoringCalculatorType.HighPointPercentage, "DNC 0")]
    public void CalculateResults_NoDnfAndDncDependsOnDnfScore_ScoresDefaultDnf(
        ScoringCalculatorType calculator, string expected)
    {
        var scenario = Scenario.With(calculator).Code(Code("DNC", "PLC%"));
        scenario.System.ScoreCodes = scenario.System.ScoreCodes.Where(c => c.Name != "DNF").ToList();

        var results = scenario.Race("A:1 B:2 C:DNC").Score();

        ScenarioAssert.Scores(results, "C", expected);
    }

    [Theory]
    [InlineData("DNF", "PLC%", null, true)]
    [InlineData("dnf", "plc+", null, true)]
    [InlineData("DNF", "COD", "ZFP", true)]
    [InlineData("DNF", "COD", "RET", false)]
    [InlineData("DNF", "COD", "DNF", false)]
    [InlineData("DNF", "COD", null, false)]
    [InlineData("DNF", "CTS+", null, false)]
    [InlineData("SCP", "PLC%", null, false)]
    public void MakesDnfDependOnItself_SavedCode_ChecksWhatDnfScoresLike(
        string name, string formula, string scoreLike, bool expected)
    {
        var system = new ScoringSystem
        {
            ScoreCodes = [Code("RET", "CTS+")],
            InheritedScoreCodes = [Code("DNF", "CTS+"), Code("ZFP", "PLC%")]
        };

        Assert.Equal(expected, DnfFormulaCheck.MakesDnfDependOnItself(system, Code(name, formula, scoreLike)));
    }

    [Theory]
    [InlineData("RET", true)]
    [InlineData("SCP", false)]
    public void MakesDnfDependOnItself_DnfScoresLikeAnotherCode_ChecksThatCode(string name, bool expected)
    {
        var system = new ScoringSystem
        {
            ScoreCodes = [Code("DNF", "COD", "RET"), Code("RET", "CTS+")]
        };

        Assert.Equal(expected, DnfFormulaCheck.MakesDnfDependOnItself(system, Code(name, "PLC%")));
    }

    private static ScoreCode Code(string name, string formula, string scoreLike = null) => new()
    {
        Id = Guid.NewGuid(),
        Name = name,
        Formula = formula,
        ScoreLike = scoreLike,
        FormulaValue = formula == "PLC%" ? 20 : 1,
        CameToStart = name != "DNC",
        Started = name != "DNC",
        Finished = false,
        PreserveResult = false,
        AdjustOtherScores = true,
        Discardable = true
    };
}
