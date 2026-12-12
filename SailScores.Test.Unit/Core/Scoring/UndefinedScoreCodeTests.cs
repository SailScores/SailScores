using SailScores.Api.Enumerations;
using SailScores.Core.Model;
using SailScores.Core.Scoring;
using SailScores.Test.Unit.Core.Scoring.Scenarios;
using System.Collections.Generic;
using Xunit;

namespace SailScores.Test.Unit.Core.Scoring;

// A code the series' scoring system doesn't define is scored with the default code; the
// code summary records that so editors can be warned.
public class UndefinedScoreCodeTests
{
    private static Scenario AppendixA() =>
        Scenario.With(ScoringCalculatorType.AppendixA).Discards("0");

    [Fact]
    public void CodesUsed_CodeNotInSystem_MarkedAndNamesDefaultCode()
    {
        var results = AppendixA().Race("A:DNX B:1 C:2").Score();

        var summary = results.Results.ScoreCodesUsed["DNX"];
        Assert.True(summary.NotInScoringSystem);
        Assert.Equal("DNC", summary.Name);
    }

    [Fact]
    public void CodesUsed_CodeInSystem_NotMarked()
    {
        var results = AppendixA().Race("A:DNF B:1 C:2").Score();

        Assert.False(results.Results.ScoreCodesUsed["DNF"].NotInScoringSystem);
    }

    [Fact]
    public void CodesUsed_CustomCodeAdded_NotMarked()
    {
        var code = new ScoreCode
        {
            Name = "DNX", Description = "Custom", Formula = "FIN+", FormulaValue = 1,
            Discardable = true, CameToStart = false, Started = false, Finished = false
        };
        var results = AppendixA().Code(code).Race("A:DNX B:1 C:2").Score();

        Assert.False(results.Results.ScoreCodesUsed["DNX"].NotInScoringSystem);
    }

    [Fact]
    public void IsDefined_InheritedCode_True()
    {
        var system = new ScoringSystem
        {
            ScoreCodes = new List<ScoreCode>(),
            InheritedScoreCodes = new List<ScoreCode> { new() { Name = "DNX" } }
        };

        Assert.True(ScoreCodeDefinitions.IsDefined(system, "dnx"));
    }

    [Theory]
    [InlineData("DNX", false)]
    [InlineData("NHC", true)]
    [InlineData("", true)]
    public void IsDefined_EmptySystem_OnlyNhcAndBlankCount(string code, bool expected)
    {
        var system = new ScoringSystem { ScoreCodes = new List<ScoreCode>() };

        Assert.Equal(expected, ScoreCodeDefinitions.IsDefined(system, code));
    }
}
