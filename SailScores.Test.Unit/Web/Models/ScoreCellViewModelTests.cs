using SailScores.Core.FlatModel;
using SailScores.Web.Models.SailScores;
using Xunit;

namespace SailScores.Test.Unit.Web.Models;

public class ScoreCellViewModelTests
{
    [Fact]
    public void IsUncountedDnc_LinearSystemWithCountedZero_IsFalse()
    {
        var cell = new ScoreCellViewModel
        {
            Result = new FlatCalculatedScore { Code = "DNC", ScoreValue = 0m },
            IsPercentSystem = true,
            DncCountsWhenNotDiscarded = true
        };

        Assert.False(cell.IsUncountedDnc);
    }

    [Fact]
    public void IsUncountedDnc_ExistingHighPointPercentage_IsTrue()
    {
        var cell = new ScoreCellViewModel
        {
            Result = new FlatCalculatedScore { Code = "DNC", ScoreValue = 0m },
            IsPercentSystem = true
        };

        Assert.True(cell.IsUncountedDnc);
    }
}
