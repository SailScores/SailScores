using Microsoft.EntityFrameworkCore;
using SailScores.Api.Enumerations;
using SailScores.Core.Model;
using SailScores.Core.Scoring.TeamRacing;
using SailScores.Core.Services;
using SailScores.Database;
using SailScores.Test.Unit.Utilities;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Xunit;
using Db = SailScores.Database.Entities;

namespace SailScores.Test.Unit.Core.Services;

public class TeamServiceTests
{
    private readonly ISailScoresContext _context;
    private readonly TeamService _service;
    private readonly Db.Regatta _regatta;
    private readonly Db.Fleet _fleet;
    private readonly Dictionary<string, Guid> _boats = new();

    public TeamServiceTests()
    {
        _context = InMemoryContextBuilder.GetContext();
        _service = new TeamService(_context);
        _regatta = _context.Regattas.First();
        _fleet = _context.Fleets.First(f => f.ClubId == _regatta.ClubId);
    }

    private Guid Boat(string sailNumber, Guid? clubId = null)
    {
        if (!_boats.TryGetValue(sailNumber, out var id))
        {
            id = Guid.NewGuid();
            _context.Competitors.Add(new Db.Competitor
            {
                Id = id,
                ClubId = clubId ?? _regatta.ClubId,
                Name = $"Crew {sailNumber}",
                SailNumber = sailNumber
            });
            _context.SaveChanges();
            _boats[sailNumber] = id;
        }
        return id;
    }

    private Task<Guid> Team(string name, params string[] boats) => _service.SaveTeamAsync(new Team
    {
        ClubId = _regatta.ClubId,
        RegattaId = _regatta.Id,
        Name = name,
        MemberIds = boats.Select(b => Boat(b)).ToList()
    });

    private Guid Race()
    {
        var id = Guid.NewGuid();
        _context.Races.Add(new Db.Race { Id = id, ClubId = _regatta.ClubId, Fleet = _fleet, Date = DateTime.Today });
        _context.SaveChanges();
        return id;
    }

    [Fact]
    public async Task SaveTeamAsync_NewTeams_OrderedLastWithTheirBoats()
    {
        var red = await Team("Red", "1", "2", "3");
        var blue = await Team("Blue", "4", "5", "6");

        var teams = await _service.GetTeamsAsync(_regatta.Id);

        Assert.Equal(new[] { red, blue }, teams.Select(t => t.Id));
        Assert.Equal(new[] { 1, 2 }, teams.Select(t => t.Order));
        Assert.Equal(new[] { Boat("1"), Boat("2"), Boat("3") }.OrderBy(i => i), teams[0].MemberIds.OrderBy(i => i));
    }

    [Fact]
    public async Task SaveTeamAsync_BoatOnAnotherTeam_Refused()
    {
        await Team("Red", "1", "2");

        var ex = await Assert.ThrowsAsync<TeamRuleException>(() => Team("Blue", "2", "3"));

        Assert.Contains("2 (Red)", ex.Message);
    }

    [Fact]
    public async Task SaveTeamAsync_Edit_ReplacesBoatsAndName()
    {
        var id = await Team("Red", "1", "2");
        var team = await _service.GetTeamAsync(id);
        team.Name = "Crimson";
        team.ShortName = "CRM";
        team.MemberIds = [Boat("2"), Boat("3")];

        await _service.SaveTeamAsync(team);

        var saved = await _service.GetTeamAsync(id);
        Assert.Equal("Crimson", saved.Name);
        Assert.Equal("CRM", saved.DisplayShortName);
        Assert.Equal(new[] { Boat("2"), Boat("3") }.OrderBy(i => i), saved.MemberIds.OrderBy(i => i));
        Assert.Equal(2, _context.TeamMembers.Count(m => m.TeamId == id));
    }

    [Fact]
    public async Task SaveTeamAsync_AnotherClubsBoat_Refused()
    {
        Boat("X", Guid.NewGuid());

        await Assert.ThrowsAsync<TeamRuleException>(() => Team("Red", "X"));
    }

