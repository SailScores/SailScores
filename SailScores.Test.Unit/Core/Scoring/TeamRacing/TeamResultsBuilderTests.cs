using System;
using System.Collections.Generic;
using System.Linq;
using SailScores.Api.Enumerations;
using SailScores.Core.FlatModel;
using SailScores.Core.Model;
using SailScores.Core.Scoring.TeamRacing;
using Xunit;

namespace SailScores.Test.Unit.Core.Scoring.TeamRacing;

// The team step over saved boat results: each race's card, and the stage's standings.
public class TeamResultsBuilderTests
{
    private readonly Team _red = MakeTeam("Red", 1);
    private readonly Team _blue = MakeTeam("Blue", 2);
    private readonly Team _green = MakeTeam("Green", 3);
    private readonly List<FlatRace> _races = [];
    private readonly List<FlatSeriesScore> _scores = [];
    private readonly Dictionary<Guid, RaceSides> _sides = [];
    private readonly Dictionary<Guid, IReadOnlyCollection<Guid>> _entries = [];

    private static Team MakeTeam(string name, int order) => new()
    {
        Id = Guid.NewGuid(),
        Name = name,
        Order = order,
        MemberIds = Enumerable.Range(0, 3).Select(_ => Guid.NewGuid()).ToList()
    };

    // places: each boat's place (or "DNF" for 6 points without a place), port team's boats
    // first, in its member order.
    private Guid AddRace(Team port, Team starboard, string places, int? flight = 1,
        RaceState state = RaceState.Raced)
    {
        var race = new FlatRace { Id = Guid.NewGuid(), Order = _races.Count + 1, Date = new DateTime(2026, 6, 1), State = state };
        _races.Add(race);
        _sides[race.Id] = new RaceSides(port.Id, starboard.Id, flight);
        var boats = port.MemberIds.Concat(starboard.MemberIds).ToList();
        var results = places.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var entered = new List<Guid>();
        for (var i = 0; i < results.Length; i++)
        {
            entered.Add(boats[i]);
            var place = results[i] == "DNF" ? (int?)null : int.Parse(results[i]);
            Score(boats[i]).Add(new FlatCalculatedScore
            {
                RaceId = race.Id,
                Place = place,
                Code = place == null ? "DNF" : null,
                ScoreValue = place ?? 6
            });
        }
        _entries[race.Id] = entered;
        return race.Id;
    }

    private List<FlatCalculatedScore> Score(Guid competitorId)
    {
        var score = _scores.SingleOrDefault(s => s.CompetitorId == competitorId);
        if (score == null)
        {
            score = new FlatSeriesScore { CompetitorId = competitorId, Scores = new List<FlatCalculatedScore>() };
            _scores.Add(score);
        }
        return (List<FlatCalculatedScore>)score.Scores;
    }

    private readonly Team _yellow = MakeTeam("Yellow", 4);

    private FlatTeamResults Build(bool completed = false, IReadOnlyList<FlatTeamPenalty> penalties = null,
        IReadOnlyList<FlatTeamRace> carried = null) => TeamResultsBuilder.Build(
        new FlatResults { Races = _races, CalculatedScores = _scores },
        new TeamSetup
        {
            Teams = [_red, _blue, _green, _yellow],
            Sides = _sides,
            Entries = _entries,
            BoatsPerTeam = 3,
            IsCompleted = completed,
            Penalties = penalties ?? [],
            CarriedFromSeriesId = carried == null ? null : Guid.NewGuid(),
            CarriedFromName = carried == null ? null : "Round robin",
            CarriedRaces = carried ?? []
        });

    // A round robin of four teams (6 races), the port team winning each, sailing the first
    // `count` of its races.
    private void AddRoundRobinOfFour(int count)
    {
        var pairings = new[] { (_red, _blue), (_green, _yellow), (_red, _green), (_blue, _yellow), (_red, _yellow), (_blue, _green) };
        foreach (var (port, starboard) in pairings.Take(count))
        {
            AddRace(port, starboard, "1 2 3 4 5 6");
        }
    }

