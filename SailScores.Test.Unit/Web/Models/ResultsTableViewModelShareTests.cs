using SailScores.Api.Enumerations;
using SailScores.Core.FlatModel;
using SailScores.Web.Models.SailScores;
using Xunit;

namespace SailScores.Test.Unit.Web.Models;

public class ResultsTableViewModelShareTests
{
    private static readonly FlatCompetitor Competitor = new()
    {
        Name = "Jane Smith",
        SailNumber = "101",
        BoatName = "Blue",
        AlternativeSailNumber = "ALT7"
    };

    private static ResultsTableViewModel MakeTable(bool isPercentSystem = false, bool unrankedShowsPoints = false) =>
        new()
        {
            Results = new FlatResults { IsPercentSystem = isPercentSystem, UnrankedShowsPoints = unrankedShowsPoints }
        };

    [Fact]
    public void GetCompetitorLabels_WideRules_LeaveOutHiddenColumnsOnly()
    {
        var table = MakeTable();
        table.CompetitorNameVisibility = ColumnVisibility.Hidden;
        table.BoatNameVisibility = ColumnVisibility.OnLargerScreens;

        Assert.Equal(new[] { "101", "Blue" }, table.GetCompetitorLabels(Competitor));
    }

    [Fact]
    public void GetCompetitorLabels_AlwaysShownOnly_LeavesOutLargerScreenColumns()
    {
        var table = MakeTable();
        table.BoatNameVisibility = ColumnVisibility.OnLargerScreens;

        Assert.Equal(new[] { "Jane Smith", "101" }, table.GetCompetitorLabels(Competitor, alwaysShownOnly: true));
    }

    [Fact]
    public void GetCompetitorLabels_SameValueInTwoColumns_ListsItOnce()
    {
        var table = MakeTable();
        var competitor = new FlatCompetitor { Name = "101", SailNumber = "101" };

        Assert.Equal(new[] { "101" }, table.GetCompetitorLabels(competitor));
    }

    [Fact]
    public void GetTotalDisplay_ScoredCompetitor_UsesPageFormat()
    {
        var total = MakeTable().GetTotalDisplay(new FlatSeriesScore { TotalScore = 76.1000m });

        Assert.Equal(new ResultsTotalDisplay("76.1", false), total);
    }

    [Fact]
    public void GetTotalDisplay_NoScore_IsBlank()
    {
        Assert.Equal(new ResultsTotalDisplay(string.Empty, false), MakeTable().GetTotalDisplay(null));
    }

    [Fact]
    public void GetTotalDisplay_PercentSystemWithTotal_ShowsTotal()
    {
        var score = new FlatSeriesScore { TotalScore = 71.1234m, Average = 60m };

        Assert.Equal(new ResultsTotalDisplay("71.123", false), MakeTable(true).GetTotalDisplay(score));
    }

    [Fact]
    public void GetTotalDisplay_PercentSystemUnrankedShowsPoints_ShowsMutedPoints()
    {
        var score = new FlatSeriesScore { PointsEarned = 12m, Average = 60m };

        Assert.Equal(new ResultsTotalDisplay("12", true), MakeTable(true, true).GetTotalDisplay(score));
    }

    [Fact]
    public void GetTotalDisplay_PercentSystemOnlyAverage_ShowsMutedAverage()
    {
        var score = new FlatSeriesScore { Average = 60.5m };

        Assert.Equal(new ResultsTotalDisplay("60.5", true), MakeTable(true).GetTotalDisplay(score));
    }

    [Fact]
    public void GetTotalDisplay_PercentSystemNothingScored_ShowsDash()
    {
        Assert.Equal(new ResultsTotalDisplay("—", false), MakeTable(true).GetTotalDisplay(new FlatSeriesScore()));
    }
}
