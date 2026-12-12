using SailScores.Api.Enumerations;
using SailScores.Core.Model;
using SailScores.Core.Scoring;
using Xunit;

namespace SailScores.Test.Unit.Core.Scoring;

public class SummaryRollupValidationTests
{
    private static ScoringSystem System(ScoringCalculatorType? type) =>
        new() { Name = "Club System", CalculatorType = type };

    [Theory]
    [InlineData(ScoringCalculatorType.HighPointPercentage)]
    [InlineData(ScoringCalculatorType.CoxSprague)]
    public void GetSummaryRollupError_ScoreAsRaceWithPercentOfPossibleSystem_ReturnsMessage(
        ScoringCalculatorType type)
    {
        var error = ScoringCalculatorRegistry.GetSummaryRollupError(
            SummaryRollupMode.ChildScoreAsRace, System(type));

        Assert.NotNull(error);
        Assert.Contains("Club System", error);
    }

    [Theory]
    [InlineData(SummaryRollupMode.ChildRaces)]
    [InlineData(SummaryRollupMode.ChildRankAsRace)]
    public void GetSummaryRollupError_OtherModesWithHighPointPercentage_ReturnsNull(
        SummaryRollupMode mode)
    {
        Assert.Null(ScoringCalculatorRegistry.GetSummaryRollupError(
            mode, System(ScoringCalculatorType.HighPointPercentage)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(ScoringCalculatorType.AppendixA)]
    [InlineData(ScoringCalculatorType.TopXHighPoint)]
    [InlineData(ScoringCalculatorType.Varc2026)]
    [InlineData(ScoringCalculatorType.LowPointAverageInclDnc)]
    public void GetSummaryRollupError_ScoreAsRaceWithSummingSystem_ReturnsNull(
        ScoringCalculatorType? type)
    {
        Assert.Null(ScoringCalculatorRegistry.GetSummaryRollupError(
            SummaryRollupMode.ChildScoreAsRace, System(type)));
    }

    [Fact]
    public void GetSummaryRollupError_NoSystem_ReturnsNull()
    {
        Assert.Null(ScoringCalculatorRegistry.GetSummaryRollupError(
            SummaryRollupMode.ChildScoreAsRace, null));
    }
}