    [Fact]
    public void Build_StageInProgress_RoundRobinWithFiveOfSixRacesDoesNotCount()
    {
        AddRoundRobinOfFour(6);
        AddRoundRobinOfFour(5);

        var results = Build();

        Assert.Equal("CompleteRoundRobins", results.RankingBasis);
        Assert.Equal([true, false], results.RoundRobins.Select(r => r.Counted));
        Assert.Equal(3m, results.Standings.Single(s => s.TeamId == _red.Id).Wins);
    }

    [Fact]
    public void Build_CompletedStage_RoundRobinWithEightyPercentCounts()
    {
        AddRoundRobinOfFour(6);
        AddRoundRobinOfFour(5);

        var results = Build(completed: true);

        Assert.True(results.IsCompleted);
        Assert.Equal("EightyPercent", results.RankingBasis);
        Assert.Equal([true, true], results.RoundRobins.Select(r => r.Counted));
        Assert.Equal(6m, results.Standings.Single(s => s.TeamId == _red.Id).Wins);
        // Unequal races sailed (Green and Yellow sailed one fewer): ranked by percentage.
        Assert.True(results.RankedByPercentage);
    }

    [Fact]
    public void Build_CompletedStage_RoundRobinUnderEightyPercentDoesNotCount()
    {
        AddRoundRobinOfFour(6);
        AddRoundRobinOfFour(4);

        var results = Build(completed: true);

        Assert.Equal("EightyPercent", results.RankingBasis);
        Assert.Equal([true, false], results.RoundRobins.Select(r => r.Counted));
    }

    [Fact]
    public void Build_CompletedStageWithNoRoundRobinAtEightyPercent_RanksOnEveryRace()
    {
        AddRoundRobinOfFour(4);

        var results = Build(completed: true);

        Assert.Equal("AllRaces", results.RankingBasis);
        Assert.All(results.RoundRobins, r => Assert.False(r.Counted));
    }

    [Fact]
    public void Build_Penalty_DeductsWinsFromTheTeam()
    {
        AddRace(_red, _blue, "1 2 3 4 5 6");
        AddRace(_blue, _red, "1 2 3 4 5 6");
        AddRace(_red, _blue, "1 2 3 4 5 6");

        var results = Build(penalties: [new FlatTeamPenalty { TeamId = _red.Id, WinsDeducted = 1.5m, Reason = "Race 3: rule 2" }]);

        var red = results.Standings.Single(s => s.TeamId == _red.Id);
        Assert.Equal(0.5m, red.Wins);
        Assert.Equal(1.5m, red.WinsDeducted);
        Assert.Equal(_blue.Id, results.Standings[0].TeamId);
        Assert.Equal("Race 3: rule 2", Assert.Single(results.Penalties).Reason);
    }

    [Fact]
    public void Build_PenaltyForATeamNotInTheStage_Ignored()
    {
        AddRace(_red, _blue, "1 2 3 4 5 6");

        var results = Build(penalties: [new FlatTeamPenalty { TeamId = _green.Id, WinsDeducted = 1m }]);

        Assert.Empty(results.Penalties);
    }

    private FlatTeamRace CarriedRace(Team port, Team starboard, Team winner, bool sailed = true) => new()
    {
        RaceId = Guid.NewGuid(),
        Label = "1.1",
        PortTeamId = port.Id,
        StarboardTeamId = starboard.Id,
        Sailed = sailed,
        PortPoints = winner == port ? 9 : 12,
        StarboardPoints = winner == port ? 12 : 9,
        WinnerTeamId = sailed ? winner.Id : null
    };

