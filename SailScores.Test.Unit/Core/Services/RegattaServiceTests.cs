using AutoMapper;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Moq;
using SailScores.Api.Enumerations;
using SailScores.Core.Mapping;
using SailScores.Core.Services;
using SailScores.Database;
using SailScores.Database.Entities;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace SailScores.Test.Unit.Core.Services;

public class RegattaServiceTests
{
    private readonly Regatta _regatta;
    private readonly DbObjectBuilder _dbObjectBuilder;
    private readonly RegattaService _service;
    private readonly IMapper _mapper;
    private readonly ISailScoresContext _context;
    private readonly Guid _clubId;
    private readonly Mock<ISeriesService> _mockSeriesService;
    private readonly Mock<IForwarderService> _mockForwarderService;
    private readonly Mock<ICompetitorService> _mockCompetitorService;
    private readonly string _clubInitials;

    public RegattaServiceTests()
    {

        _context = Utilities.InMemoryContextBuilder.GetContext();
        _clubInitials = _context.Clubs.FirstAsync(System.Threading.CancellationToken.None).GetAwaiter().GetResult().Initials;
        _clubId = _context.Clubs.FirstAsync(System.Threading.CancellationToken.None).GetAwaiter().GetResult().Id;
        _regatta = _context.Regattas.FirstAsync(System.Threading.CancellationToken.None).GetAwaiter().GetResult();


        _mockSeriesService = new Mock<ISeriesService>();
        _mockForwarderService = new Mock<IForwarderService>();
        _mockCompetitorService = new Mock<ICompetitorService>();

        var config = new MapperConfiguration(opts =>
        {
            opts.AddProfile(new DbToModelMappingProfile());
        });

        _mapper = config.CreateMapper();

        // Fake competitor service: return competitors for a fleet from the in-memory context
        _mockCompetitorService
            .Setup(m => m.GetCompetitorsForFleetAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<bool>()))
            .Returns((Guid clubId, Guid fleetId, bool includeInactive) =>
            {
                // find fleet or fall back to first
                var fleet = _context.Fleets.FirstOrDefaultAsync(f => f.Id == fleetId, TestContext.Current.CancellationToken).GetAwaiter().GetResult()
                    ?? _context.Fleets.FirstAsync(TestContext.Current.CancellationToken).GetAwaiter().GetResult();
                var comps = fleet.CompetitorFleets?.Select(cf => cf.Competitor).ToList() ?? new List<SailScores.Database.Entities.Competitor>();
                var mapped = comps.Select(c => _mapper.Map<SailScores.Core.Model.Competitor>(c));
                var dict = new Dictionary<string, IEnumerable<SailScores.Core.Model.Competitor>>() { { string.Empty, mapped } };
                return Task.FromResult(dict);
            });

        // Fake competitor service: GetCompetitorsAsync(Guid clubId, Guid? fleetId, bool includeInactive)
        _mockCompetitorService
            .Setup(m => m.GetCompetitorsAsync(It.IsAny<Guid>(), It.IsAny<Guid?>(), It.IsAny<bool>()))
            .Returns((Guid clubId, Guid? fleetId, bool includeInactive) =>
            {
                IEnumerable<SailScores.Database.Entities.Competitor> comps;
                if (fleetId.HasValue)
                {
                    var fleet = _context.Fleets.FirstOrDefaultAsync(f => f.Id == fleetId.Value, TestContext.Current.CancellationToken).GetAwaiter().GetResult()
                        ?? _context.Fleets.FirstAsync(TestContext.Current.CancellationToken).GetAwaiter().GetResult();
                    comps = fleet.CompetitorFleets?.Select(cf => cf.Competitor) ?? Enumerable.Empty<SailScores.Database.Entities.Competitor>();
                }
                else
                {
                    comps = _context.Competitors.ToList();
                }

                var mapped = comps.Select(c => _mapper.Map<SailScores.Core.Model.Competitor>(c)).ToList();
                return Task.FromResult((IList<SailScores.Core.Model.Competitor>)mapped);
            });

