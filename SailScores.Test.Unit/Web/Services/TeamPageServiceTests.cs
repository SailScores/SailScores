using Moq;
using SailScores.Api.Enumerations;
using SailScores.Core.Model;
using SailScores.Core.Services;
using SailScores.Web.Models.SailScores;
using SailScores.Web.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace SailScores.Test.Unit.Web.Services;

public class TeamPageServiceTests
{
    private const string ClubInitials = "TRYC";
    private readonly Guid _clubId = Guid.NewGuid();
    private readonly Mock<SailScores.Core.Services.IClubService> _clubService = new();
    private readonly Mock<SailScores.Core.Services.IRegattaService> _regattaService = new();
    private readonly Mock<SailScores.Core.Services.ICompetitorService> _competitorService = new();
    private readonly Mock<IScoringService> _scoringService = new();
    private readonly Mock<ITeamService> _teamService = new();
    private readonly Mock<SailScores.Core.Services.ISeriesService> _seriesService = new();
    private readonly Mock<SailScores.Core.Services.IFleetService> _fleetService = new();
    private readonly Regatta _regatta;
    private readonly Series _series;
    private readonly TeamPageService _service;

    public TeamPageServiceTests()
    {
        _series = new Series { Id = Guid.NewGuid(), ClubId = _clubId };
        _regatta = new Regatta
        {
            Id = Guid.NewGuid(),
            ClubId = _clubId,
            Name = "Team Regatta",
            UrlName = "team-regatta",
            Season = new Season { UrlName = "2026" },
            Series = [_series],
            Fleets = [new Fleet { Id = Guid.NewGuid() }]
        };
        _clubService.Setup(c => c.GetClubId(ClubInitials)).ReturnsAsync(_clubId);
        _regattaService.Setup(r => r.GetRegattaAsync(_regatta.Id)).ReturnsAsync(_regatta);
        _teamService.Setup(t => t.GetTeamsAsync(_regatta.Id)).ReturnsAsync(new List<Team>());
        _service = new TeamPageService(_clubService.Object, _regattaService.Object, _competitorService.Object,
            _scoringService.Object, _teamService.Object, _seriesService.Object, _fleetService.Object);
    }

    private void ScoredBy(ScoringCalculatorType type) =>
        _scoringService.Setup(s => s.GetScoringSystemFromCacheAsync(_series))
            .ReturnsAsync(new ScoringSystem { CalculatorType = type });

    [Fact]
    public async Task EnsureTeamFleetAsync_TeamRacingWithNoFleet_CreatesTeamsFleet()
    {
        ScoredBy(ScoringCalculatorType.TeamRacingAppendixD);
        _regatta.Fleets = [];
        _regatta.Season = new Season { Name = "2026", UrlName = "2026" };
        _fleetService.Setup(f => f.GetAllFleetsForClub(_clubId))
            .ReturnsAsync([new Fleet { Name = "2026 Team Regatta Teams", ShortName = "2026-team-regatta-teams" }]);
        Fleet created = null;
        var fleetId = Guid.NewGuid();
        _fleetService.Setup(f => f.SaveNew(It.IsAny<Fleet>()))
            .Callback<Fleet>(f => created = f)
            .ReturnsAsync(fleetId);

        await _service.EnsureTeamFleetAsync(_regatta.Id);

        Assert.Equal("2026 Team Regatta Teams 1", created.Name);
        Assert.Equal("2026-team-regatta-teams-1", created.ShortName);
        Assert.Equal("Teams", created.NickName);
        Assert.Equal(FleetType.SelectedBoats, created.FleetType);
        Assert.True(created.IsActive);
        Assert.Equal(_clubId, created.ClubId);
        _regattaService.Verify(r => r.AddFleetToRegattaAsync(fleetId, _regatta.Id), Times.Once);
    }