    [Fact]
    public async Task SaveTeamAsync_NoName_Refused()
    {
        await Assert.ThrowsAsync<TeamRuleException>(() => Team("  ", "1"));
    }

    [Fact]
    public async Task SetRaceSidesAsync_BothTeams_SavedWithFlight()
    {
        var red = await Team("Red", "1");
        var blue = await Team("Blue", "2");
        var race = Race();

        await _service.SetRaceSidesAsync(race, red, blue, 2);

        Assert.Equal(new RaceSides(red, blue, 2), await _service.GetRaceSidesAsync(race));
        Assert.Equal(2, await _service.GetLatestFlightAsync(_regatta.Id));
    }

    [Fact]
    public async Task SetRaceSidesAsync_ChangedThenCleared_ReplacesTheSides()
    {
        var red = await Team("Red", "1");
        var blue = await Team("Blue", "2");
        var race = Race();
        await _service.SetRaceSidesAsync(race, red, blue, 1);

        await _service.SetRaceSidesAsync(race, blue, red, 1);
        Assert.Equal(new RaceSides(blue, red, 1), await _service.GetRaceSidesAsync(race));

        await _service.SetRaceSidesAsync(race, null, null, null);
        Assert.Equal(new RaceSides(null, null, null), await _service.GetRaceSidesAsync(race));
        Assert.Empty(_context.RaceTeams.Where(rt => rt.RaceId == race));
    }

    [Fact]
    public async Task SetRaceSidesAsync_Changed_RescoresTheRacesSeries()
    {
        var seriesService = new Moq.Mock<ISeriesService>();
        var service = new TeamService(_context, seriesService.Object);
        var red = await Team("Red", "1");
        var blue = await Team("Blue", "2");
        var race = Race();
        var seriesId = _context.Series.First().Id;
        _context.SeriesRaces.Add(new Db.SeriesRace { SeriesId = seriesId, RaceId = race });
        await _context.SaveChangesAsync();

        await service.SetRaceSidesAsync(race, red, blue, 1, "scorer");
        // The same sides again: nothing to rescore.
        await service.SetRaceSidesAsync(race, red, blue, 1, "scorer");

        seriesService.Verify(s => s.UpdateSeriesResults(seriesId, "scorer", true), Moq.Times.Once);
    }

    [Fact]
    public async Task CreateScheduledRacesAsync_CreatesScheduledRacesWithSidesAndFlights()
    {
        var red = await Team("Red", "1");
        var blue = await Team("Blue", "2");
        var green = await Team("Green", "3");
        var seriesId = _context.RegattaSeries.First(rs => rs.RegattaId == _regatta.Id).SeriesId;
        var date = new DateTime(2026, 6, 6);
        var suggested = RoundRobinScheduler.Suggest([red, blue, green], 1, 1, firstFlight: 4);

        var count = await _service.CreateScheduledRacesAsync(seriesId, _fleet.Id, date, suggested, "scorer");

        Assert.Equal(3, count);
        var races = _context.Races
            .Where(r => r.SeriesRaces.Any(sr => sr.SeriesId == seriesId) && r.Date == date)
            .OrderBy(r => r.Order)
            .ToList();
        Assert.Equal(3, races.Count);
        Assert.All(races, r => Assert.Equal(RaceState.Scheduled, r.State));
        Assert.Equal([4, 5, 6], races.Select(r => r.Flight!.Value));
        Assert.Equal([1, 2, 3], races.Select(r => r.Order));
        foreach (var (race, pairing) in races.Zip(suggested))
        {
            Assert.Equal(new RaceSides(pairing.PortTeamId, pairing.StarboardTeamId, pairing.Flight),
                await _service.GetRaceSidesAsync(race.Id));
        }
        Assert.Equal(3, await _service.GetRaceCountWithSidesAsync(seriesId));
    }

