using System;
using System.Collections.Generic;
using System.Linq;
using SailScores.Core.FlatModel;
using SailScores.Web.Models.SailScores;
using Xunit;

namespace SailScores.Test.Unit.Web.Models;

public class TeamResultsViewModelTests
{
    private sealed record Stage(string Name, FlatTeamResults Teams);

    private static readonly DateTime Saturday = new(2026, 11, 14);
    private static readonly DateTime Sunday = new(2026, 11, 15);

    private static Stage MakeStage(string name, int? displayOrder, params (DateTime Date, int Flight, bool Sailed)[] races) =>
        new(name, new FlatTeamResults
        {
            DisplayOrder = displayOrder,
            Races = races.Select(r => new FlatTeamRace { Date = r.Date, Flight = r.Flight, Sailed = r.Sailed }).ToList()
        });

    private static List<string> Order(params Stage[] stages) =>
        TeamResultsViewModel.OrderStages(stages, s => s.Teams, s => s.Name).Select(s => s.Name).ToList();

    [Fact]
    public void OrderStages_NoneNumbered_SailedMostRecentlyFirst()
    {
        var names = Order(
            MakeStage("Round Robin", null, (Saturday, 1, true), (Sunday, 9, true)),
            MakeStage("Final", null, (Sunday, 15, true)),
            MakeStage("Petit-Final", null, (Sunday, 14, true)),
            MakeStage("Final Four", null, (Sunday, 12, true)));

        Assert.Equal(["Final", "Petit-Final", "Final Four", "Round Robin"], names);
    }

    [Fact]
    public void OrderStages_Numbered_FirstThenTheRestBySailing()
    {
        var names = Order(
            MakeStage("Round Robin", null, (Sunday, 9, true)),
            MakeStage("Final", 1, (Sunday, 13, true)),
            MakeStage("Petit-Final", 2, (Sunday, 15, true)),
            MakeStage("Semi-finals", null, (Sunday, 12, true)));

        Assert.Equal(["Final", "Petit-Final", "Semi-finals", "Round Robin"], names);
    }

    [Fact]
    public void OrderStages_RacesToSailAndCarried_DoNotCount()
    {
        var finalFour = MakeStage("Final Four", null, (Sunday, 12, true));
        finalFour.Teams.Races.Add(new FlatTeamRace { Date = Sunday, Flight = 20, Sailed = false });
        var final = MakeStage("Final", null, (Sunday, 13, true));
        final.Teams.Races.Add(new FlatTeamRace { Date = Sunday, Flight = 30, Sailed = true, CarriedFrom = "Final Four" });
        var roundRobin = MakeStage("Round Robin", null, (Saturday, 9, true));

        Assert.Equal(["Final", "Final Four", "Round Robin"], Order(roundRobin, finalFour, final));
    }

    [Fact]
    public void SameGrid_SameCellsInAnyOrder_True()
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var counted = new List<FlatHeadToHead>
        {
            new() { TeamId = a, OpponentId = b, Wins = 1, Races = 2 },
            new() { TeamId = b, OpponentId = a, Wins = 1, Races = 2 }
        };
        var all = new List<FlatHeadToHead> { counted[1], counted[0] };