    [Theory]
    [InlineData(ScoringCalculatorType.TeamRacingAppendixD, true)]
    [InlineData(ScoringCalculatorType.AppendixA, false)]
    public async Task EnsureTeamFleetAsync_HasFleetOrNotTeamRacing_NothingCreated(ScoringCalculatorType type,
        bool hasFleet)
    {
        ScoredBy(type);
        if (!hasFleet)
        {
            _regatta.Fleets = [];
        }

        await _service.EnsureTeamFleetAsync(_regatta.Id);

        _fleetService.Verify(f => f.SaveNew(It.IsAny<Fleet>()), Times.Never);
        _regattaService.Verify(r => r.AddFleetToRegattaAsync(It.IsAny<Guid>(), It.IsAny<Guid>()), Times.Never);
    }

    [Fact]
    public void TeamFleetNames_Free_BaseName()
    {
        Assert.Equal(("2026 Fall Teams", "2026-fall-teams"),
            TeamPageService.TeamFleetNames("2026 Fall Teams", ["Other"], ["other"]));
    }

    [Fact]
    public void TeamFleetNames_NameOrShortNameTaken_NextNumber()
    {
        Assert.Equal(("2026 Fall Teams 2", "2026-fall-teams-2"),
            TeamPageService.TeamFleetNames("2026 Fall Teams",
                ["2026 fall teams"], ["2026-fall-teams-1"]));
    }

    [Fact]
    public void TeamFleetNames_Long_CutToFitKeepingTheNumber()
    {
        var baseName = new string('a', 60) + " Teams";

        var (name, shortName) = TeamPageService.TeamFleetNames(baseName, [], [new string('a', 40)]);

        Assert.Equal(baseName + " 1", name);
        Assert.Equal(new string('a', 38) + "-1", shortName);
    }

    [Fact]
    public async Task GetRaceEntryAsync_RegattaNotTeamRacing_Null()
    {
        ScoredBy(ScoringCalculatorType.AppendixA);

        Assert.Null(await _service.GetRaceEntryAsync(_clubId, _regatta.Id, null, null));
    }

    [Fact]
    public async Task GetRaceEntryAsync_AnotherClubsRegatta_Null()
    {
        ScoredBy(ScoringCalculatorType.TeamRacingAppendixD);

        Assert.Null(await _service.GetRaceEntryAsync(Guid.NewGuid(), _regatta.Id, null, null));
    }

    [Fact]
    public async Task GetRaceEntryAsync_NewRaceAfterAnother_CarriesOnItsFlight()
    {
        ScoredBy(ScoringCalculatorType.TeamRacingAppendixD);
        var previous = Guid.NewGuid();
        _teamService.Setup(t => t.GetRaceSidesAsync(previous)).ReturnsAsync(new RaceSides(Guid.NewGuid(), Guid.NewGuid(), 3));

        var entry = await _service.GetRaceEntryAsync(_clubId, _regatta.Id, null, previous);

        Assert.Equal(3, entry.Flight);
        Assert.Null(entry.PortTeamId);
    }

    [Fact]
    public async Task GetRaceEntryAsync_FirstRace_FlightOne()
    {
        ScoredBy(ScoringCalculatorType.TeamRacingAppendixD);

        var entry = await _service.GetRaceEntryAsync(_clubId, _regatta.Id, null, null);

        Assert.Equal(1, entry.Flight);
    }

