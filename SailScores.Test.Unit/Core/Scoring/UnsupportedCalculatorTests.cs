using SailScores.Api.Enumerations;
using SailScores.Core.Model;
using SailScores.Core.Scoring;
using System.Linq;
using Xunit;

namespace SailScores.Test.Unit.Core.Scoring;

// A calculator type this build doesn't know, as when a newer build sharing the database adds
// one. Scoring must refuse it rather than fall back to another calculator.
public class UnsupportedCalculatorTests
{
    private const ScoringCalculatorType Unknown = (ScoringCalculatorType)9999;

    [Fact]
    public void Get_UnknownType_Throws()
    {
        var ex = Assert.Throws<UnsupportedScoringCalculatorException>(
            () => ScoringCalculatorRegistry.Get(Unknown));
        Assert.Equal(Unknown, ex.CalculatorType);
    }

    [Fact]
    public void Get_Null_ReturnsDefault()
    {
        Assert.Equal(ScoringCalculatorRegistry.DefaultCalculatorType,
            ScoringCalculatorRegistry.Get(null).CalculatorType);
    }

    [Fact]
    public void Find_UnknownType_ReturnsNull()
    {
        Assert.Null(ScoringCalculatorRegistry.Find(Unknown));
        Assert.Equal(ScoringCalculatorType.Hms2022,
            ScoringCalculatorRegistry.Find(ScoringCalculatorType.Hms2022).CalculatorType);
    }

    [Fact]
    public void IsSupported_KnownNullAndUnknown()
    {
        Assert.True(ScoringCalculatorRegistry.IsSupported(ScoringCalculatorType.AppendixA));
        Assert.True(ScoringCalculatorRegistry.IsSupported(null));
        Assert.False(ScoringCalculatorRegistry.IsSupported(Unknown));
    }

    [Fact]
    public void CreateCalculator_UnknownType_Throws()
    {
        Assert.Throws<UnsupportedScoringCalculatorException>(
            () => ScoringCalculatorRegistry.CreateCalculator(Unknown, new ScoringSystem()));
    }

    [Fact]
    public void RemoveUnusedSettings_UnknownType_KeepsEverything()
    {
        var settings = new ScoringSystemSettings { PromoteCount = 6, MinimumCompetitors = 3 };

        var kept = ScoringCalculatorRegistry.RemoveUnusedSettings(settings, Unknown);

        Assert.Equal(6, kept.PromoteCount);
        Assert.Equal(3, kept.MinimumCompetitors);
    }

    [Fact]
    public void GetValidationErrors_ChildOfUnknownParent_ReturnsOnlyUnsupportedError()
    {
        var parent = new ScoringSystem { Name = "Future", CalculatorType = Unknown };
        var child = new ScoringSystem { Name = "Club child", ParentSystem = parent };

        var errors = ScoringCalculatorRegistry.GetValidationErrors(child, parent).ToList();

        var error = Assert.Single(errors);
        Assert.Equal(nameof(ScoringSystem.CalculatorType), error.PropertyName);
        Assert.Contains("Future", error.Message);
    }

    [Fact]
    public void GetSummaryRollupError_UnknownType_ReturnsUnsupportedMessage()
    {
        var system = new ScoringSystem { Name = "Future", CalculatorType = Unknown };

        var error = ScoringCalculatorRegistry.GetSummaryRollupError(
            SummaryRollupMode.ChildScoreAsRace, system);

        Assert.Contains("Future", error);
    }
}