    [Fact]
    public async Task CreateScheduledRacesAsync_SeriesNotInARegatta_Refused()
    {
        var red = await Team("Red", "1");
        var blue = await Team("Blue", "2");
        var series = _context.Series.First(s => !_context.RegattaSeries.Any(rs => rs.SeriesId == s.Id));

        await Assert.ThrowsAsync<TeamRuleException>(() => _service.CreateScheduledRacesAsync(series.Id, _fleet.Id,
            DateTime.Today, [new ScheduledPairing(red, blue, 1, 1)], "scorer"));
    }

    [Fact]
    public async Task CreateScheduledRacesAsync_TeamOfAnotherRegatta_Refused()
    {
        var red = await Team("Red", "1");
        var seriesId = _context.RegattaSeries.First(rs => rs.RegattaId == _regatta.Id).SeriesId;

        await Assert.ThrowsAsync<TeamRuleException>(() => _service.CreateScheduledRacesAsync(seriesId, _fleet.Id,
            DateTime.Today, [new ScheduledPairing(red, Guid.NewGuid(), 1, 1)], "scorer"));
    }

    [Fact]
    public async Task CreateStageAsync_NewSeriesOfTheRegattaLikeTheFirst()
    {
        var first = _context.RegattaSeries.Include(rs => rs.Series).First(rs => rs.RegattaId == _regatta.Id).Series;
        first.FleetId = _fleet.Id;
        first.ScoringSystemId = _context.ScoringSystems.First().Id;
        await _context.SaveChangesAsync();

        var id = await _service.CreateStageAsync(first.Id, " Final four ", "scorer");
        var again = await _service.CreateStageAsync(first.Id, "Final four", "scorer");

        var stage = _context.Series.Include(s => s.Season).Single(s => s.Id == id);
        Assert.EndsWith("Final four", stage.Name);
        Assert.Equal(first.FleetId, stage.FleetId);
        Assert.Equal(first.ScoringSystemId, stage.ScoringSystemId);
        Assert.Equal(Db.SeriesType.Regatta, stage.Type);
        Assert.True(stage.ExcludeFromCompetitorStats);
        Assert.Contains(_context.RegattaSeries, rs => rs.RegattaId == _regatta.Id && rs.SeriesId == id);
        var second = _context.Series.Single(s => s.Id == again);
        Assert.NotEqual(stage.UrlName, second.UrlName);
    }

    [Fact]
    public async Task CreateStageAsync_NoName_Refused()
    {
        var first = _context.RegattaSeries.First(rs => rs.RegattaId == _regatta.Id).SeriesId;

        await Assert.ThrowsAsync<TeamRuleException>(() => _service.CreateStageAsync(first, " ", "scorer"));
    }

    [Fact]
    public async Task CreateFirstStageAsync_SeriesOfTheRegattasFleetAndScoringSystem()
    {
        var system = _context.ScoringSystems.First();
        _regatta.ScoringSystemId = system.Id;
        _context.RegattaFleets.RemoveRange(_context.RegattaFleets.Where(rf => rf.RegattaId == _regatta.Id));
        _context.RegattaFleets.Add(new Db.RegattaFleet { RegattaId = _regatta.Id, FleetId = _fleet.Id });
        await _context.SaveChangesAsync();

        var id = await _service.CreateFirstStageAsync(_regatta.Id, " Round Robin 1 ", "scorer");

        var stage = _context.Series.Single(s => s.Id == id);
        Assert.EndsWith("Round Robin 1", stage.Name);
        Assert.Equal(_fleet.Id, stage.FleetId);
        Assert.Equal(system.Id, stage.ScoringSystemId);
        Assert.Equal(Db.SeriesType.Regatta, stage.Type);
        Assert.True(stage.ExcludeFromCompetitorStats);
        Assert.Contains(_context.RegattaSeries, rs => rs.RegattaId == _regatta.Id && rs.SeriesId == id);
    }