    [Fact]
    public void RacesToSail_UnsailedInSailingOrder_LeavingOutCarriedAndTheEditedRace()
    {
        static SailScores.Core.FlatModel.FlatTeamRace Race(string label, int flight, bool sailed = false, string carriedFrom = null) =>
            new() { RaceId = Guid.NewGuid(), Label = label, Flight = flight, Date = new DateTime(2026, 9, 12), Sailed = sailed, CarriedFrom = carriedFrom };
        var sailed = Race("1.1", 1, sailed: true);
        var later = Race("2.1", 2);
        var edited = Race("1.2", 1);
        var next = Race("1.3", 1);
        var carried = Race("1.1", 1, carriedFrom: "Round robin");
        var final = Race("1.1", 1);
        var stages = new List<Series>
        {
            new() { FlatResults = new SailScores.Core.FlatModel.FlatResults { Teams = new SailScores.Core.FlatModel.FlatTeamResults { Races = [sailed, edited, next, later] } } },
            new() { FlatResults = new SailScores.Core.FlatModel.FlatResults { Teams = new SailScores.Core.FlatModel.FlatTeamResults { Races = [carried, final] } } }
        };

        var toSail = TeamPageService.RacesToSail(stages, edited.RaceId);

        Assert.Equal([next.RaceId, final.RaceId, later.RaceId], toSail.Select(r => r.RaceId));
    }

    [Fact]
    public async Task GetEditAsync_NoRegattaId_NullWithoutLookingItUp()
    {
        var model = await _service.GetEditAsync(ClubInitials, Guid.Empty, Guid.NewGuid());

        Assert.Null(model);
        _regattaService.Verify(r => r.GetRegattaAsync(Guid.Empty), Times.Never);
    }

    [Fact]
    public async Task GetRaceEntryAsync_EditedRace_ItsSides()
    {
        ScoredBy(ScoringCalculatorType.TeamRacingAppendixD);
        var race = Guid.NewGuid();
        var red = Guid.NewGuid();
        var blue = Guid.NewGuid();
        _teamService.Setup(t => t.GetRaceSidesAsync(race)).ReturnsAsync(new RaceSides(red, blue, 2));

        var entry = await _service.GetRaceEntryAsync(_clubId, _regatta.Id, race, null);

        Assert.Equal((red, blue, 2), (entry.PortTeamId.Value, entry.StarboardTeamId.Value, entry.Flight));
    }

    [Fact]
    public async Task GetEditAsync_BoatOnAnotherTeam_NamesThatTeam()
    {
        ScoredBy(ScoringCalculatorType.TeamRacingAppendixD);
        var mine = new Competitor { Id = Guid.NewGuid(), SailNumber = "1" };
        var theirs = new Competitor { Id = Guid.NewGuid(), SailNumber = "2" };
        var free = new Competitor { Id = Guid.NewGuid(), SailNumber = "10" };
        _competitorService.Setup(c => c.GetCompetitorsAsync(_clubId, _regatta.Fleets[0].Id, false))
            .ReturnsAsync(new List<Competitor> { free, theirs, mine });
        var red = new Team { Id = Guid.NewGuid(), RegattaId = _regatta.Id, Name = "Red", MemberIds = [mine.Id] };
        var blue = new Team { Id = Guid.NewGuid(), RegattaId = _regatta.Id, Name = "Blue", MemberIds = [theirs.Id] };
        _teamService.Setup(t => t.GetTeamsAsync(_regatta.Id)).ReturnsAsync(new List<Team> { red, blue });
        _teamService.Setup(t => t.GetTeamAsync(red.Id)).ReturnsAsync(red);

        var model = await _service.GetEditAsync(ClubInitials, _regatta.Id, red.Id);

        Assert.Equal(new[] { "1", "10", "2" }, model.BoatOptions.Select(b => b.SailNumber));
        Assert.True(model.BoatOptions[0].Selected);
        Assert.Null(model.BoatOptions[1].OtherTeamName);
        Assert.Equal("Blue", model.BoatOptions[2].OtherTeamName);
        Assert.Equal(3, model.BoatsPerTeam);
    }