    [Fact]
    public void Build_CarriedForward_RacesBetweenStageTeamsCountFirst()
    {
        var carried = CarriedRace(_red, _blue, _red);
        var otherTeams = CarriedRace(_red, _green, _green);
        var unsailed = CarriedRace(_blue, _red, _blue, sailed: false);
        var own = AddRace(_blue, _red, "1 2 3 4 5 6");

        var results = Build(carried: [carried, otherTeams, unsailed]);

        Assert.Equal([carried.RaceId, own], results.Races.Select(r => r.RaceId));
        Assert.Equal(["Round robin", null], results.Races.Select(r => r.CarriedFrom));
        Assert.Equal([1, 2], results.Races.Select(r => r.RoundRobin));
        Assert.Equal("Round robin", results.CarriedFromName);
        Assert.Equal(["Red", "Blue"], results.Teams.Select(t => t.Name));
        Assert.All(results.Standings, s => Assert.Equal(1m, s.Wins));
        Assert.Equal([true, true], results.RoundRobins.Select(r => r.Counted));
    }

    [Fact]
    public void Build_CarriedForwardTwice_KeepsTheStageItWasSailedIn()
    {
        var carried = CarriedRace(_red, _blue, _red);
        carried.CarriedFrom = "Qualifying";
        AddRace(_blue, _red, "1 2 3 4 5 6");

        var results = Build(carried: [carried]);

        Assert.Equal("Qualifying", results.Races[0].CarriedFrom);
    }

    [Fact]
    public void Build_OneRace_DecidedByTotals()
    {
        var race = AddRace(_red, _blue, "1 4 5 2 3 6");

        var results = Build();

        var card = Assert.Single(results.Races);
        Assert.Equal(race, card.RaceId);
        Assert.Equal(10m, card.PortPoints);
        Assert.Equal(11m, card.StarboardPoints);
        Assert.Equal(_red.Id, card.WinnerTeamId);
        Assert.Equal("1.1", card.Label);
        Assert.Equal([1, 2, 3, 4, 5, 6], card.Boats.Select(b => b.Place!.Value));
        Assert.Equal(TeamSide.Starboard, card.Boats[1].Side);
    }

    [Fact]
    public void Build_StageTeams_OnlyThoseInItsRaces()
    {
        AddRace(_red, _blue, "1 4 5 2 3 6");

        var results = Build();

        Assert.Equal(["Red", "Blue"], results.Teams.Select(t => t.Name));
        Assert.Equal([_red.Id, _blue.Id], results.Standings.Select(s => s.TeamId));
        Assert.Equal(1m, results.Standings[0].Wins);
    }

    [Fact]
    public void Build_LabelsCountWithinEachFlight()
    {
        AddRace(_red, _blue, "1 2 3 4 5 6", flight: 1);
        AddRace(_blue, _green, "1 2 3 4 5 6", flight: 1);
        AddRace(_green, _red, "1 2 3 4 5 6", flight: 2);
        AddRace(_red, _blue, "1 2 3 4 5 6", flight: null);

        var results = Build();

        Assert.Equal(["1.1", "1.2", "2.1", "4"], results.Races.Select(r => r.Label));
        Assert.Equal([1, 1, 1, 2], results.Races.Select(r => r.RoundRobin));
    }

    [Fact]
    public void Build_RaceWithoutSides_FlaggedAndNotCounted()
    {
        AddRace(_red, _blue, "1 4 5 2 3 6");
        var noSides = AddRace(_red, _blue, "1 2 3 4 5 6");
        _sides.Remove(noSides);

        var results = Build();

        Assert.Equal([noSides], results.RacesWithoutTeams);
        Assert.Single(results.Races);
    }

    [Fact]
    public void Build_ScheduledRace_ShownButNotCounted()
    {
        AddRace(_red, _blue, "1 4 5 2 3 6");
        AddRace(_blue, _green, "", state: RaceState.Scheduled);

        var results = Build();

        Assert.False(results.Races[1].Sailed);
        Assert.Null(results.Races[1].WinnerTeamId);
        Assert.Equal(0, results.Standings.Single(s => s.TeamId == _green.Id).RacesSailed);
    }

