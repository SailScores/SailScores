using System;
using System.Collections.Generic;
using System.Linq;
using SailScores.Api.Enumerations;
using SailScores.Core.Scoring.TeamRacing;
using Xunit;

namespace SailScores.Test.Unit.Core.Scoring.TeamRacing;

// RRS D4.3 and D4.4 (2025-2028): rank by race wins (or percentage won when teams have sailed
// different numbers of races), ties broken with the stage's results only.
public class RoundRobinRankerTests
{
    private readonly Dictionary<string, Guid> _ids = "ABCDEF".ToDictionary(c => c.ToString(), _ => Guid.NewGuid());
    private int _sequence;

    // "A>B 9-12": A (port) beat B, A scoring 9 points and B 12. "A-B": a race still to sail.
    private TeamRaceResult R(string text)
    {
        var sailed = text.Contains('>');
        var parts = text.Split(' ');
        var teams = parts[0].Split('>', '-');
        var race = new TeamRace(Guid.NewGuid(), ++_sequence, _ids[teams[0]], _ids[teams[1]], sailed, []);
        if (!sailed)
        {
            return new TeamRaceResult { Race = race };
        }
        var points = parts.Length > 1 ? parts[1].Split('-').Select(decimal.Parse).ToArray() : [10m, 11m];
        return new TeamRaceResult
        {
            Race = race,
            PortPoints = points[0],
            StarboardPoints = points[1],
            Winner = TeamSide.Port
        };
    }

    private RoundRobinRanking Rank(string teams, RoundRobinOptions options, params string[] races) =>
        RoundRobinRanker.Rank(teams.Select(t => _ids[t.ToString()]), races.Select(R).ToList(), options);

    private RoundRobinRanking Rank(string teams, params string[] races) => Rank(teams, null, races);

    private string Name(Guid id) => _ids.Single(kv => kv.Value == id).Key;

    private string Order(RoundRobinRanking ranking) => string.Concat(ranking.Standings.Select(s => Name(s.TeamId)));

    private static string Ranks(RoundRobinRanking ranking) => string.Join(",", ranking.Standings.Select(s => s.Rank));

    // A race no boat finished isn't a match: it doesn't count as sailed.
    [Fact]
    public void Rank_RaceWithNoFinisher_NotCounted()
    {
        var noFinisher = new TeamRaceResult
        {
            Race = new TeamRace(Guid.NewGuid(), ++_sequence, _ids["B"], _ids["A"], true, []),
            PortPoints = 18m,
            StarboardPoints = 18m,
            NoFinisher = true
        };
        var races = new[] { "A>B" }.Select(R).Append(noFinisher).ToList();

        var ranking = RoundRobinRanker.Rank(new[] { _ids["A"], _ids["B"] }, races, null);

        Assert.Equal(1, ranking.Standings.Single(s => s.TeamId == _ids["A"]).RacesSailed);
        Assert.Equal(new HeadToHead(1, 1), ranking.Grid[(_ids["A"], _ids["B"])]);
    }

    [Fact]
    public void Rank_CompleteRoundRobin_ByRaceWins()
    {
        var ranking = Rank("ABCD", "A>B", "A>C", "A>D", "B>C", "B>D", "C>D");

        Assert.Equal("ABCD", Order(ranking));
        Assert.Equal("1,2,3,4", Ranks(ranking));
        Assert.False(ranking.RankedByPercentage);
        Assert.Empty(ranking.TieBreaks);
        var a = ranking.Standings[0];
        Assert.Equal(3, a.RacesSailed);
        Assert.Equal(3m, a.Wins);
        Assert.Equal(1m, a.WinPercent);
        Assert.Equal(new HeadToHead(1, 1), ranking.Grid[(_ids["A"], _ids["B"])]);
        Assert.Equal(new HeadToHead(0, 1), ranking.Grid[(_ids["B"], _ids["A"])]);
    }

    // A and B on 2 wins, C and D on 1: each pair is split by the race between them (D4.4(a)(1)).
    [Fact]
    public void Rank_TwoTies_BrokenByWinsBetweenTiedTeams()
    {
        var ranking = Rank("ABCD", "A>B", "A>C", "D>A", "B>C", "B>D", "C>D");

        Assert.Equal("ABCD", Order(ranking));
        Assert.Equal(2, ranking.TieBreaks.Count);
        Assert.All(ranking.TieBreaks, n => Assert.Equal(TieBreakStep.WinsBetweenTiedTeams, n.Step));
        Assert.Equal(new[] { 1, 3 }, ranking.TieBreaks.Select(n => n.Place));
    }

    // A beat B, B beat C, C beat A: equal wins between them, so average points (D4.4(a)(2))
    // put B third; A and C start again (D4.4(c)) and C beat A.
    [Fact]
    public void Rank_ThreeWayTie_PartlyBrokenByPointsThenStartsAgain()
    {
        var ranking = Rank("ABC", "A>B 9-12", "B>C 10-11", "C>A 9-11");

        Assert.Equal("CAB", Order(ranking));
        Assert.Equal("1,2,3", Ranks(ranking));
        var points = ranking.TieBreaks[0];
        Assert.Equal(TieBreakStep.PointsBetweenTiedTeams, points.Step);
        Assert.Equal(10m, points.Values.Single(v => v.TeamId == _ids["A"]).Value);
        Assert.Equal(11m, points.Values.Single(v => v.TeamId == _ids["B"]).Value);
        var restart = ranking.TieBreaks[1];
        Assert.Equal(TieBreakStep.WinsBetweenTiedTeams, restart.Step);
        Assert.Equal(new[] { _ids["C"], _ids["A"] }, restart.TeamIds);
    }