    [Fact]
    public async Task CreateFirstStageAsync_NoFleet_Refused()
    {
        _context.RegattaFleets.RemoveRange(_context.RegattaFleets.Where(rf => rf.RegattaId == _regatta.Id));
        await _context.SaveChangesAsync();

        await Assert.ThrowsAsync<TeamRuleException>(
            () => _service.CreateFirstStageAsync(_regatta.Id, "Round Robin 1", "scorer"));
    }

    [Fact]
    public async Task SetRaceSidesAsync_OneTeamOrTheSameTeam_Refused()
    {
        var red = await Team("Red", "1");
        var race = Race();

        await Assert.ThrowsAsync<TeamRuleException>(() => _service.SetRaceSidesAsync(race, red, null, 1));
        await Assert.ThrowsAsync<TeamRuleException>(() => _service.SetRaceSidesAsync(race, red, red, 1));
    }

    [Fact]
    public async Task DeleteTeamAsync_InARace_Refused()
    {
        var red = await Team("Red", "1");
        var blue = await Team("Blue", "2");
        var green = await Team("Green", "3");
        await _service.SetRaceSidesAsync(Race(), red, blue, 1);

        var ex = await Assert.ThrowsAsync<TeamRuleException>(() => _service.DeleteTeamAsync(red));
        Assert.Contains("1 race", ex.Message);

        await _service.DeleteTeamAsync(green);
        Assert.Null(await _service.GetTeamAsync(green));
        Assert.Empty(_context.TeamMembers.Where(m => m.TeamId == green));
    }

    // A second stage of the regatta, beside the first.
    private async Task<(Guid First, Guid Second)> TwoStages()
    {
        var first = _context.RegattaSeries.First(rs => rs.RegattaId == _regatta.Id).SeriesId;
        var second = await _service.CreateStageAsync(first, "Final", "scorer");
        return (first, second);
    }

    [Fact]
    public async Task SaveStageAsync_RenamesKeepsAddressSavesSettingsAndRescoresOnce()
    {
        var seriesService = new Moq.Mock<ISeriesService>();
        var service = new TeamService(_context, seriesService.Object);
        var (first, second) = await TwoStages();
        var before = _context.Series.Single(s => s.Id == second);
        var urlName = before.UrlName;
        var oldName = before.Name;

        await service.SaveStageAsync(second, "  Gold final ", true, first, 2, "scorer");

        var series = _context.Series.Single(s => s.Id == second);
        Assert.Equal(oldName[..^"Final".Length] + "Gold final", series.Name);
        Assert.Equal(urlName, series.UrlName);
        var settings = await service.GetStageSettingsAsync(second);
        Assert.True(settings.IsCompleted);
        Assert.Equal(first, settings.CarryForwardFromSeriesId);
        Assert.Equal(2, settings.DisplayOrder);
        seriesService.Verify(s => s.UpdateSeriesResults(second, "scorer", true), Moq.Times.Once());
    }

