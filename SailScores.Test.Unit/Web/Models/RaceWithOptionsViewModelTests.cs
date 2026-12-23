using Microsoft.AspNetCore.Mvc.ModelBinding;
using SailScores.Web.Models.SailScores;
using Xunit;

namespace SailScores.Test.Unit.Web.Models;

public class RaceWithOptionsViewModelTests
{
    private static ModelStateDictionary WithError(string key)
    {
        var state = new ModelStateDictionary();
        state.AddModelError(key, "bad");
        return state;
    }

    [Theory]
    [InlineData("PhrfTotB")]
    [InlineData("CourseDistance")]
    [InlineData("StartTime")]
    [InlineData("Weather.Temperature")]
    public void HasOptionalFieldErrors_ErrorInOptionalField_ReturnsTrue(string key)
    {
        Assert.True(RaceWithOptionsViewModel.HasOptionalFieldErrors(WithError(key)));
    }

    [Theory]
    [InlineData("FleetId")]
    [InlineData("Order")]
    [InlineData("Scores[0].Place")]
    [InlineData("NameOther")]
    [InlineData("")]
    public void HasOptionalFieldErrors_ErrorElsewhere_ReturnsFalse(string key)
    {
        Assert.False(RaceWithOptionsViewModel.HasOptionalFieldErrors(WithError(key)));
    }

    [Fact]
    public void HasOptionalFieldErrors_OptionalFieldValidOrNoState_ReturnsFalse()
    {
        var state = new ModelStateDictionary();
        state.SetModelValue("PhrfTotB", "550", "550");

        Assert.False(RaceWithOptionsViewModel.HasOptionalFieldErrors(state));
        Assert.False(RaceWithOptionsViewModel.HasOptionalFieldErrors(null));
    }
}