    [Fact]
    public async Task SaveAsync_TeamOfAnotherRegatta_Refused()
    {
        var other = new Team { Id = Guid.NewGuid(), RegattaId = Guid.NewGuid(), Name = "Red" };
        _teamService.Setup(t => t.GetTeamAsync(other.Id)).ReturnsAsync(other);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _service.SaveAsync(ClubInitials,
            new TeamEditViewModel { Id = other.Id, RegattaId = _regatta.Id, Name = "Red" }));
        _teamService.Verify(t => t.SaveTeamAsync(It.IsAny<Team>()), Times.Never);
    }

    private List<Team> ScheduleTeams(int count)
    {
        var teams = Enumerable.Range(1, count)
            .Select(i => new Team { Id = Guid.NewGuid(), RegattaId = _regatta.Id, Name = $"Team {i}", Order = i })
            .ToList();
        _teamService.Setup(t => t.GetTeamsAsync(_regatta.Id)).ReturnsAsync(teams);
        return teams;
    }

    [Fact]
    public async Task GetScheduleAsync_FirstLoad_AllTeamsAndDefaults()
    {
        ScoredBy(ScoringCalculatorType.TeamRacingAppendixD);
        var teams = ScheduleTeams(6);
        _teamService.Setup(t => t.GetLatestFlightAsync(_regatta.Id)).ReturnsAsync(2);

        var model = await _service.GetScheduleAsync(ClubInitials, new TeamScheduleViewModel { RegattaId = _regatta.Id });

        Assert.Equal(teams.Select(t => t.Id), model.TeamIds);
        Assert.Equal(_series.Id, model.SeriesId);
        Assert.Equal(_regatta.Fleets[0].Id, model.FleetId);
        Assert.Equal(1, model.RoundRobins);
        Assert.Equal(3, model.RacesAtOnce);
        Assert.Equal(3, model.FirstFlight);
        Assert.Equal(15, model.RaceCount);
        Assert.Equal(3, model.Flights[0].Number);
        Assert.All(model.Summaries, s => Assert.Equal(5, s.Port + s.Starboard));
    }

    [Fact]
    public async Task GetScheduleAsync_ChosenTeamsOnly()
    {
        ScoredBy(ScoringCalculatorType.TeamRacingAppendixD);
        var teams = ScheduleTeams(5);

        var model = await _service.GetScheduleAsync(ClubInitials, new TeamScheduleViewModel
        {
            RegattaId = _regatta.Id,
            TeamIds = [teams[0].Id, teams[2].Id, teams[4].Id],
            RoundRobins = 2,
            RacesAtOnce = 1
        });

        Assert.Equal(6, model.RaceCount);
        Assert.Equal(["Team 1", "Team 3", "Team 5"], model.Summaries.Select(s => s.Name));
    }

    [Fact]
    public async Task GetScheduleAsync_NotATeamRacingSeries_NoStage()
    {
        ScoredBy(ScoringCalculatorType.AppendixA);
        ScheduleTeams(4);

        var model = await _service.GetScheduleAsync(ClubInitials, new TeamScheduleViewModel { RegattaId = _regatta.Id });

        Assert.Empty(model.SeriesOptions);
        Assert.Null(model.SeriesId);
        await Assert.ThrowsAsync<TeamRuleException>(() =>
            _service.CreateScheduleAsync(ClubInitials, new TeamScheduleViewModel { RegattaId = _regatta.Id }, "scorer"));
    }

    // The suggestion falls back to another stage and fleet; creating races doesn't.
    [Fact]
    public async Task CreateScheduleAsync_StageOrFleetNotTheRegattas_RefusedNothingCreated()
    {
        ScoredBy(ScoringCalculatorType.TeamRacingAppendixD);
        ScheduleTeams(4);

        await Assert.ThrowsAsync<TeamRuleException>(() => _service.CreateScheduleAsync(ClubInitials,
            new TeamScheduleViewModel { RegattaId = _regatta.Id, SeriesId = Guid.NewGuid(), FleetId = _regatta.Fleets[0].Id },
            "scorer"));
        await Assert.ThrowsAsync<TeamRuleException>(() => _service.CreateScheduleAsync(ClubInitials,
            new TeamScheduleViewModel { RegattaId = _regatta.Id, SeriesId = _series.Id, FleetId = Guid.NewGuid() },
            "scorer"));

        _teamService.Verify(t => t.CreateScheduledRacesAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<DateTime>(),
            It.IsAny<IReadOnlyList<SailScores.Core.Scoring.TeamRacing.ScheduledPairing>>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task GetScheduleAsync_AnotherClubsRegatta_Null()
    {
        Assert.Null(await _service.GetScheduleAsync("OTHER", new TeamScheduleViewModel { RegattaId = _regatta.Id }));
    }

    [Fact]
    public async Task GetRaceEntryAsync_NewRaceAfterOneInAStage_ThatStage()
    {
        ScoredBy(ScoringCalculatorType.TeamRacingAppendixD);
        var final = new Series { Id = Guid.NewGuid(), ClubId = _clubId, Name = "Final" };
        _regatta.Series.Add(final);
        _scoringService.Setup(s => s.GetScoringSystemFromCacheAsync(final))
            .ReturnsAsync(new ScoringSystem { CalculatorType = ScoringCalculatorType.TeamRacingAppendixD });
        var previous = Guid.NewGuid();
        _teamService.Setup(t => t.GetSeriesIdsOfRaceAsync(previous)).ReturnsAsync([_series.Id]);

        var after = await _service.GetRaceEntryAsync(_clubId, _regatta.Id, null, previous);
        var first = await _service.GetRaceEntryAsync(_clubId, _regatta.Id, null, null);

        Assert.Equal(2, after.Stages.Count);
        Assert.Equal(_series.Id, after.StageSeriesId);
        // With no race before it, the latest stage.
        Assert.Equal(after.Stages[^1].Id, first.StageSeriesId);
    }

    [Fact]
    public async Task GetStageLinksAsync_TeamStage_RegattaAndTheStagesNextRace()
    {
        ScoredBy(ScoringCalculatorType.TeamRacingAppendixD);
        _series.Type = SeriesType.Regatta;
        var sailed = new SailScores.Core.FlatModel.FlatTeamRace { RaceId = Guid.NewGuid(), Label = "1.1", Sailed = true };
        var next = new SailScores.Core.FlatModel.FlatTeamRace { RaceId = Guid.NewGuid(), Label = "1.2" };
        _series.FlatResults = new SailScores.Core.FlatModel.FlatResults
        {
            Teams = new SailScores.Core.FlatModel.FlatTeamResults { Races = [sailed, next] }
        };
        _regattaService.Setup(r => r.GetRegattaForSeriesAsync(_series.Id)).ReturnsAsync(_regatta);

        var links = await _service.GetStageLinksAsync(_clubId, ClubInitials, _series);

        Assert.Equal("Team Regatta", links.RegattaName);
        Assert.Equal($"/{ClubInitials}/Regatta/2026/team-regatta", links.RegattaPath);
        Assert.Equal(next.RaceId, links.NextRace.RaceId);
    }

    [Fact]
    public async Task GetStageLinksAsync_NotTeamRacing_NullWithoutLoadingTheRegatta()
    {
        ScoredBy(ScoringCalculatorType.AppendixA);
        _series.Type = SeriesType.Regatta;

        Assert.Null(await _service.GetStageLinksAsync(_clubId, ClubInitials, _series));
        _regattaService.Verify(r => r.GetRegattaForSeriesAsync(It.IsAny<Guid>()), Times.Never);
    }

    [Fact]
    public async Task GetStageLinksAsync_AnotherClubsRegatta_Null()
    {
        ScoredBy(ScoringCalculatorType.TeamRacingAppendixD);
        _series.Type = SeriesType.Regatta;
        _regattaService.Setup(r => r.GetRegattaForSeriesAsync(_series.Id)).ReturnsAsync(_regatta);

        Assert.Null(await _service.GetStageLinksAsync(Guid.NewGuid(), ClubInitials, _series));
    }

    // A second stage, sailed, whose standings rank the given teams in that order.
    private Series SailedStage(string name, params Team[] ranked)
    {
        var stage = new Series
        {
            Id = Guid.NewGuid(),
            ClubId = _clubId,
            Name = name,
            FlatResults = new SailScores.Core.FlatModel.FlatResults
            {
                Teams = new SailScores.Core.FlatModel.FlatTeamResults
                {
                    Standings = ranked.Select((t, i) => new SailScores.Core.FlatModel.FlatTeamStanding { TeamId = t.Id, Rank = i + 1 }).ToList(),
                    Races = [new() { RaceId = Guid.NewGuid(), Sailed = true, Date = new DateTime(2026, 9, 12) }]
                }
            }
        };
        _regatta.Series.Add(stage);
        _scoringService.Setup(s => s.GetScoringSystemFromCacheAsync(stage))
            .ReturnsAsync(new ScoringSystem { CalculatorType = ScoringCalculatorType.TeamRacingAppendixD });
        return stage;
    }

    [Fact]
    public async Task GetScheduleAsync_SeededByAnotherStage_TeamsInItsStandingsOrder()
    {
        ScoredBy(ScoringCalculatorType.TeamRacingAppendixD);
        var teams = ScheduleTeams(4);
        var roundRobin = SailedStage("Round robin", teams[2], teams[0]);

        var model = await _service.GetScheduleAsync(ClubInitials, new TeamScheduleViewModel
        {
            RegattaId = _regatta.Id,
            SeriesId = _series.Id
        });

        Assert.Equal(roundRobin.Id, model.SeedSeriesId);
        Assert.Same(roundRobin.FlatResults, model.SeedResults);
        // Ranked teams first, then the rest in the regatta's order.
        Assert.Equal([teams[2].Id, teams[0].Id, teams[1].Id, teams[3].Id], model.TeamIds);
        Assert.Equal([1, 2, (int?)null, null], model.TeamOptions.Select(t => t.Rank));
    }

    [Fact]
    public async Task GetScheduleAsync_SeedNone_RegattaOrder()
    {
        ScoredBy(ScoringCalculatorType.TeamRacingAppendixD);
        var teams = ScheduleTeams(3);
        SailedStage("Round robin", teams[2], teams[0]);

        var model = await _service.GetScheduleAsync(ClubInitials, new TeamScheduleViewModel
        {
            RegattaId = _regatta.Id,
            SeriesId = _series.Id,
            SeedSeriesId = Guid.Empty
        });

        Assert.Equal(Guid.Empty, model.SeedSeriesId);
        Assert.Null(model.SeedResults);
        Assert.Equal(teams.Select(t => t.Id), model.TeamIds);
    }

    [Fact]
    public void RacesToSail_EachRace_ItsStage()
    {
        var race = new SailScores.Core.FlatModel.FlatTeamRace { RaceId = Guid.NewGuid(), Label = "1.1" };
        var stage = new Series
        {
            Id = Guid.NewGuid(),
            FlatResults = new SailScores.Core.FlatModel.FlatResults { Teams = new SailScores.Core.FlatModel.FlatTeamResults { Races = [race] } }
        };

        Assert.Equal(stage.Id, Assert.Single(TeamPageService.RacesToSail([stage], null)).StageSeriesId);
    }

    [Theory]
    [InlineData(true, null)]
    [InlineData(false, 100)]
    public async Task CreateStageAsync_RefusedSetting_NoStageCreated(bool foreignSource, int? displayOrder)
    {
        ScoredBy(ScoringCalculatorType.TeamRacingAppendixD);

        await Assert.ThrowsAsync<TeamRuleException>(() => _service.CreateStageAsync(ClubInitials,
            new TeamStageSettingsViewModel
            {
                RegattaId = _regatta.Id,
                Name = "Final",
                CarryForwardFromSeriesId = foreignSource ? Guid.NewGuid() : null,
                DisplayOrder = displayOrder
            }, "scorer"));

        _teamService.Verify(t => t.CreateStageAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        _teamService.Verify(t => t.CreateFirstStageAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task GetStageSettingsAsync_StageCarryingFromThisOne_NotOffered()
    {
        var final = new Series { Id = Guid.NewGuid(), ClubId = _clubId, Name = "Final" };
        var petitFinal = new Series { Id = Guid.NewGuid(), ClubId = _clubId, Name = "Petit final" };
        _regatta.Series = [_series, final, petitFinal];
        _scoringService.Setup(s => s.GetScoringSystemFromCacheAsync(It.IsAny<Series>()))
            .ReturnsAsync(new ScoringSystem { CalculatorType = ScoringCalculatorType.TeamRacingAppendixD });
        _teamService.Setup(t => t.GetStageSettingsAsync(_series.Id))
            .ReturnsAsync(new TeamStageSettings { SeriesId = _series.Id, Penalties = [] });
        _teamService.Setup(t => t.CarriesFromAsync(final.Id, _series.Id)).ReturnsAsync(true);

        var model = await _service.GetStageSettingsAsync(ClubInitials, _regatta.Id, _series.Id);

        Assert.Equal([petitFinal.Id], model.CarryOptions.Select(o => o.Id));
    }

    [Fact]
    public async Task DeleteStageAsync_NoRaces_Deleted()
    {
        ScoredBy(ScoringCalculatorType.TeamRacingAppendixD);
        _teamService.Setup(t => t.GetRaceCountAsync(_series.Id)).ReturnsAsync(0);

        await _service.DeleteStageAsync(ClubInitials, _regatta.Id, _series.Id);

        _seriesService.Verify(s => s.Delete(_series.Id), Times.Once);
    }

    [Fact]
    public async Task DeleteStageAsync_WithRaces_RefusedAndKept()
    {
        ScoredBy(ScoringCalculatorType.TeamRacingAppendixD);
        _teamService.Setup(t => t.GetRaceCountAsync(_series.Id)).ReturnsAsync(1);

        var ex = await Assert.ThrowsAsync<TeamRuleException>(
            () => _service.DeleteStageAsync(ClubInitials, _regatta.Id, _series.Id));

        Assert.Equal(TeamPageService.StageWithRaces, ex.Message);
        _seriesService.Verify(s => s.Delete(It.IsAny<Guid>()), Times.Never);
    }

    [Fact]
    public async Task DeleteStageAsync_NotAStageOfTheRegatta_Refused()
    {
        ScoredBy(ScoringCalculatorType.AppendixA);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => _service.DeleteStageAsync(ClubInitials, _regatta.Id, _series.Id));
        _seriesService.Verify(s => s.Delete(It.IsAny<Guid>()), Times.Never);
    }

    [Fact]
    public async Task IsStageWithRacesAsync_StageWithRaces_True()
    {
        ScoredBy(ScoringCalculatorType.TeamRacingAppendixD);
        _regattaService.Setup(r => r.GetRegattaForSeriesAsync(_series.Id)).ReturnsAsync(_regatta);
        _teamService.Setup(t => t.GetRaceCountAsync(_series.Id)).ReturnsAsync(3);

        Assert.True(await _service.IsStageWithRacesAsync(_clubId, _series.Id));
    }

    [Fact]
    public async Task IsStageWithRacesAsync_OrdinarySeriesWithRaces_False()
    {
        _regattaService.Setup(r => r.GetRegattaForSeriesAsync(_series.Id)).ReturnsAsync((Regatta)null);
        _teamService.Setup(t => t.GetRaceCountAsync(_series.Id)).ReturnsAsync(3);

        Assert.False(await _service.IsStageWithRacesAsync(_clubId, _series.Id));
    }
}