    [Fact]
    public void Build_AbandonedRace_LeftOut()
    {
        AddRace(_red, _blue, "1 4 5 2 3 6", state: RaceState.Abandoned);

        var results = Build();

        Assert.Empty(results.Races);
        Assert.Empty(results.Standings);
    }

    [Fact]
    public void Build_BoatOnNoTeam_ShownWithoutSideAndNotCounted()
    {
        var race = AddRace(_red, _blue, "2 4 5 3 6 7");
        var stranger = Guid.NewGuid();
        Score(stranger).Add(new FlatCalculatedScore { RaceId = race, Place = 1, ScoreValue = 1 });
        _entries[race] = _entries[race].Append(stranger).ToList();

        var results = Build();

        var card = results.Races.Single();
        var boat = card.Boats.First();
        Assert.Equal(stranger, boat.CompetitorId);
        Assert.Null(boat.Side);
        Assert.Null(boat.TeamId);
        Assert.Null(boat.Points);
        // The stranger doesn't count, so everyone behind moves up: Red 1+3+4 = 8, Blue 2+5+6 = 13.
        Assert.Equal((8m, 13m), (card.PortPoints, card.StarboardPoints));
        Assert.Equal([1, 2, 3, 4, 5, 6], card.Boats.Skip(1).Select(b => b.Place!.Value));
        Assert.Equal(_red.Id, card.WinnerTeamId);
    }

    [Fact]
    public void Build_BoatOnNoTeamBetweenTeamBoats_OnlyThoseBehindMoveUp()
    {
        // Red 1 5 6, Blue 2 4 7, and a stranger third. The boats ahead of it keep their places;
        // 4 5 6 7 become 3 4 5 6. Red 1+4+5 = 10, Blue 2+3+6 = 11.
        var race = AddRace(_red, _blue, "1 5 6 2 4 7");
        var stranger = Guid.NewGuid();
        Score(stranger).Add(new FlatCalculatedScore { RaceId = race, Place = 3, ScoreValue = 3 });
        _entries[race] = _entries[race].Append(stranger).ToList();

        var card = Build().Races.Single();

        Assert.Equal((10m, 11m), (card.PortPoints, card.StarboardPoints));
        Assert.Equal(_red.Id, card.WinnerTeamId);
    }

    [Fact]
    public void Build_BoatsNotEntered_NotOnTheCard()
    {
        // The series gives every boat a score in every race (the default code); only the
        // race's own results are boats in it.
        var race = AddRace(_red, _blue, "1 4 5 2 3 6");
        Score(_green.MemberIds[0]).Add(new FlatCalculatedScore { RaceId = race, Code = "DNC", ScoreValue = 6 });

        var results = Build();

        Assert.Equal(6, results.Races.Single().Boats.Count);
    }

    [Fact]
    public void Build_NobodyFinished_NoFinisherAndNotCounted()
    {
        AddRace(_red, _blue, "DNF DNF DNF DNF DNF DNF");

        var results = Build();

        Assert.True(results.Races.Single().NoFinisher);
        Assert.All(results.Standings, s => Assert.Equal(0, s.RacesSailed));
    }

    [Fact]
    public void Build_ThreeWayTieOnWins_NotedWithStep()
    {
        // Each team wins once: a three-way tie on wins, broken by points between them.
        AddRace(_red, _blue, "1 2 3 4 5 6");   // Red 6, Blue 15
        AddRace(_blue, _green, "1 2 4 3 5 6"); // Blue 7, Green 14
        AddRace(_green, _red, "1 2 5 3 4 6");  // Green 8, Red 13

        var results = Build();

        Assert.All(results.Standings, s => Assert.Equal(1m, s.Wins));
        // Average points: Red (6+13)/2 = 9.5, Blue (15+7)/2 = 11, Green (14+8)/2 = 11. Blue and
        // Green start again (D4.4(c)): Blue beat Green.
        Assert.Collection(results.TieBreaks,
            n => Assert.Equal((1, "PointsBetweenTiedTeams"), (n.Place, n.Step)),
            n => Assert.Equal((2, "WinsBetweenTiedTeams"), (n.Place, n.Step)));
        Assert.Equal([_red.Id, _blue.Id, _green.Id], results.Standings.Select(s => s.TeamId));
        Assert.Equal([1, 2, 3], results.Standings.Select(s => s.Rank));
    }

