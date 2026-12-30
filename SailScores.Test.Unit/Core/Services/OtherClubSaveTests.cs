using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SailScores.Api.Dtos;
using SailScores.Core.JobQueue;
using SailScores.Core.Mapping;
using SailScores.Core.Model;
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

// Callers check that the user may edit the club in the request, so a save must refuse a record,
// or a link to one, that belongs to another club.
public class OtherClubSaveTests
{
    private readonly ISailScoresContext _context = InMemoryContextBuilder.GetContext();
    private readonly RaceService _raceService;
    private readonly CompetitorService _competitorService;
    private readonly Guid _clubId;
    private readonly Db.Club _otherClub;
    private readonly Db.BoatClass _otherClass;
    private readonly Db.Fleet _otherFleet;
    private readonly Db.Series _otherSeries;
    private readonly Db.Competitor _otherCompetitor;
    private readonly Db.Race _otherRace;

    public OtherClubSaveTests()
    {
        _clubId = _context.Clubs.First().Id;
        _otherClub = new Db.Club { Id = Guid.NewGuid(), Name = "Other", Initials = "OTH" };
        _otherClass = new Db.BoatClass { Id = Guid.NewGuid(), ClubId = _otherClub.Id, Name = "Theirs" };
        _otherFleet = new Db.Fleet { Id = Guid.NewGuid(), ClubId = _otherClub.Id, Name = "Theirs" };
        _otherSeries = new Db.Series { Id = Guid.NewGuid(), ClubId = _otherClub.Id, Name = "Theirs" };
        _otherCompetitor = new Db.Competitor
        {
            Id = Guid.NewGuid(), ClubId = _otherClub.Id, Name = "Theirs", SailNumber = "1",
            BoatClassId = _otherClass.Id, IsActive = true
        };
        _otherRace = new Db.Race
        {
            Id = Guid.NewGuid(), ClubId = _otherClub.Id, Name = "Theirs", Date = DateTime.Today,
            Fleet = _otherFleet
        };
        _context.Clubs.Add(_otherClub);
        _context.BoatClasses.Add(_otherClass);
        _context.Fleets.Add(_otherFleet);
        _context.Series.Add(_otherSeries);
        _context.Competitors.Add(_otherCompetitor);
        _context.Races.Add(_otherRace);
        _context.SaveChanges();

        _raceService = new RaceService(
            _context,
            Mock.Of<ISeriesService>(),
            Mock.Of<IBackgroundTaskQueue>(),
            NullLogger<IRaceService>.Instance,
            Mock.Of<IServiceScopeFactory>());
        _competitorService = new CompetitorService(
            _context,
            Mock.Of<IForwarderService>(),
            Mock.Of<IClubService>(),
            Mock.Of<IConversionService>());
    }

    private RaceDto NewRace() => new()
    {
        ClubId = _clubId, Name = "Mine", Date = DateTime.Today, Order = 1, SeriesIds = []
    };

    [Fact]
    public async Task RaceSaveAsync_OtherClubsRace_ThrowsAndLeavesRace()
    {
        var race = NewRace();
        race.Id = _otherRace.Id;

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _raceService.SaveAsync(race));

        var saved = await _context.Races.AsNoTracking()
            .SingleAsync(r => r.Id == _otherRace.Id, TestContext.Current.CancellationToken);
        Assert.Equal("Theirs", saved.Name);
    }

    [Fact]
    public async Task RaceSaveAsync_OtherClubsFleet_Throws()
    {
        var race = NewRace();
        race.FleetId = _otherFleet.Id;

        await AssertRaceRefusedAsync(race);
    }

    [Fact]
    public async Task RaceSaveAsync_OtherClubsSeries_Throws()
    {
        var race = NewRace();
        race.SeriesIds = [_otherSeries.Id];

        await AssertRaceRefusedAsync(race);
    }

    [Fact]
    public async Task RaceSaveAsync_OtherClubsCompetitor_Throws()
    {
        var race = NewRace();
        race.Scores = [new ScoreDto { CompetitorId = _otherCompetitor.Id, Place = 1 }];

        await AssertRaceRefusedAsync(race);
    }

    private async Task AssertRaceRefusedAsync(RaceDto race)
    {
        var before = await _context.Races.CountAsync(TestContext.Current.CancellationToken);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _raceService.SaveAsync(race));

        Assert.Equal(before, await _context.Races.CountAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task RaceSaveAsync_OwnFleetSeriesAndCompetitor_Saves()
    {
        var race = NewRace();
        race.FleetId = _context.Fleets.First(f => f.ClubId == _clubId).Id;
        race.SeriesIds = [_context.Series.First(s => s.ClubId == _clubId).Id];
        race.Scores =
        [
            new ScoreDto { CompetitorId = _context.Competitors.First(c => c.ClubId == _clubId).Id, Place = 1 }
        ];

        var id = await _raceService.SaveAsync(race);

        Assert.Equal(1, await _context.Scores.CountAsync(
            s => s.RaceId == id, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task CompetitorSaveAsync_OtherClubsCompetitor_ThrowsAndLeavesCompetitor()
    {
        var dto = new CompetitorDto
        {
            Id = _otherCompetitor.Id, ClubId = _clubId, Name = "Mine", SailNumber = "2",
            BoatClassId = _context.BoatClasses.First(c => c.ClubId == _clubId).Id, IsActive = true
        };

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _competitorService.SaveAsync(dto));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _competitorService.SaveAsync(dto.ToModel()));

        var saved = await _context.Competitors.AsNoTracking()
            .SingleAsync(c => c.Id == _otherCompetitor.Id, TestContext.Current.CancellationToken);
        Assert.Equal("Theirs", saved.Name);
    }

    [Fact]
    public async Task CompetitorSaveAsync_NewInOtherClubsClass_Throws()
    {
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _competitorService.SaveAsync(new Competitor
        {
            ClubId = _clubId, Name = "Mine", SailNumber = "2", BoatClassId = _otherClass.Id, IsActive = true
        }));

        Assert.False(await _context.Competitors.AnyAsync(
            c => c.Name == "Mine", TestContext.Current.CancellationToken));
    }
}
