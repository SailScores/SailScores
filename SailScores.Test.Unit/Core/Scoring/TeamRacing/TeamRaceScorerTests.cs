using System;
using System.Linq;
using SailScores.Api.Enumerations;
using SailScores.Core.Scoring.TeamRacing;
using Xunit;

namespace SailScores.Test.Unit.Core.Scoring.TeamRacing;

// RRS D3.4: the lower total wins; on equal totals the team without first place wins. Boats'
// points come from the series' scoring (TR+), so here a boat's points are given directly.
public class TeamRaceScorerTests
{
    private static readonly Guid Port = Guid.NewGuid();
    private static readonly Guid Starboard = Guid.NewGuid();

    // "1 4 5" is a side's places, each scoring its place; "6:DNF" is points with no place.
    private static TeamRace Race(string port, string starboard, bool sailed = true) => new(
        Guid.NewGuid(), 1, Port, Starboard, sailed,
        Boats(port, TeamSide.Port).Concat(Boats(starboard, TeamSide.Starboard)).ToList());

    private static TeamRaceBoat[] Boats(string results, TeamSide side) =>
        results.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(r =>
            {
                var parts = r.Split(':');
                var points = decimal.Parse(parts[0]);
                int? place = parts.Length > 1 ? null : (int)points;
                return new TeamRaceBoat(Guid.NewGuid(), side, place, points);
            })
            .ToArray();

    [Fact]
    public void Score_LowerTotalWins()
    {
        var result = TeamRaceScorer.Score(Race("1 4 5", "2 3 6"), boatsPerTeam: 3);

        Assert.Equal(10m, result.PortPoints);
        Assert.Equal(11m, result.StarboardPoints);
        Assert.Equal(TeamSide.Port, result.Winner);
        Assert.Equal(Port, result.WinnerTeamId);
        Assert.Equal(Starboard, result.LoserTeamId);
        Assert.False(result.WonWithoutFirstPlace);
    }

    // 2v2: 1 and 4 against 2 and 3, 5 points each.
    [Fact]
    public void Score_EqualTotals_TeamWithoutFirstPlaceWins()
    {
        var result = TeamRaceScorer.Score(Race("1 4", "2 3"), boatsPerTeam: 2);

        Assert.Equal(TeamSide.Starboard, result.Winner);
        Assert.True(result.WonWithoutFirstPlace);
    }

    // OCS without returning: her place + 10 (D3.1(b)), scored by TR+ before the team step.
    [Fact]
    public void Score_PenaltyPointsCount()
    {
        var result = TeamRaceScorer.Score(Race("1 2 13:OCS", "4 5 6"), boatsPerTeam: 3);

        Assert.Equal(16m, result.PortPoints);
        Assert.Equal(TeamSide.Starboard, result.Winner);
    }

    // A team that sails a boat short scores the missing boat as not finishing: 6 in a 3v3.
    [Fact]
    public void Score_TeamShortABoat_MissingBoatScoresBoatsEntitled()
    {
        var result = TeamRaceScorer.Score(Race("1 2", "3 4 5"), boatsPerTeam: 3);

        Assert.Equal(9m, result.PortPoints);
        Assert.Equal(TeamSide.Port, result.Winner);
    }

    [Fact]
    public void Score_NotSailed_NoWinner()
    {
        var result = TeamRaceScorer.Score(Race("", "", sailed: false), boatsPerTeam: 3);

        Assert.Null(result.Winner);
        Assert.Equal(0m, result.PortPoints);
    }

    [Fact]
    public void Score_EqualTotalsWithNoFinisher_NotAMatch()
    {
        var result = TeamRaceScorer.Score(Race("6:DNF 6:DNF 6:DNF", "6:DNS 6:DNS 6:DNS"), boatsPerTeam: 3);

        Assert.Null(result.Winner);
        Assert.True(result.NoFinisher);
        Assert.False(result.Counts);
    }

    // Unequal totals don't decide a race no boat finished.
    [Fact]
    public void Score_UnequalTotalsWithNoFinisher_NotAMatch()
    {
        var result = TeamRaceScorer.Score(Race("16:OCS 6:DNF 6:DNF", "6:DNF 6:DNF 6:DNF"), boatsPerTeam: 3);

        Assert.Null(result.Winner);
        Assert.False(result.Counts);
    }
}