    [Fact]
    public void Build_Grid_WinsAndRacesEachWay()
    {
        AddRace(_red, _blue, "1 2 3 4 5 6");
        AddRace(_blue, _red, "1 2 3 4 5 6");
        AddRace(_red, _blue, "1 2 3 4 5 6");

        var results = Build();

        var redBlue = results.Grid.Single(g => g.TeamId == _red.Id && g.OpponentId == _blue.Id);
        var blueRed = results.Grid.Single(g => g.TeamId == _blue.Id && g.OpponentId == _red.Id);
        Assert.Equal((2m, 3), (redBlue.Wins, redBlue.Races));
        Assert.Equal((1m, 3), (blueRed.Wins, blueRed.Races));
        Assert.Equal([1, 2, 3], results.RoundRobins.Select(r => r.Number));
    }

    [Fact]
    public void Build_PartialSecondRoundRobin_RankedOnTheCompleteOneAndShownInAllRaces()
    {
        AddRace(_red, _blue, "1 2 3 4 5 6");   // Red beats Blue
        AddRace(_blue, _green, "1 2 3 4 5 6"); // Blue beats Green
        AddRace(_green, _red, "1 2 3 4 5 6");  // Green beats Red
        AddRace(_blue, _red, "1 2 3 4 5 6");   // round robin 2: Blue beats Red

        var results = Build();

        Assert.Equal("CompleteRoundRobins", results.RankingBasis);
        Assert.All(results.Standings, s => Assert.Equal(2, s.RacesSailed));
        Assert.Equal([true, false], results.RoundRobins.Select(r => r.Counted));
        Assert.Equal(1, results.Grid.Single(g => g.TeamId == _blue.Id && g.OpponentId == _red.Id).Races);
        var all = results.GridAllRaces.Single(g => g.TeamId == _blue.Id && g.OpponentId == _red.Id);
        Assert.Equal((1m, 2), (all.Wins, all.Races));
    }

    [Fact]
    public void Build_NoRoundRobinComplete_RankedOnAllRaces()
    {
        AddRace(_red, _blue, "1 2 3 4 5 6");
        AddRace(_blue, _green, "1 2 3 4 5 6");

        var results = Build();

        Assert.Equal("AllRaces", results.RankingBasis);
        // Red 1 of 1, Blue 1 of 2, Green 0 of 1: by percentage, as they've sailed unequal numbers.
        Assert.True(results.RankedByPercentage);
        Assert.Equal([_red.Id, _blue.Id, _green.Id], results.Standings.Select(s => s.TeamId));
        Assert.All(results.RoundRobins, r => Assert.False(r.Counted));
    }

    [Fact]
    public void Build_SerializesAndReads_WithNewtonsoft()
    {
        AddRace(_red, _blue, "1 4 5 2 3 6");
        var flat = new FlatResults { Races = _races, CalculatedScores = _scores, Teams = Build() };

        var json = Newtonsoft.Json.JsonConvert.SerializeObject(flat);
        var read = Newtonsoft.Json.JsonConvert.DeserializeObject<FlatResults>(json);

        Assert.Equal(_red.Id, read.Teams.Races.Single().WinnerTeamId);
        Assert.Equal(2, read.Teams.Standings.Count);
        Assert.Equal(TeamSide.Port, read.Teams.Races.Single().Boats[0].Side);
    }
}
