using System;
using System.Collections.Generic;
using System.Linq;
using SailScores.Core.Scoring.TeamRacing;
using Xunit;

namespace SailScores.Test.Unit.Core.Scoring.TeamRacing;

public class RoundRobinSchedulerTests
{
    private static List<Guid> Teams(int count) => Enumerable.Range(0, count).Select(_ => Guid.NewGuid()).ToList();

    private static (Guid, Guid) Pair(ScheduledPairing p) =>
        p.PortTeamId.CompareTo(p.StarboardTeamId) < 0 ? (p.PortTeamId, p.StarboardTeamId) : (p.StarboardTeamId, p.PortTeamId);

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(10)]
    public void Suggest_OneRoundRobin_EachPairOnce(int teamCount)
    {
        var teams = Teams(teamCount);

        var races = RoundRobinScheduler.Suggest(teams, 1, 1);

        Assert.Equal(teamCount * (teamCount - 1) / 2, races.Count);
        Assert.Equal(races.Count, races.Select(Pair).Distinct().Count());
        Assert.All(races, r => Assert.NotEqual(r.PortTeamId, r.StarboardTeamId));
    }

    [Theory]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(9)]
    [InlineData(10)]
    public void Suggest_SidesBalanced(int teamCount)
    {
        var teams = Teams(teamCount);

        var races = RoundRobinScheduler.Suggest(teams, 1, 1);

        foreach (var team in teams)
        {
            var port = races.Count(r => r.PortTeamId == team);
            var starboard = races.Count(r => r.StarboardTeamId == team);
            Assert.InRange(Math.Abs(port - starboard), 0, 1);
        }
    }

    [Fact]
    public void Suggest_SecondRoundRobin_FlipsTheSides()
    {
        var teams = Teams(5);

        var races = RoundRobinScheduler.Suggest(teams, 2, 1);

        var first = races.Where(r => r.RoundRobin == 1).ToList();
        var second = races.Where(r => r.RoundRobin == 2).ToList();
        Assert.Equal(10, first.Count);
        Assert.Equal(
            first.Select(r => (r.StarboardTeamId, r.PortTeamId)).OrderBy(p => p).ToList(),
            second.Select(r => (r.PortTeamId, r.StarboardTeamId)).OrderBy(p => p).ToList());
        // The first round robin is finished before the second starts.
        Assert.True(first.Max(r => r.Flight) < second.Min(r => r.Flight));
    }

    [Theory]
    [InlineData(4, 2)]
    [InlineData(6, 2)]
    [InlineData(6, 3)]
    [InlineData(7, 3)]
    [InlineData(8, 2)]
    [InlineData(8, 4)]
    public void Suggest_Flights_NoTeamTwiceAndFull(int teamCount, int perFlight)
    {
        var teams = Teams(teamCount);

        var races = RoundRobinScheduler.Suggest(teams, 2, perFlight, firstFlight: 3);

        var flights = races.GroupBy(r => r.Flight).OrderBy(g => g.Key).ToList();
        Assert.Equal(3, flights[0].Key);
        Assert.Equal(Enumerable.Range(3, flights.Count), flights.Select(f => f.Key));
        foreach (var flight in flights)
        {
            var sailing = flight.SelectMany(r => new[] { r.PortTeamId, r.StarboardTeamId }).ToList();
            Assert.Equal(sailing.Count, sailing.Distinct().Count());
            Assert.InRange(flight.Count(), 1, perFlight);
        }
        // Most flights are full: no more short flights than round robins' ends need.
        Assert.True(flights.Count(f => f.Count() < perFlight) <= teamCount);
    }

    [Theory]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(8)]
    public void Suggest_OneRaceAtATime_NoTeamSailsBackToBack(int teamCount)
    {
        var teams = Teams(teamCount);

        var races = RoundRobinScheduler.Suggest(teams, 1, 1).OrderBy(r => r.Flight).ToList();

        var backToBack = races.Zip(races.Skip(1))
            .Count(p => new[] { p.First.PortTeamId, p.First.StarboardTeamId }
                .Intersect(new[] { p.Second.PortTeamId, p.Second.StarboardTeamId }).Any());
        Assert.InRange(backToBack, 0, 1);
    }

    [Fact]
    public void Suggest_TooFewTeams_Nothing()
    {
        Assert.Empty(RoundRobinScheduler.Suggest(Teams(1), 1, 1));
        Assert.Empty(RoundRobinScheduler.Suggest(Teams(4), 0, 1));
    }

    [Fact]
    public void Suggest_MoreRacesAtOnceThanPairs_CappedAtHalfTheTeams()
    {
        var races = RoundRobinScheduler.Suggest(Teams(4), 1, 5);

        Assert.All(races.GroupBy(r => r.Flight), f => Assert.InRange(f.Count(), 1, 2));
    }

    [Theory]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void Suggest_AfterAnEarlierRoundRobin_NumbersOnAndFlipsTheSides(int teamCount)
    {
        var teams = Teams(teamCount);
        var day1 = RoundRobinScheduler.Suggest(teams, 1, 1);

        var day2 = RoundRobinScheduler.Suggest(teams, 1, 1,
            earlierRaces: day1.Select(r => (r.PortTeamId, r.StarboardTeamId)).ToList());

        Assert.All(day2, r => Assert.Equal(2, r.RoundRobin));
        Assert.Equal(
            day1.Select(r => (r.StarboardTeamId, r.PortTeamId)).OrderBy(p => p).ToList(),
            day2.Select(r => (r.PortTeamId, r.StarboardTeamId)).OrderBy(p => p).ToList());
    }

    [Fact]
    public void Suggest_AfterTwoRoundRobins_MatchesTheThirdOfThree()
    {
        var teams = Teams(5);
        var allAtOnce = RoundRobinScheduler.Suggest(teams, 3, 1);
        var firstTwo = allAtOnce.Where(r => r.RoundRobin <= 2).Select(r => (r.PortTeamId, r.StarboardTeamId)).ToList();

        var third = RoundRobinScheduler.Suggest(teams, 1, 1, earlierRaces: firstTwo);

        Assert.All(third, r => Assert.Equal(3, r.RoundRobin));
        Assert.Equal(
            allAtOnce.Where(r => r.RoundRobin == 3).Select(r => (r.PortTeamId, r.StarboardTeamId)).OrderBy(p => p).ToList(),
            third.Select(r => (r.PortTeamId, r.StarboardTeamId)).OrderBy(p => p).ToList());
    }

    [Fact]
    public void Suggest_EarlierSidesEnteredByHand_EachPairSwaps()
    {
        var teams = Teams(4);
        // Team 0 had port in all its races, whatever the generated sides would be.
        var earlier = new List<(Guid, Guid)>
        {
            (teams[0], teams[1]), (teams[0], teams[2]), (teams[0], teams[3]),
            (teams[1], teams[2]), (teams[3], teams[1]), (teams[2], teams[3])
        };

        var next = RoundRobinScheduler.Suggest(teams, 1, 1, earlierRaces: earlier);

        Assert.All(next, r => Assert.DoesNotContain((r.PortTeamId, r.StarboardTeamId), earlier));
        Assert.Equal(3, next.Count(r => r.StarboardTeamId == teams[0]));
    }

    [Fact]
    public void CompleteRoundRobins_FewestRacesBetweenAnyPair()
    {
        var teams = Teams(3);
        var races = new List<(Guid, Guid)>
        {
            (teams[0], teams[1]), (teams[1], teams[0]), (teams[1], teams[2]), (teams[2], teams[1]),
            (teams[0], teams[2])
        };

        Assert.Equal(1, RoundRobinScheduler.CompleteRoundRobins(teams, races));
        Assert.Equal(2, RoundRobinScheduler.CompleteRoundRobins(teams.Take(2).ToList(), races));
        Assert.Equal(0, RoundRobinScheduler.CompleteRoundRobins(teams, []));
    }
}
