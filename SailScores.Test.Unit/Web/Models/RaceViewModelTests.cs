using System.Collections.Generic;
using SailScores.Core.Model;
using SailScores.Web.Models.SailScores;
using Xunit;

namespace SailScores.Test.Unit.Web.Models;

public class RaceViewModelTests
{
    private static List<ScoreViewModel> Scores(int count)
    {
        var scores = new List<ScoreViewModel>();
        for (var i = 0; i < count; i++)
        {
            scores.Add(new ScoreViewModel { Competitor = new Competitor { Name = "Jane Smith" } });
        }
        return scores;
    }

    [Fact]
    public void LinkPreviewDescription_WithFleetAndScores_CountsBoatsWithoutNames()
    {
        var race = new RaceViewModel { Fleet = new Fleet { Name = "ILCA 4" }, Scores = Scores(12) };

        Assert.Equal("ILCA 4 race results: 12 boats.", race.LinkPreviewDescription);
    }

    [Fact]
    public void LinkPreviewDescription_OneBoat_UsesSingular()
    {
        var race = new RaceViewModel { Fleet = new Fleet { Name = "ILCA 4" }, Scores = Scores(1) };

        Assert.Equal("ILCA 4 race results: 1 boat.", race.LinkPreviewDescription);
    }

    [Fact]
    public void LinkPreviewDescription_NoFleetOrScores_IsStillSet()
    {
        Assert.Equal("Race results.", new RaceViewModel().LinkPreviewDescription);
    }
}