    [Fact]
    public async Task SaveStageAsync_NameOfAnotherStage_Allowed()
    {
        var (first, second) = await TwoStages();

        await _service.SaveStageAsync(first, "Final", false, null, null, "scorer");

        Assert.Equal(_context.Series.Single(s => s.Id == second).Name, _context.Series.Single(s => s.Id == first).Name);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task SaveStageAsync_NoName_RefusedNothingSaved(string name)
    {
        var (first, second) = await TwoStages();

        await Assert.ThrowsAsync<TeamRuleException>(() => _service.SaveStageAsync(second, name, true, first, null, "scorer"));

        Assert.Null((await _service.GetStageSettingsAsync(second)).CarryForwardFromSeriesId);
    }

    [Fact]
    public async Task SaveStageAsync_RefusedSetting_NameNotSaved()
    {
        var (first, second) = await TwoStages();
        await _service.SaveStageSettingsAsync(second, false, first, null, "scorer");
        var oldName = _context.Series.Single(s => s.Id == first).Name;

        await Assert.ThrowsAsync<TeamRuleException>(() => _service.SaveStageAsync(first, "Gold", false, second, null, "scorer"));
        await Assert.ThrowsAsync<TeamRuleException>(() => _service.SaveStageAsync(first, "Gold", false, null, 100, "scorer"));

        Assert.Equal(oldName, _context.Series.Single(s => s.Id == first).Name);
    }

    [Fact]
    public async Task CarriesFromAsync_FollowsTheChain()
    {
        var (first, second) = await TwoStages();
        var third = await _service.CreateStageAsync(first, "Petit final", "scorer");
        await _service.SaveStageSettingsAsync(second, false, first, null, "scorer");
        await _service.SaveStageSettingsAsync(third, false, second, null, "scorer");

        Assert.True(await _service.CarriesFromAsync(third, first));
        Assert.True(await _service.CarriesFromAsync(second, first));
        Assert.False(await _service.CarriesFromAsync(first, third));
    }

    [Fact]
    public async Task GetStageSettingsAsync_NoSettings_InProgressCarryingNothing()
    {
        var (first, _) = await TwoStages();

        var settings = await _service.GetStageSettingsAsync(first);

        Assert.False(settings.IsCompleted);
        Assert.Null(settings.CarryForwardFromSeriesId);
        Assert.Empty(settings.Penalties);
    }

    [Fact]
    public async Task SaveStageSettingsAsync_SavesAndRescores()
    {
        var seriesService = new Moq.Mock<ISeriesService>();
        var service = new TeamService(_context, seriesService.Object);
        var (first, second) = await TwoStages();

        await service.SaveStageSettingsAsync(second, true, first, 2, "scorer");
        await service.SaveStageSettingsAsync(second, false, first, null, "scorer");

        var settings = await service.GetStageSettingsAsync(second);
        Assert.False(settings.IsCompleted);
        Assert.Equal(first, settings.CarryForwardFromSeriesId);
        Assert.Null(settings.DisplayOrder);
        Assert.Single(_context.TeamStages.Where(s => s.SeriesId == second));
        seriesService.Verify(s => s.UpdateSeriesResults(second, "scorer", true), Moq.Times.Exactly(2));
    }

    [Fact]
    public async Task SaveStageSettingsAsync_DisplayOrder_Saved()
    {
        var (first, _) = await TwoStages();

        await _service.SaveStageSettingsAsync(first, false, null, 3, "scorer");

        Assert.Equal(3, (await _service.GetStageSettingsAsync(first)).DisplayOrder);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(100)]
    public async Task SaveStageSettingsAsync_DisplayOrderOutOfRange_Refused(int displayOrder)
    {
        var (first, _) = await TwoStages();

        await Assert.ThrowsAsync<TeamRuleException>(() => _service.SaveStageSettingsAsync(first, false, null, displayOrder, "scorer"));
    }

    [Fact]
    public async Task SaveStageSettingsAsync_CarryFromItself_Refused()
    {
        var (_, second) = await TwoStages();

        await Assert.ThrowsAsync<TeamRuleException>(() => _service.SaveStageSettingsAsync(second, false, second, null, "scorer"));
    }

    [Fact]
    public async Task SaveStageSettingsAsync_CarryFromASeriesOfAnotherRegatta_Refused()
    {
        var (_, second) = await TwoStages();
        var other = _context.Series.First(s => !_context.RegattaSeries.Any(rs => rs.SeriesId == s.Id));

        await Assert.ThrowsAsync<TeamRuleException>(() => _service.SaveStageSettingsAsync(second, false, other.Id, null, "scorer"));
    }

    [Fact]
    public async Task SaveStageSettingsAsync_CarryFromAStageCarryingFromThisOne_Refused()
    {
        var (first, second) = await TwoStages();
        await _service.SaveStageSettingsAsync(second, false, first, null, "scorer");

        var ex = await Assert.ThrowsAsync<TeamRuleException>(() => _service.SaveStageSettingsAsync(first, false, second, null, "scorer"));
        Assert.Contains("carries results forward from this one", ex.Message);
    }

    [Fact]
    public async Task AddPenaltyAsync_SavedAndListed()
    {
        var (first, _) = await TwoStages();
        var red = await Team("Red", "1");

        var id = await _service.AddPenaltyAsync(first, red, 0.5m, " Race 2.1: rule 14 ", "scorer");

        var penalty = Assert.Single((await _service.GetStageSettingsAsync(first)).Penalties);
        Assert.Equal(id, penalty.Id);
        Assert.Equal(red, penalty.TeamId);
        Assert.Equal(0.5m, penalty.WinsDeducted);
        Assert.Equal("Race 2.1: rule 14", penalty.Reason);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(100)]
    public async Task AddPenaltyAsync_WinsOutOfRange_Refused(decimal wins)
    {
        var (first, _) = await TwoStages();
        var red = await Team("Red", "1");

        await Assert.ThrowsAsync<TeamRuleException>(() => _service.AddPenaltyAsync(first, red, wins, null, "scorer"));
    }

    [Fact]
    public async Task AddPenaltyAsync_TeamOfAnotherRegatta_Refused()
    {
        var (first, _) = await TwoStages();

        await Assert.ThrowsAsync<TeamRuleException>(() => _service.AddPenaltyAsync(first, Guid.NewGuid(), 1m, null, "scorer"));
    }

    [Fact]
    public async Task DeletePenaltyAsync_RemovesIt()
    {
        var (first, _) = await TwoStages();
        var red = await Team("Red", "1");
        var id = await _service.AddPenaltyAsync(first, red, 1m, null, "scorer");

        var seriesId = await _service.DeletePenaltyAsync(id, "scorer");

        Assert.Equal(first, seriesId);
        Assert.Empty(_context.TeamPenalties);
        Assert.Null(await _service.DeletePenaltyAsync(id, "scorer"));
    }

    [Fact]
    public async Task DeleteTeamAsync_WithPenalties_RemovesThem()
    {
        var (first, _) = await TwoStages();
        var red = await Team("Red", "1");
        await _service.AddPenaltyAsync(first, red, 1m, null, "scorer");

        await _service.DeleteTeamAsync(red);

        Assert.Empty(_context.TeamPenalties);
    }

    [Fact]
    public async Task GetStageRacesWithSidesAsync_FromSavedResults_LeavesOutRacesNobodyFinished()
    {
        var seriesId = Guid.NewGuid();
        var (red, blue, green) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var results = new SailScores.Core.FlatModel.FlatResults
        {
            Teams = new SailScores.Core.FlatModel.FlatTeamResults
            {
                Races =
                [
                    new() { PortTeamId = red, StarboardTeamId = blue, Sailed = true },
                    new() { PortTeamId = blue, StarboardTeamId = green, Sailed = true, NoFinisher = true },
                    new() { PortTeamId = green, StarboardTeamId = blue, Sailed = true },
                    new() { PortTeamId = green, StarboardTeamId = red, Sailed = false },
                    new() { PortTeamId = red, StarboardTeamId = green, Sailed = true, CarriedFrom = "Round Robin" }
                ]
            }
        };
        _context.HistoricalResults.Add(new Db.HistoricalResults
        {
            Id = Guid.NewGuid(), SeriesId = seriesId, IsCurrent = true, Created = DateTime.UtcNow,
            Results = Newtonsoft.Json.JsonConvert.SerializeObject(results)
        });
        _context.HistoricalResults.Add(new Db.HistoricalResults
        {
            Id = Guid.NewGuid(), SeriesId = seriesId, IsCurrent = false, Created = DateTime.UtcNow.AddDays(-1),
            Results = "{}"
        });
        await _context.SaveChangesAsync();

        var races = await _service.GetStageRacesWithSidesAsync(seriesId);

        Assert.Equal([(red, blue), (green, blue), (green, red), (red, green)], races);
        Assert.Empty(await _service.GetStageRacesWithSidesAsync(Guid.NewGuid()));
    }
}