        Assert.True(TeamResultsViewModel.SameGrid(counted, all));
    }

    [Fact]
    public void SameGrid_MoreRacesInAll_False()
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var counted = new List<FlatHeadToHead> { new() { TeamId = a, OpponentId = b, Wins = 1, Races = 1 } };
        var all = new List<FlatHeadToHead> { new() { TeamId = a, OpponentId = b, Wins = 1, Races = 2 } };

        Assert.False(TeamResultsViewModel.SameGrid(counted, all));
    }

    [Theory]
    [InlineData("2026 Fall Team Race Final", "Final")]
    [InlineData("Fall Team Race Final", "Final")]
    [InlineData("2026 Fall Team Race MC Scows", "MC Scows")]
    [InlineData("Fall Team Race", "Fall Team Race")]
    [InlineData("Gold Fleet", "Gold Fleet")]
    public void StageLabel_LeavesOutSeasonAndRegatta(string seriesName, string expected)
    {
        Assert.Equal(expected, TeamResultsViewModel.StageLabel(seriesName, "Fall Team Race", "2026"));
    }

    private static readonly FlatTeam Harbor = new() { Id = Guid.NewGuid(), Name = "Harbor Point", ShortName = "HPT" };
    private static readonly FlatTeam Fox = new() { Id = Guid.NewGuid(), Name = "Fox River Sailing Association" };

    [Theory]
    [InlineData("HPT", "Harbor Point")]
    [InlineData(" hpt ", "Harbor Point")]
    [InlineData("harbor point", "Harbor Point")]
    [InlineData("Fox River Sailing Association", "Fox River Sailing Association")]
    public void FindTeam_ShortNameOrName_IgnoringCase(string key, string expected)
    {
        Assert.Equal(expected, TeamResultsViewModel.FindTeam([Harbor, Fox], key)?.Name);
    }

    [Fact]
    public void FindTeam_Id_FindsTeam()
    {
        Assert.Same(Harbor, TeamResultsViewModel.FindTeam([Harbor, Fox], Harbor.Id.ToString()));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("XYZ")]
    public void FindTeam_BlankOrUnknown_Null(string key)
    {
        Assert.Null(TeamResultsViewModel.FindTeam([Harbor, Fox], key));
    }

    [Fact]
    public void RaceIsFor_PortStarboardOrNoTeam()
    {
        var race = new FlatTeamRace { PortTeamId = Harbor.Id, StarboardTeamId = Fox.Id };

        Assert.True(TeamResultsViewModel.RaceIsFor(race, null));
        Assert.True(TeamResultsViewModel.RaceIsFor(race, Harbor.Id));
        Assert.True(TeamResultsViewModel.RaceIsFor(race, Fox.Id));
        Assert.False(TeamResultsViewModel.RaceIsFor(race, Guid.NewGuid()));
    }

    [Theory]
    [InlineData("EightyPercent", true, false, "Completed. Round robins 80% sailed count.")]
    [InlineData("CompleteRoundRobins", false, false, "Complete round robins count.")]
    [InlineData("AllRaces", true, false, "Completed. Every race counts.")]
    [InlineData("AllRaces", false, false, "Every race counts.")]
    [InlineData(null, false, false, "Every race counts.")]
    [InlineData("CompleteRoundRobins", false, true, "Complete round robins count. Ranked by percent wins.")]
    public void RankingNote_ByBasis(string basis, bool completed, bool byPercentage, string expected)
    {
        var teams = new FlatTeamResults { RankingBasis = basis, IsCompleted = completed, RankedByPercentage = byPercentage };

        Assert.Equal(expected, TeamResultsViewModel.RankingNote(teams, 5));
    }

    [Fact]
    public void RankingNote_NothingSailed_SaysSo()
    {
        Assert.Equal("No races sailed yet.",
            TeamResultsViewModel.RankingNote(new FlatTeamResults { RankingBasis = "CompleteRoundRobins" }, 0));
    }

    [Theory]
    [InlineData("EightyPercent", true, "Round robin 4: 5 of 6 sailed, counts.")]
    [InlineData("EightyPercent", false, "Round robin 4: 5 of 6 sailed, only breaks ties.")]
    [InlineData("CompleteRoundRobins", false, "Round robin 4: 5 of 6 sailed, counts once complete.")]
    [InlineData("AllRaces", true, "Round robin 4: 5 of 6 sailed.")]
    public void RoundRobinNote_ByBasis(string basis, bool counted, string expected)
    {
        var roundRobin = new FlatRoundRobin { Number = 4, Sailed = 5, Scheduled = 6, Counted = counted };

        Assert.Equal(expected, TeamResultsViewModel.RoundRobinNote(roundRobin, basis));
    }
}