        //yep, this means we are testing the real DbObjectBuilder as well:
        _dbObjectBuilder = new DbObjectBuilder(
            _context,
            _mapper
            );
        _service = new RegattaService(
            _mockSeriesService.Object,
            _mockForwarderService.Object,
            _context,
            _mockCompetitorService.Object,
            _dbObjectBuilder,
            _mapper,
            new MemoryCache(new MemoryCacheOptions())
            );

    }

    [Fact]
    public async Task GetAllRegattas_Always_CallsDb()
    {
        var result = await _service.GetAllRegattasAsync(_clubId);

        Assert.Single(result);
    }


    [Fact]
    public async Task GetRegattasDuringSpan_NoneInSpan_Returns0()
    {
        var result = await _service.GetRegattasDuringSpanAsync(DateTime.Today.AddDays(1), DateTime.Today.AddYears(3));

        Assert.Empty(result);
    }

    [Fact]
    public async Task SaveNewRegattaAsync_Null_Throws()
    {
        Exception ex = await Assert.ThrowsAsync<ArgumentNullException>(() => _service.SaveNewRegattaAsync(null));

        Assert.NotNull(ex);
    }

    [Fact]
    public async Task SaveNewRegattaAsync_NotNull_SaveToDb()
    {
        var newRegatta = new Regatta
        {
            Name = "New Regatta"
        };
        var result = await _service.SaveNewRegattaAsync(
            _mapper.Map<SailScores.Core.Model.Regatta>(newRegatta));

        Assert.Equal(2, await _context.Regattas.CountAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task UpdateAsync_Null_Throws()
    {
        Exception ex = await Assert.ThrowsAsync<ArgumentNullException>(() => _service.UpdateAsync(null));

        Assert.NotNull(ex);
    }

    [Fact]
    public async Task AddRaceToRegatta_Null_Throws()
    {
        Exception ex = await Assert.ThrowsAsync<ArgumentNullException>(() => _service.AddRaceToRegattaAsync(null, Guid.NewGuid()));

        Assert.NotNull(ex);
    }

    [Fact]
    public async Task GetRegattaAsync_ReturnsRegatta()
    {
        var result = await _service.GetRegattaAsync(
            _clubInitials,
            _regatta.Season.UrlName,
            _regatta.UrlName);

        Assert.NotNull(result);
    }

    [Fact]
    public async Task AddRaceToRegattaAsync_NotNull_SavesToDb()
    {
        var race = new Race
        {
            Id = Guid.NewGuid(),
            Fleet = _mapper.Map<Fleet>(await _context.Fleets.FirstAsync(TestContext.Current.CancellationToken))
        };
    
        await _service.AddRaceToRegattaAsync(
            _mapper.Map<SailScores.Core.Model.Race>(race),
            _regatta.Id);

        var savedRegatta = await _context.Regattas.FirstAsync(TestContext.Current.CancellationToken);
        Assert.Contains(savedRegatta.RegattaSeries, rs =>
                rs.Series.RaceSeries != null
                && rs.Series.RaceSeries.Any(r => r.RaceId == race.Id));
    }

    [Fact]
    public async Task AddRaceToRegattaAsync_TwoRegattasShareFleet_UsesEachRegattasOwnSeries()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var fleet = await _context.Fleets.FirstAsync(cancellationToken);
        var otherRegatta = new Regatta
        {
            Id = Guid.NewGuid(),
            ClubId = _clubId,
            Name = "Other Regatta",
            Season = _regatta.Season,
            RegattaSeries = new List<RegattaSeries>(),
            RegattaFleet = new List<RegattaFleet>()
        };
        _context.Regattas.Add(otherRegatta);
        await _context.SaveChangesAsync();
        var firstRace = Guid.NewGuid();
        var otherRace = Guid.NewGuid();
        var laterRace = Guid.NewGuid();

        await AddRaceToRegatta(firstRace, fleet, _regatta.Id);
        await AddRaceToRegatta(otherRace, fleet, otherRegatta.Id);
        await AddRaceToRegatta(laterRace, fleet, _regatta.Id);

        Assert.Equal(
            new[] { firstRace, laterRace }.OrderBy(id => id),
            (await GetRegattaRaceIds(_regatta.Id)).OrderBy(id => id));
        Assert.Equal(new[] { otherRace }, await GetRegattaRaceIds(otherRegatta.Id));
    }

    // A team racing regatta's stages are several series in one fleet.
    [Fact]
    public async Task AddRaceToRegattaAsync_TwoStagesInTheFleet_UsesTheChosenStage()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var fleet = await _context.Fleets.FirstAsync(cancellationToken);
        var dbRegatta = await _context.Regattas.Include(r => r.RegattaSeries).FirstAsync(r => r.Id == _regatta.Id, cancellationToken);
        Series Stage(string name)
        {
            var series = new Series
            {
                Id = Guid.NewGuid(), ClubId = _clubId, Name = name, UrlName = name, FleetId = fleet.Id,
                Season = _regatta.Season, RaceSeries = new List<SeriesRace>()
            };
            _context.Series.Add(series);
            dbRegatta.RegattaSeries.Add(new RegattaSeries { Regatta = dbRegatta, Series = series });
            return series;
        }
        var roundRobin = Stage("round-robin");
        var final = Stage("final");
        await _context.SaveChangesAsync(cancellationToken);
        var finalRace = Guid.NewGuid();
        var otherRace = Guid.NewGuid();

        await _service.AddRaceToRegattaAsync(
            _mapper.Map<SailScores.Core.Model.Race>(new Race { Id = finalRace, Fleet = fleet }), _regatta.Id, final.Id);
        // Without a stage, a fleet with several series still takes the race (in one of them).
        await _service.AddRaceToRegattaAsync(
            _mapper.Map<SailScores.Core.Model.Race>(new Race { Id = otherRace, Fleet = fleet }), _regatta.Id);

        var finalRaces = await _context.SeriesRaces.Where(sr => sr.SeriesId == final.Id).Select(sr => sr.RaceId)
            .ToListAsync(cancellationToken);
        Assert.Contains(finalRace, finalRaces);
        Assert.Single(_context.SeriesRaces.Where(sr => sr.RaceId == otherRace));
        Assert.Single(_context.SeriesRaces.Where(sr => sr.RaceId == finalRace));
    }

    private async Task AddRaceToRegatta(Guid raceId, Fleet fleet, Guid regattaId)
    {
        var race = new Race { Id = raceId, Fleet = fleet };
        await _service.AddRaceToRegattaAsync(
            _mapper.Map<SailScores.Core.Model.Race>(race),
            regattaId);
    }

    private async Task<List<Guid>> GetRegattaRaceIds(Guid regattaId)
    {
        return await _context.Regattas
            .Where(r => r.Id == regattaId)
            .SelectMany(r => r.RegattaSeries)
            .SelectMany(rs => rs.Series.RaceSeries)
            .Select(sr => sr.RaceId)
            .ToListAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task AddFleetToRegattaAsync_AddsToDb()
    {
        var fleet = _context.Fleets
                .ToList()
                .Where(f => !_regatta.RegattaFleet.Any(rf => rf.FleetId == f.Id))
                .First();

        await _service.AddFleetToRegattaAsync(fleet.Id, _regatta.Id);

        Assert.Contains(_context.Regattas.First().RegattaFleet, rf =>
                rf.FleetId == fleet.Id);
    }

    [Fact]
    public async Task GetRegattaAsync_ForSelectedBoatsFleet_IncludesInactiveCompetitors()
    {
        var club = await _context.Clubs.FirstAsync(TestContext.Current.CancellationToken);
        var season = await _context.Seasons.FirstAsync(TestContext.Current.CancellationToken);
        var inactiveCompetitor = await _context.Competitors.FirstAsync(c => c.IsActive == false, TestContext.Current.CancellationToken);
        var selectedBoatsFleet = new Fleet
        {
            Id = Guid.NewGuid(),
            ClubId = club.Id,
            Name = "Selected Boats Fleet",
            FleetType = FleetType.SelectedBoats
        };

        _context.Fleets.Add(selectedBoatsFleet);
        _context.CompetitorFleets.Add(new CompetitorFleet
        {
            FleetId = selectedBoatsFleet.Id,
            CompetitorId = inactiveCompetitor.Id
        });

        var regatta = new Regatta
        {
            Id = Guid.NewGuid(),
            ClubId = club.Id,
            Name = "Inactive Competitor Regatta",
            UrlName = "inactive-competitor-regatta",
            Season = season,
            RegattaFleet = new List<RegattaFleet>
            {
                new RegattaFleet
                {
                    Fleet = selectedBoatsFleet
                }
            },
            RegattaSeries = new List<RegattaSeries>()
        };

        _context.Regattas.Add(regatta);
        await _context.SaveChangesAsync();

        var result = await _service.GetRegattaAsync(regatta.Id);

        Assert.Contains(result.Fleets.Single().Competitors, c => c.Id == inactiveCompetitor.Id);
    }

    [Fact]
    public async Task UpdateAsync_WhenScoringSystemChanges_ClearsAssociatedSeriesScoringOverridesAndRecalculatesResults()
    {
        var club = await _context.Clubs.FirstAsync(TestContext.Current.CancellationToken);
        var season = await _context.Seasons.FirstAsync(TestContext.Current.CancellationToken);
        var originalScoringSystemId = Guid.NewGuid();
        var newScoringSystemId = Guid.NewGuid();

        var regatta = new Regatta
        {
            Id = Guid.NewGuid(),
            ClubId = club.Id,
            Name = "Scoring Update Regatta",
            UrlName = "scoring-update-regatta",
            Season = season,
            ScoringSystemId = originalScoringSystemId,
            RegattaSeries = new List<RegattaSeries>(),
            RegattaFleet = new List<RegattaFleet>()
        };

        _context.Regattas.Add(regatta);
        await _context.SaveChangesAsync();

        var seriesWithRaces = new Series
        {
            Id = Guid.NewGuid(),
            ClubId = club.Id,
            Name = "Series With Races",
            UrlName = "series-with-races",
            Season = season,
            ScoringSystemId = originalScoringSystemId,
            RaceSeries = new List<SeriesRace>()
        };

        var seriesWithoutRaces = new Series
        {
            Id = Guid.NewGuid(),
            ClubId = club.Id,
            Name = "Series Without Races",
            UrlName = "series-without-races",
            Season = season,
            ScoringSystemId = originalScoringSystemId,
            RaceSeries = new List<SeriesRace>()
        };

        _context.Series.AddRange(seriesWithRaces, seriesWithoutRaces);
        await _context.SaveChangesAsync();

        _context.RegattaSeries.AddRange(
            new RegattaSeries { RegattaId = regatta.Id, SeriesId = seriesWithRaces.Id },
            new RegattaSeries { RegattaId = regatta.Id, SeriesId = seriesWithoutRaces.Id });

        _context.SeriesRaces.Add(new SeriesRace
        {
            SeriesId = seriesWithRaces.Id,
            RaceId = Guid.NewGuid()
        });

        await _context.SaveChangesAsync();

        var model = new SailScores.Core.Model.Regatta
        {
            Id = regatta.Id,
            ClubId = club.Id,
            Name = regatta.Name,
            UrlName = regatta.UrlName,
            Season = new SailScores.Core.Model.Season { Id = season.Id },
            ScoringSystemId = newScoringSystemId,
            Fleets = new List<SailScores.Core.Model.Fleet>()
        };

        await _service.UpdateAsync(model);

        var updatedRegatta = await _context.Regattas.SingleAsync(r => r.Id == regatta.Id);
        var updatedSeriesWithRaces = await _context.Series.SingleAsync(s => s.Id == seriesWithRaces.Id);
        var updatedSeriesWithoutRaces = await _context.Series.SingleAsync(s => s.Id == seriesWithoutRaces.Id);

        Assert.Equal(newScoringSystemId, updatedRegatta.ScoringSystemId);
        Assert.Null(updatedSeriesWithRaces.ScoringSystemId);
        Assert.Null(updatedSeriesWithoutRaces.ScoringSystemId);
        _mockSeriesService.Verify(s => s.UpdateSeriesResults(seriesWithRaces.Id, string.Empty, true), Times.Once);
        _mockSeriesService.Verify(s => s.UpdateSeriesResults(seriesWithoutRaces.Id, string.Empty, true), Times.Never);
    }

    private async Task<(Regatta Regatta, Fleet Fleet)> AddRegattaWithFleetAsync()
    {
        var fleet = new Fleet { Id = Guid.NewGuid(), ClubId = _clubId, Name = "Lasers", ShortName = "Laser" };
        var regatta = new Regatta
        {
            Id = Guid.NewGuid(),
            ClubId = _clubId,
            Name = "Heats Regatta",
            Season = _regatta.Season,
            StartDate = new DateTime(2026, 6, 6),
            EndDate = new DateTime(2026, 6, 7),
            RegattaSeries = new List<RegattaSeries>(),
            RegattaFleet = new List<RegattaFleet> { new() { FleetId = fleet.Id } }
        };
        _context.Fleets.Add(fleet);
        _context.Regattas.Add(regatta);
        await _context.SaveChangesAsync();
        return (regatta, fleet);
    }

    [Fact]
    public async Task EnsureFleetSeriesAsync_FleetWithoutSeries_CreatesEmptySeriesWithRegattaDates()
    {
        var (regatta, fleet) = await AddRegattaWithFleetAsync();

        var seriesId = await _service.EnsureFleetSeriesAsync(regatta.Id, fleet.Id, "scorer");

        var series = await _context.Series.Include(s => s.RaceSeries)
            .SingleAsync(s => s.Id == seriesId, TestContext.Current.CancellationToken);
        Assert.Equal(fleet.Id, series.FleetId);
        Assert.Equal(SeriesType.Regatta, series.Type);
        Assert.True(series.ExcludeFromCompetitorStats);
        Assert.Empty(series.RaceSeries);
        Assert.Equal(new DateOnly(2026, 6, 6), series.EnforcedStartDate);
        Assert.Equal(new DateOnly(2026, 6, 7), series.EnforcedEndDate);
        Assert.Contains(await _context.RegattaSeries.ToListAsync(TestContext.Current.CancellationToken),
            rs => rs.RegattaId == regatta.Id && rs.SeriesId == seriesId);
        _mockSeriesService.Verify(s => s.UpdateSeriesResults(seriesId, "scorer", true), Times.Once);
    }

    [Fact]
    public async Task EnsureFleetSeriesAsync_CalledTwice_ReturnsTheSameSeries()
    {
        var (regatta, fleet) = await AddRegattaWithFleetAsync();

        var first = await _service.EnsureFleetSeriesAsync(regatta.Id, fleet.Id, "scorer");
        var second = await _service.EnsureFleetSeriesAsync(regatta.Id, fleet.Id, "scorer");

        Assert.Equal(first, second);
        Assert.Equal(1, await _context.RegattaSeries.CountAsync(rs => rs.RegattaId == regatta.Id,
            TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task EnsureFleetSeriesAsync_ThenRaceSaved_RaceJoinsThatSeries()
    {
        var (regatta, fleet) = await AddRegattaWithFleetAsync();
        var seriesId = await _service.EnsureFleetSeriesAsync(regatta.Id, fleet.Id, "scorer");
        var raceId = Guid.NewGuid();

        await AddRaceToRegatta(raceId, fleet, regatta.Id);

        Assert.Equal(new[] { raceId }, await GetRegattaRaceIds(regatta.Id));
        Assert.Equal(1, await _context.RegattaSeries.CountAsync(rs => rs.RegattaId == regatta.Id,
            TestContext.Current.CancellationToken));
        Assert.True(await _context.SeriesRaces.AnyAsync(sr => sr.SeriesId == seriesId && sr.RaceId == raceId,
            TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task EnsureFleetSeriesAsync_FleetNotInRegatta_Throws()
    {
        var (regatta, _) = await AddRegattaWithFleetAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _service.EnsureFleetSeriesAsync(regatta.Id, Guid.NewGuid(), "scorer"));
    }

    [Fact]
    public async Task GetRegattaForSeriesAsync_RegattaSeries_ReturnsRegattaWithSeason()
    {
        var (regatta, fleet) = await AddRegattaWithFleetAsync();
        var seriesId = await _service.EnsureFleetSeriesAsync(regatta.Id, fleet.Id, "scorer");

        var result = await _service.GetRegattaForSeriesAsync(seriesId);

        Assert.Equal(regatta.Id, result.Id);
        Assert.Equal(regatta.Season.UrlName, result.Season.UrlName);
        Assert.Null(await _service.GetRegattaForSeriesAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task UpdateAsync_WhenScoringSystemChanges_FleetWithItsOwnSystemKeepsIt()
    {
        var season = await _context.Seasons.FirstAsync(TestContext.Current.CancellationToken);
        var originalScoringSystemId = Guid.NewGuid();
        var fleetOwnSystemId = Guid.NewGuid();
        var newScoringSystemId = Guid.NewGuid();
        var ownSeries = new Series
        {
            Id = Guid.NewGuid(), ClubId = _clubId, Name = "Small Fleet", UrlName = "small-fleet",
            Season = season, ScoringSystemId = fleetOwnSystemId, RaceSeries = new List<SeriesRace>()
        };
        var followingSeries = new Series
        {
            Id = Guid.NewGuid(), ClubId = _clubId, Name = "Big Fleet", UrlName = "big-fleet",
            Season = season, ScoringSystemId = null, RaceSeries = new List<SeriesRace>()
        };
        var regatta = new Regatta
        {
            Id = Guid.NewGuid(), ClubId = _clubId, Name = "Own Systems Regatta", UrlName = "own-systems-regatta",
            Season = season, ScoringSystemId = originalScoringSystemId,
            RegattaSeries = new List<RegattaSeries> { new() { Series = ownSeries }, new() { Series = followingSeries } },
            RegattaFleet = new List<RegattaFleet>()
        };
        _context.Series.AddRange(ownSeries, followingSeries);
        _context.Regattas.Add(regatta);
        _context.SeriesRaces.AddRange(
            new SeriesRace { SeriesId = ownSeries.Id, RaceId = Guid.NewGuid() },
            new SeriesRace { SeriesId = followingSeries.Id, RaceId = Guid.NewGuid() });
        await _context.SaveChangesAsync();

        await _service.UpdateAsync(new SailScores.Core.Model.Regatta
        {
            Id = regatta.Id, ClubId = _clubId, Name = regatta.Name, UrlName = regatta.UrlName,
            Season = new SailScores.Core.Model.Season { Id = season.Id },
            ScoringSystemId = newScoringSystemId,
            Fleets = new List<SailScores.Core.Model.Fleet>()
        });

        Assert.Equal(fleetOwnSystemId,
            (await _context.Series.SingleAsync(s => s.Id == ownSeries.Id, TestContext.Current.CancellationToken)).ScoringSystemId);
        _mockSeriesService.Verify(s => s.UpdateSeriesResults(ownSeries.Id, It.IsAny<string>(), It.IsAny<bool>()), Times.Never);
        _mockSeriesService.Verify(s => s.UpdateSeriesResults(followingSeries.Id, string.Empty, true), Times.Once);
    }

    // A regatta's teams go with it; the races they sailed stay as ordinary races.
    [Fact]
    public async Task DeleteAsync_WithTeams_RemovesTeamsAndKeepsRaces()
    {
        var race = await _context.Races.FirstAsync(TestContext.Current.CancellationToken);
        var competitor = await _context.Competitors.FirstAsync(TestContext.Current.CancellationToken);
        var team = new Team { Id = Guid.NewGuid(), ClubId = _clubId, RegattaId = _regatta.Id, Name = "Red", Order = 1 };
        _context.Teams.Add(team);
        _context.TeamMembers.Add(new TeamMember { Id = Guid.NewGuid(), TeamId = team.Id, CompetitorId = competitor.Id });
        _context.RaceTeams.Add(new RaceTeam { Id = Guid.NewGuid(), RaceId = race.Id, TeamId = team.Id, Side = TeamSide.Port });
        await _context.SaveChangesAsync(TestContext.Current.CancellationToken);

        await _service.DeleteAsync(_regatta.Id);

        Assert.Empty(_context.Teams);
        Assert.Empty(_context.TeamMembers);
        Assert.Empty(_context.RaceTeams);
        Assert.Contains(_context.Races, r => r.Id == race.Id);
        Assert.Contains(_context.Competitors, c => c.Id == competitor.Id);
    }

    // Its series stay as ordinary series, without their stage settings.
    [Fact]
    public async Task DeleteAsync_TeamStage_SettingsRemoved()
    {
        var seriesId = _context.RegattaSeries.First(rs => rs.RegattaId == _regatta.Id).SeriesId;
        _context.TeamStages.Add(new TeamStage { SeriesId = seriesId, IsCompleted = true });
        await _context.SaveChangesAsync(TestContext.Current.CancellationToken);

        await _service.DeleteAsync(_regatta.Id);

        Assert.Empty(_context.TeamStages);
        Assert.Contains(_context.Series, s => s.Id == seriesId);
    }

    private void AddRace(Guid seriesId, DateTime date, RaceState state) =>
        _context.Races.Add(new Race
        {
            Id = Guid.NewGuid(),
            ClubId = _clubId,
            Date = date,
            State = state,
            SeriesRaces = [new SeriesRace { SeriesId = seriesId }]
        });

    [Fact]
    public async Task GetLastRaceDateAsync_LastNotScheduled_AbandonedCounts()
    {
        var regattaSeries = _context.RegattaSeries.First(rs => rs.RegattaId == _regatta.Id).SeriesId;
        var clubSeries = _context.Series.First(s => !_context.RegattaSeries.Any(rs => rs.SeriesId == s.Id)).Id;
        var start = new DateTime(2026, 9, 12);
        AddRace(regattaSeries, start, RaceState.Raced);
        // An abandoned race counts (the fleet was out); a scheduled one doesn't.
        AddRace(regattaSeries, start.AddDays(1), RaceState.Abandoned);
        AddRace(regattaSeries, start.AddDays(2), RaceState.Scheduled);
        AddRace(clubSeries, start.AddYears(5), RaceState.Raced);
        await _context.SaveChangesAsync(TestContext.Current.CancellationToken);

        Assert.Equal(start.AddDays(1), await _service.GetLastRaceDateAsync(_regatta.Id));
    }

    [Fact]
    public async Task GetLastRaceDateAsync_NoRaces_Null()
    {
        Assert.Null(await _service.GetLastRaceDateAsync(Guid.NewGuid()));
    }
}
