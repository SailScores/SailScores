using SailScores.Core.Scoring;
using SailScores.Web.Extensions;
using SailScores.Web.Models.SailScores;
using Xunit;

namespace SailScores.Test.Unit.Web.Models;

public class RaceScoreCodeWarningTests
{
    [Fact]
    public void Message_SeveralCodes_ListsThemAll()
    {
        var warning = new RaceScoreCodeWarning
        {
            SeriesName = "Summer",
            ScoringSystemName = "Club Low Point",
            Codes = ["DNX", "DNY", "DNZ"]
        };

        Assert.StartsWith("DNX, DNY and DNZ aren't in the scoring system for Summer (Club Low Point), so that series scores them",
            warning.Message);
    }

    [Fact]
    public void DisplayDescription_CodeNotInSystem_SaysWhatScoredIt()
    {
        var summary = new ScoreCodeSummary
        {
            Name = "DNC", Description = "Did not come to starting area", NotInScoringSystem = true
        };

        Assert.Equal("Scored as DNC", summary.DisplayDescription());
    }

    [Fact]
    public void DisplayDescription_CodeInSystem_UsesDescription()
    {
        var summary = new ScoreCodeSummary { Name = "DNF", Description = "Did not finish" };

        Assert.Equal("Did not finish", summary.DisplayDescription());
    }
}