    // A double round robin split 1-1 on equal points: the winner of the last race (D4.4(a)(3)).
    [Fact]
    public void Rank_TwoTeamsStillTied_WinnerOfTheLastRaceBetweenThem()
    {
        var ranking = Rank("AB", "A>B 10-11", "B>A 10-11");

        Assert.Equal("BA", Order(ranking));
        var note = Assert.Single(ranking.TieBreaks);
        Assert.Equal(TieBreakStep.LastRaceBetweenTiedTeams, note.Step);
        Assert.NotNull(note.RaceId);
    }

    // A and B haven't met: average points against common opponents (D4.4(b)). D hasn't sailed.
    [Fact]
    public void Rank_TiedTeamsHaveNotMet_PointsAgainstCommonOpponents()
    {
        var ranking = Rank("ABCD", "A>C 9-12", "B>C 10-11");

        Assert.True(ranking.RankedByPercentage);
        Assert.Equal("ABCD", Order(ranking));
        var note = Assert.Single(ranking.TieBreaks);
        Assert.Equal(TieBreakStep.PointsAgainstCommonOpponents, note.Step);
        Assert.Null(ranking.Standings[3].WinPercent);
    }

    // No race between them and no common opponents: the tie stands for a sail-off (D4.4(a)(5)).
    [Fact]
    public void Rank_TieThatCannotBeBroken_SharesTheRank()
    {
        var ranking = Rank("ABCD", "A>C", "B>D");

        Assert.Equal("1,1,3,3", Ranks(ranking));
        Assert.Equal(2, ranking.TieBreaks.Count(n => n.Step == TieBreakStep.NotBroken));
    }

    // Round robin 2 has 1 of its 3 races sailed. In progress it counts; once the stage has
    // ended it doesn't (fewer than 80%, D4.3(b)).
    [Fact]
    public void Rank_RoundRobinBelow80Percent_CountsOnlyWhileInProgress()
    {
        string[] races = ["A>B", "A>C", "B>C", "B>A 9-12", "A-C", "B-C"];

        var inProgress = Rank("ABC", races);
        var ended = Rank("ABC", new RoundRobinOptions { Counting = RoundRobinCounting.EightyPercent }, races);

        Assert.Equal(3, inProgress.Standings.Single(s => s.TeamId == _ids["A"]).RacesSailed);
        Assert.True(inProgress.RankedByPercentage);
        Assert.Equal("ABC", Order(ended));
        Assert.Equal(2, ended.Standings[0].RacesSailed);
        Assert.Equal(new[] { true, false }, ended.RoundRobins.Select(p => p.Counted));
        Assert.Equal(new RoundRobinProgress(2, 3, 1, false), ended.RoundRobins[1]);
    }

    // Counting complete round robins only: round robin 2 (1 of 3 sailed) doesn't count, but the
    // all-races grid shows its race.
    [Fact]
    public void Rank_CompleteRoundRobinsOnly_PartialRoundRobinLeftOutOfTheRanking()
    {
        var ranking = Rank("ABC", new RoundRobinOptions { Counting = RoundRobinCounting.CompleteRoundRobins },
            "A>B", "A>C", "B>C", "B>A", "A-C", "B-C");

        Assert.Equal("ABC", Order(ranking));
        Assert.All(ranking.Standings, s => Assert.Equal(2, s.RacesSailed));
        Assert.Equal(new[] { true, false }, ranking.RoundRobins.Select(p => p.Counted));
        Assert.Equal(new HeadToHead(1, 1), ranking.Grid[(_ids["A"], _ids["B"])]);
        Assert.Equal(new HeadToHead(1, 2), ranking.GridAllRaces[(_ids["A"], _ids["B"])]);
        Assert.Equal(new HeadToHead(1, 2), ranking.GridAllRaces[(_ids["B"], _ids["A"])]);
    }

    // A race nobody finished doesn't count and isn't a meeting: its resail is in round robin 1.
    [Fact]
    public void Rank_NoFinisherRace_ItsResailKeepsTheRoundRobin()
    {
        var noFinisher = new TeamRaceResult
        {
            Race = new TeamRace(Guid.NewGuid(), ++_sequence, _ids["A"], _ids["B"], true, []),
            NoFinisher = true
        };
        var races = new[] { noFinisher, R("A>B"), R("A>C"), R("B>C") };

        var ranking = RoundRobinRanker.Rank("ABC".Select(c => _ids[c.ToString()]), races,
            new RoundRobinOptions { Counting = RoundRobinCounting.CompleteRoundRobins });

        Assert.Equal(new RoundRobinProgress(1, 3, 3, true), Assert.Single(ranking.RoundRobins));
        Assert.False(ranking.RoundRobinOf.ContainsKey(noFinisher.Race.RaceId));
    }

    // D3.3(a): deducted wins come off the team's wins and aren't given to another team.
    [Fact]
    public void Rank_WinsDeducted_ComeOffTheTeamsWins()
    {
        var options = new RoundRobinOptions
        {
            WinsDeducted = new Dictionary<Guid, decimal> { [_ids["A"]] = 1.5m }
        };

        var ranking = Rank("ABC", options, "A>B", "A>C", "B>C");

        Assert.Equal("BAC", Order(ranking));
        var a = ranking.Standings.Single(s => s.TeamId == _ids["A"]);
        Assert.Equal(0.5m, a.Wins);
        Assert.Equal(1.5m, a.WinsDeducted);
    }
}
