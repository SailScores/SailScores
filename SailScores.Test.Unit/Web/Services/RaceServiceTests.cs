using Microsoft.Extensions.Logging;
using Moq;
using SailScores.Api.Enumerations;
using SailScores.Core.Model;
using SailScores.Web.Models.SailScores;
using SailScores.Web.Services;
using SailScores.Web.Services.Interfaces;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace SailScores.Test.Unit.Web.Services;

public class RaceServiceTests
{
    private readonly Mock<SailScores.Core.Services.IClubService> _clubServiceMock;
    private readonly Mock<SailScores.Core.Services.IRaceService> _coreRaceServiceMock;
    private readonly Mock<SailScores.Core.Services.ISeriesService> _coreSeriesServiceMock;
    private readonly Mock<SailScores.Core.Services.IScoringService> _coreScoringServiceMock;
    private readonly Mock<SailScores.Core.Services.IRegattaService> _coreRegattaServiceMock;
    private readonly Mock<SailScores.Core.Services.ISeasonService> _coreSeasonServiceMock;
    private readonly Mock<SailScores.Core.Services.ICompetitorService> _coreCompetitorServiceMock;
    private readonly Mock<SailScores.Core.Services.IHandicapService> _coreHandicapServiceMock;
    private readonly Mock<IWeatherService> _weatherServiceMock;
    private readonly Mock<ISpeechService> _speechServiceMock;
    private readonly Mock<ILogger<RaceService>> _loggerMock;

    private readonly RaceService _service;

    public RaceServiceTests()
    {
        _clubServiceMock = new Mock<SailScores.Core.Services.IClubService>();
        _coreRaceServiceMock = new Mock<SailScores.Core.Services.IRaceService>();
        _coreSeriesServiceMock = new Mock<SailScores.Core.Services.ISeriesService>();
        _coreScoringServiceMock = new Mock<SailScores.Core.Services.IScoringService>();
        _coreRegattaServiceMock = new Mock<SailScores.Core.Services.IRegattaService>();
        _coreSeasonServiceMock = new Mock<SailScores.Core.Services.ISeasonService>();
        _coreCompetitorServiceMock = new Mock<SailScores.Core.Services.ICompetitorService>();
        _coreHandicapServiceMock = new Mock<SailScores.Core.Services.IHandicapService>();
        _weatherServiceMock = new Mock<IWeatherService>();
        _speechServiceMock = new Mock<ISpeechService>();
        _loggerMock = new Mock<ILogger<RaceService>>();

        _service = new RaceService(
            _clubServiceMock.Object,
            _coreRaceServiceMock.Object,
            _coreSeriesServiceMock.Object,
            _coreScoringServiceMock.Object,
            _coreRegattaServiceMock.Object,
            _coreSeasonServiceMock.Object,
            _coreCompetitorServiceMock.Object,
            _coreHandicapServiceMock.Object,
            _weatherServiceMock.Object,
            _speechServiceMock.Object,
            _loggerMock.Object);
    }

    [Theory]
    [InlineData("summer-2026")]
    [InlineData("Summer 2026")]
    public async Task GetAllRaceSummariesAsync_SeasonUrlNameOrName_UsesSeason(string seasonName)
    {
        var season = SetupRaceSummaries(new List<RaceSummary>());

        var result = await _service.GetAllRaceSummariesAsync("TEST", seasonName, null, null, true, true);

        Assert.Same(season, result.CurrentSeason);
        _coreRaceServiceMock.Verify(r => r.GetRaceSummariesAsync(
            It.IsAny<Guid>(), season.Start, season.End, true, true, null));
    }

    // Heats go by RaceSet number, then lowest heat first (HMS 1.2), not by their Order: here
    // Race 3 was divided before Race 2's heat B was added, so the Orders are out of step.
    [Fact]
    public void InListOrder_Heats_ByRaceSetThenSailingOrder()
    {
        var day = new DateTime(2026, 11, 21);
        RaceSummary Heat(string name, int raceSet, int rank, int order) => new()
        {
            Name = name, Date = day, FleetName = "MC", RaceSetNumber = raceSet, StartRank = rank, Order = order
        };
        var races = new List<RaceSummary>
        {
            Heat("3A", 3, 1, 4),
            Heat("2A", 2, 1, 2),
            Heat("3B", 3, 2, 3),
            Heat("2B", 2, 2, 5),
            new() { Name = "practice", Date = day, FleetName = "MC", Order = 1 },
            new() { Name = "next day", Date = day.AddDays(1), FleetName = "MC", Order = 1 }
        };

        var ordered = RaceService.InListOrder(races);

        Assert.Equal(new[] { "practice", "2B", "2A", "3B", "3A", "next day" }, ordered.Select(r => r.Name));
    }

    [Fact]
    public async Task GetAllRaceSummariesAsync_MonthAndFleet_NarrowsRaceQuery()
    {
        var season = SetupRaceSummaries(new List<RaceSummary>());
        var fleetId = Guid.NewGuid();
        var june = new DateTime(2026, 6, 1);
        _coreRaceServiceMock
            .Setup(r => r.GetRaceFacetsAsync(It.IsAny<Guid>(), season.Start, season.End, true, true))
            .ReturnsAsync(new List<RaceFacet>
            {
                new() { Year = 2026, Month = 6, FleetId = fleetId, FleetShortName = "lasers", Count = 1 }
            });
        _coreRaceServiceMock
            .Setup(r => r.GetRaceSummariesAsync(
                It.IsAny<Guid>(), june, june.AddMonths(1).AddTicks(-1), true, true, fleetId))
            .ReturnsAsync(new List<RaceSummary> { MakeSummary(new List<RaceSummaryScore>()) });

        var result = await _service.GetAllRaceSummariesAsync(
            "TEST", "summer-2026", "2026-06", "lasers", true, true);

        Assert.Single(result.Races);
        Assert.Equal(fleetId, result.Filters.FleetId);
    }

    [Fact]
    public async Task GetAllRaceSummariesAsync_InvalidFilter_ReturnsNull()
    {
        SetupRaceSummaries(new List<RaceSummary>());

        var result = await _service.GetAllRaceSummariesAsync(
            "TEST", "summer-2026", "1999-01", null, true, true);

        Assert.Null(result);
    }

    [Fact]
    public async Task GetAllRaceSummariesAsync_UnknownSeason_ReturnsNull()
    {
        SetupRaceSummaries(new List<RaceSummary>());

        var result = await _service.GetAllRaceSummariesAsync("TEST", "other", null, null, true, true);

        Assert.Null(result);
    }

    [Fact]
    public async Task GetAllRaceSummariesAsync_MixedScoreCodes_CountsBoatsThatCameToStart()
    {
        SetupRaceSummaries(new List<RaceSummary>
        {
            MakeSummary(new List<RaceSummaryScore>
            {
                new() { Place = 1 },
                new() { Code = "DNF" },
                new() { Code = "DNC" },
                new() { Place = 0 }
            })
        });

        var result = await _service.GetAllRaceSummariesAsync("TEST", "summer-2026", null, null, true, true);

        Assert.Equal(2, Assert.Single(result.Races).CompetitorCount);
    }

    [Fact]
    public async Task GetAllRaceSummariesAsync_RacesOnDifferentDays_ListsOldestFirst()
    {
        var newer = MakeSummary(new List<RaceSummaryScore>());
        newer.Date = new DateTime(2026, 7, 1);
        var older = MakeSummary(new List<RaceSummaryScore>());
        older.Date = new DateTime(2026, 6, 1);
        SetupRaceSummaries(new List<RaceSummary> { newer, older });

        var result = await _service.GetAllRaceSummariesAsync("TEST", "summer-2026", null, null, true, true);

        Assert.Equal(new[] { older.Id, newer.Id }, result.Races.Select(r => r.Id));
    }

    [Fact]
    public async Task GetAllRaceSummariesAsync_RaceInExcludedSeries_MarksRaceExcluded()
    {
        var excluded = MakeSummary(new List<RaceSummaryScore>());
        var included = MakeSummary(new List<RaceSummaryScore>());
        SetupRaceSummaries(new List<RaceSummary> { excluded, included }, excluded.Id);

        var result = await _service.GetAllRaceSummariesAsync("TEST", "summer-2026", null, null, true, true);

        Assert.True(result.Races.Single(r => r.Id == excluded.Id).ExcludeFromCompStats);
        Assert.False(result.Races.Single(r => r.Id == included.Id).ExcludeFromCompStats);
    }

    [Fact]
    public async Task GetAllRaceSummariesAsync_RaceWithSeries_CarriesSeriesAndSeason()
    {
        var race = MakeSummary(new List<RaceSummaryScore>());
        race.Series.Add(new RaceSummarySeries { UrlName = "tuesdays", Name = "Tuesdays" });
        var season = SetupRaceSummaries(new List<RaceSummary> { race });

        var result = await _service.GetAllRaceSummariesAsync("TEST", "summer-2026", null, null, true, true);

        var summary = Assert.Single(result.Races);
        Assert.Same(season, summary.Season);
        var series = Assert.Single(summary.SeriesUrlAndNames);
        Assert.Equal("tuesdays", series.Key);
        Assert.Equal("Tuesdays", series.Value);
    }

    private static RaceSummary MakeSummary(IList<RaceSummaryScore> scores)
    {
        return new RaceSummary
        {
            Id = Guid.NewGuid(),
            Date = new DateTime(2026, 7, 1),
            Scores = scores,
            Series = new List<RaceSummarySeries>()
        };
    }

    private Season SetupRaceSummaries(IList<RaceSummary> races, params Guid[] excludedRaces)
    {
        var clubId = Guid.NewGuid();
        var season = new Season
        {
            Id = Guid.NewGuid(),
            Name = "Summer 2026",
            UrlName = "summer-2026",
            Start = new DateTime(2026, 5, 1),
            End = new DateTime(2026, 9, 30)
        };
        IEnumerable<ScoreCode> scoreCodes = new List<ScoreCode>
        {
            new() { Name = "DNF", CameToStart = true },
            new() { Name = "DNC", CameToStart = false }
        };

        _clubServiceMock.Setup(c => c.GetMinimalClub("TEST"))
            .ReturnsAsync(new Club { Id = clubId });
        _coreSeasonServiceMock.Setup(s => s.GetSeasons(clubId))
            .ReturnsAsync(new List<Season> { season });
        _coreScoringServiceMock.Setup(s => s.GetScoreCodesAsync(clubId))
            .ReturnsAsync(scoreCodes);
        _coreRaceServiceMock.Setup(r => r.GetStatsExcludedRaces(clubId, season.Id))
            .ReturnsAsync(excludedRaces.ToList());
        _coreRaceServiceMock.Setup(r => r.GetRaceFacetsAsync(clubId, season.Start, season.End, true, true))
            .ReturnsAsync(new List<RaceFacet>());
        _coreRaceServiceMock.Setup(r => r.GetRaceSummariesAsync(
                clubId, season.Start, season.End, true, true, null))
            .ReturnsAsync(races);

        return season;
    }

    [Fact]
    public async Task GetSingleRaceDetailsAsync_TrackTimesAndOneSystem_ShowsCorrectedTime()
    {
        var clubId = Guid.NewGuid();
        var competitorId = Guid.NewGuid();
        var handicapSystemId = Guid.NewGuid();

        var race = new Race
        {
            Id = Guid.NewGuid(),
            ClubId = clubId,
            Date = DateTime.Today,
            TrackTimes = true,
            CourseDistance = 1.0m,
            Series = new List<Series>
            {
                new()
                {
                    Id = Guid.NewGuid(),
                    ClubId = clubId,
                    HandicapSystemId = handicapSystemId
                }
            },
            Scores = new List<Score>
            {
                new()
                {
                    Id = Guid.NewGuid(),
                    CompetitorId = competitorId,
                    ElapsedTime = TimeSpan.FromMinutes(60)
                }
            }
        };

        _coreRaceServiceMock.Setup(s => s.GetRaceAsync(race.Id)).ReturnsAsync(race);
        _coreRaceServiceMock.Setup(s => s.GetRaceHandicapSystemsAsync(race.Id)).ReturnsAsync(new List<HandicapSystem>
        {
            new() { Id = handicapSystemId, SystemType = HandicapSystemType.Portsmouth }
        });
        _coreScoringServiceMock.Setup(s => s.GetScoreCodesAsync(clubId)).ReturnsAsync(new List<ScoreCode>());
        _coreHandicapServiceMock
            .Setup(s => s.BuildHandicapLookupAsync(
                handicapSystemId,
                It.IsAny<IReadOnlyCollection<Guid>>(),
                It.IsAny<IReadOnlyCollection<DateTime>>()))
            .ReturnsAsync(new Dictionary<(Guid competitorId, DateTime raceDate), decimal>
            {
                [(competitorId, race.Date.Value.Date)] = 1000m
            });
        _weatherServiceMock
            .Setup(s => s.ConvertToLocalizedWeather(It.IsAny<Weather>(), clubId))
            .ReturnsAsync((SailScores.Web.Models.SailScores.WeatherViewModel)null);
        _coreRegattaServiceMock
            .Setup(s => s.GetRegattaForRace(race.Id))
            .ReturnsAsync((Regatta)null);

        var result = await _service.GetSingleRaceDetailsAsync("TEST", race.Id);

        Assert.True(result.ShowCorrectedTime);
        Assert.Null(result.CorrectedTimeNote);
        Assert.True(result.Scores[0].CorrectedTime.HasValue);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(480.0)]
    public async Task GetSingleRaceDetailsAsync_PhrfToT_UsesSystemAAndRaceOrSystemB(double? raceB)
    {
        // System A 650, B 550; the race may set its own B.
        var clubId = Guid.NewGuid();
        var competitorId = Guid.NewGuid();
        var handicapSystemId = Guid.NewGuid();

        var race = new Race
        {
            Id = Guid.NewGuid(),
            ClubId = clubId,
            Date = DateTime.Today,
            TrackTimes = true,
            PhrfTotB = (decimal?)raceB,
            Series = new List<Series>(),
            Scores = new List<Score>
            {
                new()
                {
                    Id = Guid.NewGuid(),
                    CompetitorId = competitorId,
                    ElapsedTime = TimeSpan.FromSeconds(3600)
                }
            }
        };

        _coreRaceServiceMock.Setup(s => s.GetRaceAsync(race.Id)).ReturnsAsync(race);
        _coreRaceServiceMock.Setup(s => s.GetRaceHandicapSystemsAsync(race.Id)).ReturnsAsync(new List<HandicapSystem>
        {
            new() { Id = handicapSystemId, SystemType = HandicapSystemType.PhrfToT, PhrfTotA = 650m, PhrfTotB = 550m }
        });
        _coreScoringServiceMock.Setup(s => s.GetScoreCodesAsync(clubId)).ReturnsAsync(new List<ScoreCode>());
        _coreHandicapServiceMock
            .Setup(s => s.BuildHandicapLookupAsync(
                handicapSystemId,
                It.IsAny<IReadOnlyCollection<Guid>>(),
                It.IsAny<IReadOnlyCollection<DateTime>>()))
            .ReturnsAsync(new Dictionary<(Guid competitorId, DateTime raceDate), decimal>
            {
                [(competitorId, race.Date.Value.Date)] = 90m
            });
        _weatherServiceMock
            .Setup(s => s.ConvertToLocalizedWeather(It.IsAny<Weather>(), clubId))
            .ReturnsAsync((SailScores.Web.Models.SailScores.WeatherViewModel)null);
        _coreRegattaServiceMock
            .Setup(s => s.GetRegattaForRace(race.Id))
            .ReturnsAsync((Regatta)null);

        var result = await _service.GetSingleRaceDetailsAsync("TEST", race.Id);

        var expectedB = raceB ?? 550.0;
        Assert.Equal(3600.0 * 650.0 / (expectedB + 90.0),
            result.Scores[0].CorrectedTime!.Value.TotalSeconds, precision: 3);
        Assert.Equal((decimal)expectedB, result.ShownPhrfTotB);
    }

    [Fact]
    public async Task GetSingleRaceDetailsAsync_TrackTimesAndMultipleSystems_ShowsNoteOnly()
    {
        var clubId = Guid.NewGuid();

        var race = new Race
        {
            Id = Guid.NewGuid(),
            ClubId = clubId,
            Date = DateTime.Today,
            TrackTimes = true,
            Scores = new List<Score>()
        };

        _coreRaceServiceMock.Setup(s => s.GetRaceAsync(race.Id)).ReturnsAsync(race);
        _coreRaceServiceMock.Setup(s => s.GetRaceHandicapSystemsAsync(race.Id)).ReturnsAsync(new List<HandicapSystem>
        {
            new() { Id = Guid.NewGuid(), SystemType = HandicapSystemType.PhrfToD },
            new() { Id = Guid.NewGuid(), SystemType = HandicapSystemType.Portsmouth }
        });
        _coreScoringServiceMock.Setup(s => s.GetScoreCodesAsync(clubId)).ReturnsAsync(new List<ScoreCode>());
        _weatherServiceMock
            .Setup(s => s.ConvertToLocalizedWeather(It.IsAny<Weather>(), clubId))
            .ReturnsAsync((SailScores.Web.Models.SailScores.WeatherViewModel)null);
        _coreRegattaServiceMock
            .Setup(s => s.GetRegattaForRace(race.Id))
            .ReturnsAsync((Regatta)null);

        var result = await _service.GetSingleRaceDetailsAsync("TEST", race.Id);

        Assert.False(result.ShowCorrectedTime);
        Assert.False(string.IsNullOrWhiteSpace(result.CorrectedTimeNote));
    }

    [Fact]
    public async Task AddOptionsToRace_RaceUsesInactiveFleet_IncludesThatFleetInOptions()
    {
        var clubId = Guid.NewGuid();
        var activeFleet = new Fleet { Id = Guid.NewGuid(), ShortName = "Active", IsActive = true };
        var selectedInactiveFleet = new Fleet { Id = Guid.NewGuid(), ShortName = "Selected Inactive", IsActive = false };
        var otherInactiveFleet = new Fleet { Id = Guid.NewGuid(), ShortName = "Other Inactive", IsActive = false };

        _clubServiceMock.Setup(s => s.GetMinimalClub(clubId)).ReturnsAsync(new Club { Id = clubId });
        _clubServiceMock.Setup(s => s.GetAllFleets(clubId)).ReturnsAsync(new List<Fleet>
        {
            activeFleet, selectedInactiveFleet, otherInactiveFleet
        });
        _clubServiceMock.Setup(s => s.GetAllBoatClasses(clubId)).ReturnsAsync(new List<BoatClass>());
        _coreSeriesServiceMock
            .Setup(s => s.GetAllSeriesAsync(clubId, It.IsAny<DateTime>(), true, false))
            .ReturnsAsync(new List<Series>());
        _coreScoringServiceMock.Setup(s => s.GetScoreCodesAsync(clubId)).ReturnsAsync(new List<ScoreCode>());
        _weatherServiceMock.Setup(s => s.GetWeatherIconOptions()).Returns(new List<KeyValuePair<string, string>>());

        var raceWithOptions = new RaceWithOptionsViewModel
        {
            ClubId = clubId,
            FleetId = selectedInactiveFleet.Id
        };

        await _service.AddOptionsToRace(raceWithOptions);

        Assert.Contains(raceWithOptions.FleetOptions, f => f.Id == selectedInactiveFleet.Id);
        Assert.Contains(raceWithOptions.FleetOptions, f => f.Id == activeFleet.Id);
        Assert.DoesNotContain(raceWithOptions.FleetOptions, f => f.Id == otherInactiveFleet.Id);
    }

    [Fact]
    public async Task AddOptionsToRace_IncludeInactiveTrue_IncludesAllInactiveFleets()
    {
        var clubId = Guid.NewGuid();
        var activeFleet = new Fleet { Id = Guid.NewGuid(), ShortName = "Active", IsActive = true };
        var inactiveFleet = new Fleet { Id = Guid.NewGuid(), ShortName = "Inactive", IsActive = false };
        var anotherInactiveFleet = new Fleet { Id = Guid.NewGuid(), ShortName = "Another Inactive", IsActive = false };

        _clubServiceMock.Setup(s => s.GetMinimalClub(clubId)).ReturnsAsync(new Club { Id = clubId });
        _clubServiceMock.Setup(s => s.GetAllFleets(clubId)).ReturnsAsync(new List<Fleet>
        {
            activeFleet, inactiveFleet, anotherInactiveFleet
        });
        _clubServiceMock.Setup(s => s.GetAllBoatClasses(clubId)).ReturnsAsync(new List<BoatClass>());
        _coreSeriesServiceMock
            .Setup(s => s.GetAllSeriesAsync(clubId, It.IsAny<DateTime>(), true, false))
            .ReturnsAsync(new List<Series>());
        _coreScoringServiceMock.Setup(s => s.GetScoreCodesAsync(clubId)).ReturnsAsync(new List<ScoreCode>());
        _weatherServiceMock.Setup(s => s.GetWeatherIconOptions()).Returns(new List<KeyValuePair<string, string>>());

        var raceWithOptions = new RaceWithOptionsViewModel
        {
            ClubId = clubId,
            FleetId = inactiveFleet.Id
        };

        await _service.AddOptionsToRace(raceWithOptions, includeInactive: true);

        Assert.Contains(raceWithOptions.FleetOptions, f => f.Id == activeFleet.Id);
        Assert.Contains(raceWithOptions.FleetOptions, f => f.Id == inactiveFleet.Id);
        Assert.Contains(raceWithOptions.FleetOptions, f => f.Id == anotherInactiveFleet.Id);
    }

    [Fact]
    public async Task GetBlankRaceWithOptions_DateRestrictedSeriesWithRaces_DefaultsToLastRaceDate()
    {
        var lastRaceDate = DateTime.Today.AddDays(-3);
        var series = MakeDateRestrictedSeries(
            DateTime.Today.AddDays(-10),
            DateTime.Today.AddDays(10),
            DateTime.Today.AddDays(-5),
            lastRaceDate);

        var result = await GetBlankSeriesRace(series);

        Assert.Equal(lastRaceDate, result.Date);
        Assert.False(result.NeedsLocalDate);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(-1)]
    public async Task GetBlankRaceWithOptions_DateRestrictedSeriesIncludesToday_UsesClubDefault(
        int? defaultRaceDateOffset)
    {
        var series = MakeDateRestrictedSeries(
            DateTime.Today.AddDays(-10),
            DateTime.Today.AddDays(10));

        var result = await GetBlankSeriesRace(series, defaultRaceDateOffset);

        Assert.Equal(
            defaultRaceDateOffset.HasValue ? DateTime.Today.AddDays(defaultRaceDateOffset.Value) : null,
            result.Date);
        Assert.Equal(defaultRaceDateOffset, result.DefaultRaceDateOffset);
        Assert.True(result.NeedsLocalDate);
    }

    [Fact]
    public async Task GetBlankRaceWithOptions_DateRestrictedSeriesInFuture_DefaultsToSeriesStart()
    {
        var start = DateTime.Today.AddDays(5);
        var series = MakeDateRestrictedSeries(start, DateTime.Today.AddDays(10));

        var result = await GetBlankSeriesRace(series);

        Assert.Equal(start, result.Date);
    }

    [Fact]
    public async Task GetBlankRaceWithOptions_DateRestrictedSeriesInPast_DefaultsToSeriesEnd()
    {
        var end = DateTime.Today.AddDays(-5);
        var series = MakeDateRestrictedSeries(DateTime.Today.AddDays(-10), end);

        var result = await GetBlankSeriesRace(series);

        Assert.Equal(end, result.Date);
    }

    [Fact]
    public async Task GetNextRaceWithOptions_RaceFromAnotherClub_ReturnsNull()
    {
        var club = SetupClubForNextRace();
        var otherClubRace = MakePreviousRace(Guid.NewGuid());
        _coreRaceServiceMock.Setup(s => s.GetRaceAsync(otherClubRace.Id)).ReturnsAsync(otherClubRace);

        var result = await _service.GetNextRaceWithOptions("TEST", otherClubRace.Id);

        Assert.Null(result);
        _coreRegattaServiceMock.Verify(s => s.GetRegattaForRace(It.IsAny<Guid>()), Times.Never);
    }

    [Fact]
    public async Task GetNextRaceWithOptions_UnknownRace_ReturnsNull()
    {
        SetupClubForNextRace();
        var raceId = Guid.NewGuid();
        _coreRaceServiceMock.Setup(s => s.GetRaceAsync(raceId)).ReturnsAsync((Race)null);

        var result = await _service.GetNextRaceWithOptions("TEST", raceId);

        Assert.Null(result);
    }

    [Fact]
    public async Task GetNextRaceWithOptions_BackfilledRace_CarriesDateFleetAndSeries()
    {
        var club = SetupClubForNextRace();
        var fleet = new Fleet { Id = Guid.NewGuid(), Name = "Lasers" };
        var series = new Series { Id = Guid.NewGuid(), Name = "Summer" };
        var otherSeries = new Series { Id = Guid.NewGuid(), Name = "Fall" };
        var raceDate = DateTime.Today.AddDays(-30);
        _clubServiceMock.Setup(s => s.GetActiveFleets(club.Id, false)).ReturnsAsync(new List<Fleet> { fleet });
        _coreSeriesServiceMock
            .Setup(s => s.GetAllSeriesAsync(club.Id, raceDate, false, false))
            .ReturnsAsync(new List<Series> { series, otherSeries });
        var previous = MakePreviousRace(club.Id, raceDate, fleet, series);
        previous.TrackTimes = true;
        SetupPreviousRace(previous);

        var result = await _service.GetNextRaceWithOptions("TEST", previous.Id);

        Assert.Equal(raceDate, result.Date);
        Assert.False(result.NeedsLocalDate);
        Assert.Equal(fleet.Id, result.FleetId);
        Assert.Equal(new[] { series.Id }, result.SeriesIds);
        Assert.Contains(result.SeriesOptions, s => s.Id == series.Id);
        Assert.True(result.TrackTimes);
        Assert.Equal(previous.Id, result.PreviousRaceId);
        Assert.Equal(fleet.Id, result.PreviousRaceFleetId);
    }

    [Fact]
    public async Task GetNextRaceWithOptions_SeriesNotAvailableForDate_DropsSeries()
    {
        var club = SetupClubForNextRace();
        var previous = MakePreviousRace(
            club.Id,
            DateTime.Today.AddDays(-30),
            null,
            new Series { Id = Guid.NewGuid() });
        SetupPreviousRace(previous);

        var result = await _service.GetNextRaceWithOptions("TEST", previous.Id);

        Assert.Empty(result.SeriesIds);
    }

    [Fact]
    public async Task GetNextRaceWithOptions_RaceWithDetails_DoesNotCarryRaceSpecificFields()
    {
        var club = SetupClubForNextRace();
        var previous = MakePreviousRace(club.Id);
        previous.Name = "Race one";
        previous.Description = "Comments";
        previous.TrackingUrl = "https://example.com";
        previous.Order = 3;
        previous.StartTime = DateTime.Today.AddHours(13);
        previous.CourseDistance = 4.5m;
        previous.PhrfTotB = 550m;
        previous.Scores = new List<Score> { new() { CompetitorId = Guid.NewGuid(), Place = 1 } };
        SetupPreviousRace(previous);

        var result = await _service.GetNextRaceWithOptions("TEST", previous.Id);

        Assert.Null(result.Name);
        Assert.Null(result.Description);
        Assert.Null(result.TrackingUrl);
        Assert.Equal(0, result.Order);
        Assert.Null(result.InitialOrder);
        Assert.Null(result.StartTime);
        Assert.Null(result.CourseDistance);
        Assert.Null(result.PhrfTotB);
        Assert.Null(result.Scores);
    }

    [Theory]
    [InlineData(RaceState.Raced, RaceState.Raced)]
    [InlineData(RaceState.Scheduled, RaceState.Scheduled)]
    [InlineData(RaceState.Preliminary, RaceState.Preliminary)]
    [InlineData(RaceState.Abandoned, null)]
    public async Task GetNextRaceWithOptions_RaceState_CarriesAllButAbandoned(
        RaceState previousState,
        RaceState? expectedState)
    {
        var club = SetupClubForNextRace();
        var previous = MakePreviousRace(club.Id);
        previous.State = previousState;
        SetupPreviousRace(previous);

        var result = await _service.GetNextRaceWithOptions("TEST", previous.Id);

        Assert.Equal(expectedState, result.State);
    }

    [Fact]
    public async Task GetNextRaceWithOptions_SavedWeather_CarriesWeather()
    {
        var club = SetupClubForNextRace();
        var previous = MakePreviousRace(club.Id, DateTime.Today);
        SetupPreviousRace(previous);
        SetupWeather(
            club,
            previous,
            saved: new WeatherViewModel { WindSpeed = "12" },
            current: new WeatherViewModel { WindSpeed = "20" });

        var result = await _service.GetNextRaceWithOptions("TEST", previous.Id);

        Assert.Equal("12", result.Weather.WindSpeed);
    }

    [Fact]
    public async Task GetNextRaceWithOptions_BlankWeatherToday_KeepsCurrentWeather()
    {
        var club = SetupClubForNextRace();
        var previous = MakePreviousRace(club.Id, DateTime.Today);
        SetupPreviousRace(previous);
        SetupWeather(
            club,
            previous,
            saved: new WeatherViewModel { WindSpeedUnits = "knots" },
            current: new WeatherViewModel { WindSpeed = "20" });

        var result = await _service.GetNextRaceWithOptions("TEST", previous.Id);

        Assert.Equal("20", result.Weather.WindSpeed);
    }

    [Fact]
    public async Task GetNextRaceWithOptions_BlankWeatherOnPastDate_DoesNotUseCurrentWeather()
    {
        var club = SetupClubForNextRace();
        var previous = MakePreviousRace(club.Id, DateTime.Today.AddDays(-7));
        SetupPreviousRace(previous);
        SetupWeather(
            club,
            previous,
            saved: new WeatherViewModel { WindSpeedUnits = "knots" },
            current: new WeatherViewModel { WindSpeed = "20" });

        var result = await _service.GetNextRaceWithOptions("TEST", previous.Id);

        Assert.Null(result.Weather.WindSpeed);
        Assert.Equal("knots", result.Weather.WindSpeedUnits);
    }

    [Fact]
    public async Task GetNextRaceWithOptions_RegattaRace_CarriesRegattaAndFleet()
    {
        var club = SetupClubForNextRace();
        var fleet = new Fleet { Id = Guid.NewGuid(), Name = "Lasers" };
        var regatta = new Regatta
        {
            Id = Guid.NewGuid(),
            StartDate = DateTime.Today.AddDays(-2),
            Fleets = new List<Fleet> { fleet }
        };
        var raceDate = DateTime.Today.AddDays(-1);
        var previous = MakePreviousRace(club.Id, raceDate, fleet);
        _coreRaceServiceMock.Setup(s => s.GetRaceAsync(previous.Id)).ReturnsAsync(previous);
        _coreRegattaServiceMock.Setup(s => s.GetRegattaForRace(previous.Id)).ReturnsAsync(regatta);
        _coreRegattaServiceMock.Setup(s => s.GetRegattaAsync(regatta.Id)).ReturnsAsync(regatta);
        _clubServiceMock.Setup(s => s.GetActiveFleets(club.Id, true)).ReturnsAsync(new List<Fleet>());

        var result = await _service.GetNextRaceWithOptions("TEST", previous.Id);

        Assert.Equal(regatta.Id, result.RegattaId);
        Assert.Equal(fleet.Id, result.FleetId);
        Assert.Equal(raceDate, result.Date);
        Assert.False(result.NeedsLocalDate);
    }

    [Fact]
    public async Task GetBlankRaceWithOptions_ClubRace_ListsDatedRegattas()
    {
        var club = SetupClubForNextRace();
        var start = new DateTime(2026, 7, 10, 9, 0, 0);
        var multiDay = new Regatta
        {
            Id = Guid.NewGuid(), Name = "Open", StartDate = start, EndDate = start.AddDays(2)
        };
        var oneDay = new Regatta { Id = Guid.NewGuid(), Name = "Sprint", StartDate = start };
        var undated = new Regatta { Id = Guid.NewGuid(), Name = "Someday" };
        _coreRegattaServiceMock
            .Setup(s => s.GetAllRegattasAsync(club.Id))
            .ReturnsAsync(new List<Regatta> { multiDay, oneDay, undated });

        var result = await _service.GetBlankRaceWithOptions("TEST", null, null);

        Assert.Equal(2, result.RegattaDateOptions.Count);
        var open = result.RegattaDateOptions.Single(r => r.Id == multiDay.Id);
        Assert.Equal(start.Date, open.StartDate);
        Assert.Equal(start.Date.AddDays(2), open.EndDate);
        var sprint = result.RegattaDateOptions.Single(r => r.Id == oneDay.Id);
        Assert.Equal(start.Date, sprint.EndDate);
    }

    [Fact]
    public async Task GetBlankRaceWithOptions_ClubHasPhrfTotSystem_ShowsBWithItsDefault()
    {
        var club = SetupClubForNextRace();
        club.EnableHandicapScoring = true;
        _coreHandicapServiceMock.Setup(s => s.GetHandicapSystemsAsync(club.Id)).ReturnsAsync(new List<HandicapSystem>
        {
            new() { Id = Guid.NewGuid(), SystemType = HandicapSystemType.PhrfToT, PhrfTotB = 550m },
            new() { Id = Guid.NewGuid(), SystemType = HandicapSystemType.Portsmouth }
        });

        var result = await _service.GetBlankRaceWithOptions("TEST", null, null);

        Assert.True(result.ShowPhrfTotB);
        Assert.Equal(550m, result.DefaultPhrfTotB);
    }

    [Theory]
    [InlineData(true, HandicapSystemType.Portsmouth)]
    [InlineData(false, HandicapSystemType.PhrfToT)]
    public async Task GetBlankRaceWithOptions_NoPhrfTotSystemOrHandicapOff_HidesB(
        bool enableHandicapScoring, HandicapSystemType systemType)
    {
        var club = SetupClubForNextRace();
        club.EnableHandicapScoring = enableHandicapScoring;
        _coreHandicapServiceMock.Setup(s => s.GetHandicapSystemsAsync(club.Id)).ReturnsAsync(new List<HandicapSystem>
        {
            new() { Id = Guid.NewGuid(), SystemType = systemType }
        });

        var result = await _service.GetBlankRaceWithOptions("TEST", null, null);

        Assert.False(result.ShowPhrfTotB);
        Assert.Null(result.DefaultPhrfTotB);
    }

    [Fact]
    public async Task GetBlankRaceWithOptions_RegattaRace_SkipsRegattaDates()
    {
        var club = SetupClubForNextRace();
        var regatta = new Regatta
        {
            Id = Guid.NewGuid(), StartDate = DateTime.Today, Fleets = new List<Fleet>()
        };
        _coreRegattaServiceMock.Setup(s => s.GetRegattaAsync(regatta.Id)).ReturnsAsync(regatta);

        var result = await _service.GetBlankRaceWithOptions("TEST", regatta.Id, null);

        Assert.Null(result.RegattaDateOptions);
        _coreRegattaServiceMock.Verify(s => s.GetAllRegattasAsync(It.IsAny<Guid>()), Times.Never);
    }

    [Fact]
    public async Task FixupRaceWithOptions_PostedScores_RestoresCompetitorsAndCodePoints()
    {
        var club = SetupClubForNextRace();
        var competitor = new Competitor { Id = Guid.NewGuid(), ClubId = club.Id, SailNumber = "101" };
        var fleetId = Guid.NewGuid();
        _coreCompetitorServiceMock
            .Setup(s => s.GetCompetitorsAsync(club.Id, null, true))
            .ReturnsAsync(new List<Competitor> { competitor });
        var race = new RaceWithOptionsViewModel
        {
            FleetId = fleetId,
            Scores = new List<ScoreViewModel>
            {
                new() { CompetitorId = competitor.Id, Code = "RDG", CodePointsString = "2.5" }
            }
        };

        var result = await _service.FixupRaceWithOptions("TEST", race);

        var score = Assert.Single(result.Scores);
        Assert.Same(competitor, score.Competitor);
        Assert.Equal(2.5m, score.CodePoints);
        Assert.Equal(club.Id, result.ClubId);
    }

    [Fact]
    public async Task FixupRaceWithOptions_ScoreForCompetitorOutsideClub_DropsScore()
    {
        var club = SetupClubForNextRace();
        _coreCompetitorServiceMock
            .Setup(s => s.GetCompetitorsAsync(club.Id, null, true))
            .ReturnsAsync(new List<Competitor>());
        var race = new RaceWithOptionsViewModel
        {
            Scores = new List<ScoreViewModel> { new() { CompetitorId = Guid.NewGuid() } }
        };

        var result = await _service.FixupRaceWithOptions("TEST", race);

        Assert.Empty(result.Scores);
    }

    [Fact]
    public async Task FixupRaceWithOptions_SeveralSeriesOnPastDate_ListsAllOfThem()
    {
        var club = SetupClubForNextRace();
        var raceDate = DateTime.Today.AddDays(-30);
        var first = new Series
        {
            Id = Guid.NewGuid(),
            Season = new Season { Start = DateTime.Today.AddYears(-1), End = DateTime.Today.AddYears(1) },
            Races = new List<Race>()
        };
        var second = new Series { Id = Guid.NewGuid() };
        _coreSeriesServiceMock.Setup(s => s.GetOneSeriesAsync(first.Id)).ReturnsAsync(first);
        _coreSeriesServiceMock
            .Setup(s => s.GetAllSeriesAsync(club.Id, raceDate, false, false))
            .ReturnsAsync(new List<Series> { first, second });
        var race = new RaceWithOptionsViewModel
        {
            Date = raceDate,
            SeriesIds = new List<Guid> { first.Id, second.Id }
        };

        var result = await _service.FixupRaceWithOptions("TEST", race);

        Assert.Contains(result.SeriesOptions, s => s.Id == first.Id);
        Assert.Contains(result.SeriesOptions, s => s.Id == second.Id);
    }

    [Fact]
    public async Task FixupRaceWithOptions_EmptySeriesList_DoesNotLookUpASeries()
    {
        SetupClubForNextRace();
        var race = new RaceWithOptionsViewModel { SeriesIds = new List<Guid>() };

        await _service.FixupRaceWithOptions("TEST", race);

        _coreSeriesServiceMock.Verify(s => s.GetOneSeriesAsync(It.IsAny<Guid>()), Times.Never);
    }

    [Fact]
    public async Task FixupRaceWithOptions_PreviousRace_ReloadsCompetitorsFromServer()
    {
        var club = SetupClubForNextRace();
        var competitorId = Guid.NewGuid();
        var fleet = new Fleet { Id = Guid.NewGuid(), Name = "Lasers" };
        var previous = MakePreviousRace(club.Id, fleet: fleet);
        previous.Scores = new List<Score>
        {
            new() { CompetitorId = competitorId, Place = 1 }
        };
        SetupPreviousRace(previous);
        var race = new RaceWithOptionsViewModel
        {
            PreviousRaceId = previous.Id,
            PreviousRaceFleetId = Guid.NewGuid()
        };

        var result = await _service.FixupRaceWithOptions("TEST", race);

        Assert.Equal(previous.Id, result.PreviousRaceId);
        Assert.Equal(fleet.Id, result.PreviousRaceFleetId);
    }

    [Fact]
    public async Task FixupRaceWithOptions_PreviousRaceFromAnotherClub_ClearsIt()
    {
        SetupClubForNextRace();
        var otherClubRace = MakePreviousRace(Guid.NewGuid(), fleet: new Fleet { Id = Guid.NewGuid() });
        otherClubRace.Scores = new List<Score> { new() { CompetitorId = Guid.NewGuid() } };
        SetupPreviousRace(otherClubRace);
        var race = new RaceWithOptionsViewModel { PreviousRaceId = otherClubRace.Id };

        var result = await _service.FixupRaceWithOptions("TEST", race);

        Assert.Null(result.PreviousRaceId);
        Assert.Null(result.PreviousRaceFleetId);
    }

    [Fact]
    public async Task SaveAsync_TimeComponent_DropsTimeBeforeSeasonLookupAndPersistence()
    {
        var clubId = Guid.NewGuid();
        var raceDate = new DateTime(2026, 12, 31, 18, 30, 0, DateTimeKind.Local);
        _coreSeasonServiceMock.Setup(s => s.GetSeasons(clubId))
            .ReturnsAsync(new List<Season>
            {
                new()
                {
                    Start = new DateTime(2026, 1, 1),
                    End = new DateTime(2026, 12, 31)
                }
            });
        _clubServiceMock.Setup(s => s.GetAllFleets(clubId)).ReturnsAsync(new List<Fleet>());
        _clubServiceMock.Setup(s => s.GetMinimalClub(clubId)).ReturnsAsync(new Club { Id = clubId });
        _coreSeriesServiceMock
            .Setup(s => s.GetAllSeriesAsync(clubId, raceDate.Date, false, false))
            .ReturnsAsync(new List<Series>());
        _weatherServiceMock
            .Setup(s => s.GetStandardWeather(It.IsAny<WeatherViewModel>()))
            .Returns(new Weather());
        _coreRaceServiceMock
            .Setup(s => s.SaveAsync(It.IsAny<SailScores.Api.Dtos.RaceDto>()))
            .ReturnsAsync(Guid.NewGuid());

        var race = new RaceWithOptionsViewModel
        {
            ClubId = clubId,
            Date = raceDate,
            Order = 1,
            Weather = new WeatherViewModel { Icon = string.Empty }
        };

        await _service.SaveAsync(race);

        Assert.Equal(raceDate.Date, race.Date);
        _coreSeriesServiceMock.Verify(
            s => s.GetAllSeriesAsync(clubId, raceDate.Date, false, false), Times.Once);
        _coreSeasonServiceMock.Verify(s => s.SaveNew(It.IsAny<Season>()), Times.Never);
        _coreRaceServiceMock.Verify(
            s => s.SaveAsync(It.Is<SailScores.Api.Dtos.RaceDto>(dto => dto.Date == raceDate.Date)), Times.Once);
    }

    [Fact]
    public async Task GetSameDayRaceAsync_NewRace_PassesRegattaAndReturnsRace()
    {
        var clubId = SetupClubId();
        var fleetId = Guid.NewGuid();
        var regattaId = Guid.NewGuid();
        var day = new DateTime(2026, 7, 4);
        var boat = Guid.NewGuid();
        _coreRaceServiceMock
            .Setup(s => s.GetSameDayRaceAsync(clubId, fleetId, day, regattaId, null, null))
            .ReturnsAsync(new SameDayRace { Id = Guid.NewGuid(), Order = 3, CompetitorIds = new List<Guid> { boat } });

        var result = await _service.GetSameDayRaceAsync("TEST", fleetId, day, regattaId, null, null);

        Assert.Equal(3, result.RaceNumber);
        Assert.Equal(new[] { boat }, result.CompetitorIds);
    }

    [Fact]
    public async Task GetSameDayRaceAsync_EditedRace_UsesRacesOwnRegatta()
    {
        var clubId = SetupClubId();
        var race = MakePreviousRace(clubId);
        var regatta = new Regatta { Id = Guid.NewGuid() };
        _coreRaceServiceMock.Setup(s => s.GetRaceAsync(race.Id)).ReturnsAsync(race);
        _coreRegattaServiceMock.Setup(s => s.GetRegattaForRace(race.Id)).ReturnsAsync(regatta);
        var fleetId = Guid.NewGuid();

        await _service.GetSameDayRaceAsync("TEST", fleetId, race.Date.Value, Guid.NewGuid(), race.Id, 2);

        _coreRaceServiceMock.Verify(s => s.GetSameDayRaceAsync(
            clubId, fleetId, race.Date.Value, regatta.Id, race.Id, 2));
    }

    [Fact]
    public async Task GetSameDayRaceAsync_EditedRaceFromAnotherClub_ReturnsNull()
    {
        SetupClubId();
        var otherClubRace = MakePreviousRace(Guid.NewGuid());
        _coreRaceServiceMock.Setup(s => s.GetRaceAsync(otherClubRace.Id)).ReturnsAsync(otherClubRace);

        var result = await _service.GetSameDayRaceAsync(
            "TEST", Guid.NewGuid(), DateTime.Today, null, otherClubRace.Id, null);

        Assert.Null(result);
        _coreRaceServiceMock.Verify(s => s.GetSameDayRaceAsync(
            It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<Guid?>(),
            It.IsAny<Guid?>(), It.IsAny<int?>()), Times.Never);
    }

    [Fact]
    public async Task GetSameDayRaceAsync_NoRace_ReturnsNull()
    {
        SetupClubId();

        var result = await _service.GetSameDayRaceAsync("TEST", Guid.NewGuid(), DateTime.Today, null, null, null);

        Assert.Null(result);
    }

    private Guid SetupClubId()
    {
        var clubId = Guid.NewGuid();
        _clubServiceMock.Setup(s => s.GetClubId("TEST")).ReturnsAsync(clubId);
        return clubId;
    }

    private Club SetupClubForNextRace()
    {
        var club = new Club { Id = Guid.NewGuid(), Initials = "TEST" };
        _clubServiceMock.Setup(s => s.GetMinimalClub("TEST")).ReturnsAsync(club);
        _clubServiceMock.Setup(s => s.GetAllFleets(club.Id)).ReturnsAsync(new List<Fleet>());
        _clubServiceMock.Setup(s => s.GetActiveFleets(club.Id, false)).ReturnsAsync(new List<Fleet>());
        _clubServiceMock.Setup(s => s.GetAllBoatClasses(club.Id)).ReturnsAsync(new List<BoatClass>());
        _coreSeriesServiceMock
            .Setup(s => s.GetAllSeriesAsync(club.Id, It.IsAny<DateTime>(), false, false))
            .ReturnsAsync(new List<Series>());
        _coreScoringServiceMock.Setup(s => s.GetScoreCodesAsync(club.Id)).ReturnsAsync(new List<ScoreCode>());
        _weatherServiceMock.Setup(s => s.GetWeatherIconOptions()).Returns(new List<KeyValuePair<string, string>>());
        return club;
    }

    private void SetupPreviousRace(Race race)
    {
        _coreRaceServiceMock.Setup(s => s.GetRaceAsync(race.Id)).ReturnsAsync(race);
        _coreRegattaServiceMock.Setup(s => s.GetRegattaForRace(race.Id)).ReturnsAsync((Regatta)null);
    }

    private void SetupWeather(Club club, Race race, WeatherViewModel saved, WeatherViewModel current)
    {
        _weatherServiceMock
            .Setup(s => s.ConvertToLocalizedWeather(race.Weather, club.Id))
            .ReturnsAsync(saved);
        _weatherServiceMock
            .Setup(s => s.GetCurrentWeatherForClubAsync(club))
            .ReturnsAsync(current);
    }

    private static Race MakePreviousRace(
        Guid clubId,
        DateTime? date = null,
        Fleet fleet = null,
        params Series[] series)
    {
        return new Race
        {
            Id = Guid.NewGuid(),
            ClubId = clubId,
            Date = date ?? DateTime.Today,
            Fleet = fleet,
            Series = series.ToList(),
            Scores = new List<Score>(),
            Weather = new Weather()
        };
    }

    private static Series MakeDateRestrictedSeries(
        DateTime start,
        DateTime end,
        params DateTime[] raceDates)
    {
        return new Series
        {
            Id = Guid.NewGuid(),
            DateRestricted = true,
            EnforcedStartDate = DateOnly.FromDateTime(start),
            EnforcedEndDate = DateOnly.FromDateTime(end),
            Season = new Season
            {
                Start = DateTime.Today.AddYears(-1),
                End = DateTime.Today.AddYears(1)
            },
            Races = raceDates.Select(d => new Race { Id = Guid.NewGuid(), Date = d }).ToList()
        };
    }

    // By default the club has no default race date, so any date comes from the series.
    private async Task<RaceWithOptionsViewModel> GetBlankSeriesRace(
        Series series,
        int? defaultRaceDateOffset = null)
    {
        var clubId = Guid.NewGuid();
        var club = new Club { Id = clubId, Initials = "TEST", DefaultRaceDateOffset = defaultRaceDateOffset };
        series.ClubId = clubId;

        _clubServiceMock.Setup(s => s.GetMinimalClub("TEST")).ReturnsAsync(club);
        _clubServiceMock.Setup(s => s.GetAllFleets(clubId)).ReturnsAsync(new List<Fleet>());
        _clubServiceMock.Setup(s => s.GetActiveFleets(clubId, false)).ReturnsAsync(new List<Fleet>());
        _clubServiceMock.Setup(s => s.GetAllBoatClasses(clubId)).ReturnsAsync(new List<BoatClass>());
        _coreSeriesServiceMock
            .Setup(s => s.GetAllSeriesAsync(clubId, It.IsAny<DateTime>(), false, false))
            .ReturnsAsync(new List<Series>());
        _coreSeriesServiceMock.Setup(s => s.GetOneSeriesAsync(series.Id)).ReturnsAsync(series);
        _coreScoringServiceMock.Setup(s => s.GetScoreCodesAsync(clubId)).ReturnsAsync(new List<ScoreCode>());
        _weatherServiceMock.Setup(s => s.GetWeatherIconOptions()).Returns(new List<KeyValuePair<string, string>>());

        return await _service.GetBlankRaceWithOptions("TEST", null, series.Id);
    }
    [Fact]
    public async Task GetScoreCodeWarningsAsync_CodeMissingFromOneSeriesSystem_WarnsForThatSeriesOnly()
    {
        var summer = new Series { Id = Guid.NewGuid(), Name = "Summer" };
        var wednesday = new Series { Id = Guid.NewGuid(), Name = "Wednesday" };
        var race = new RaceWithOptionsViewModel
        {
            Series = new List<Series> { summer, wednesday },
            Scores = new List<ScoreViewModel>
            {
                new() { Code = "DNX" },
                new() { Code = "dnx" },
                new() { Place = 1 }
            }
        };
        _coreScoringServiceMock
            .Setup(s => s.GetScoringSystemsFromCacheAsync(It.IsAny<IList<Series>>()))
            .ReturnsAsync(new Dictionary<Guid, ScoringSystem>
            {
                [summer.Id] = new() { Name = "Club Low Point", ScoreCodes = new List<ScoreCode>() },
                [wednesday.Id] = new()
                {
                    Name = "Custom",
                    ScoreCodes = new List<ScoreCode> { new() { Name = "DNX" } }
                }
            });

        var warnings = await _service.GetScoreCodeWarningsAsync(race);

        var warning = Assert.Single(warnings);
        Assert.Equal(summer.Id, warning.SeriesId);
        Assert.Equal(new[] { "DNX" }, warning.Codes);
        Assert.StartsWith("DNX isn't in the scoring system for Summer (Club Low Point)", warning.Message);
    }

    [Fact]
    public async Task GetScoreCodeWarningsAsync_NoCodes_DoesNotLoadSystems()
    {
        var race = new RaceWithOptionsViewModel
        {
            Series = new List<Series> { new() { Id = Guid.NewGuid(), Name = "Summer" } },
            Scores = new List<ScoreViewModel> { new() { Place = 1 } }
        };

        var warnings = await _service.GetScoreCodeWarningsAsync(race);

        Assert.Empty(warnings);
        _coreScoringServiceMock.Verify(
            s => s.GetScoringSystemsFromCacheAsync(It.IsAny<IList<Series>>()), Times.Never);
    }
    // A regatta heat: only its own boats, and Preliminary once it has results.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SaveAsync_RegattaRace_DncForTheFleetUnlessAHeat(bool isHeat)
    {
        var clubId = Guid.NewGuid();
        var date = new DateTime(2026, 6, 6);
        var sailed = new Competitor { Id = Guid.NewGuid(), Name = "Sailed" };
        var other = new Competitor { Id = Guid.NewGuid(), Name = "Other heat" };
        var fleet = new Fleet { Id = Guid.NewGuid(), Competitors = new List<Competitor> { sailed, other } };
        _coreSeasonServiceMock.Setup(s => s.GetSeasons(clubId))
            .ReturnsAsync(new List<Season> { new() { Start = date.AddDays(-1), End = date.AddDays(1) } });
        _clubServiceMock.Setup(c => c.GetAllFleets(clubId)).ReturnsAsync(new List<Fleet> { fleet });
        _coreSeriesServiceMock.Setup(s => s.GetAllSeriesAsync(clubId, date, false, false))
            .ReturnsAsync(new List<Series>());
        SailScores.Api.Dtos.RaceDto saved = null;
        _coreRaceServiceMock.Setup(r => r.SaveAsync(It.IsAny<SailScores.Api.Dtos.RaceDto>()))
            .Callback<SailScores.Api.Dtos.RaceDto>(dto => saved = dto)
            .ReturnsAsync(Guid.NewGuid());
        var race = new RaceWithOptionsViewModel
        {
            ClubId = clubId,
            Date = date,
            Order = 1,
            FleetId = fleet.Id,
            RegattaId = Guid.NewGuid(),
            RaceSetId = isHeat ? Guid.NewGuid() : null,
            State = RaceState.Scheduled,
            Scores = new List<ScoreViewModel> { new() { CompetitorId = sailed.Id, Place = 1 } }
        };

        await _service.SaveAsync(race);

        Assert.Equal(isHeat ? 1 : 2, saved.Scores.Count);
        Assert.Equal(isHeat ? RaceState.Preliminary : RaceState.Scheduled, saved.State);
    }

    // Only a Scheduled heat saved with results changes: a heat the scorer made Raced, or set to
    // anything else, keeps it, and one without results stays Scheduled.
    [Theory]
    [InlineData(RaceState.Scheduled, true, RaceState.Preliminary)]
    [InlineData(RaceState.Scheduled, false, RaceState.Scheduled)]
    [InlineData(RaceState.Raced, true, RaceState.Raced)]
    [InlineData(RaceState.Preliminary, true, RaceState.Preliminary)]
    [InlineData(RaceState.Abandoned, true, RaceState.Abandoned)]
    public async Task SaveAsync_Heat_OnlyScheduledWithResultsBecomesPreliminary(
        RaceState state, bool withResults, RaceState expected)
    {
        var clubId = Guid.NewGuid();
        var date = new DateTime(2026, 6, 6);
        var sailed = new Competitor { Id = Guid.NewGuid(), Name = "Sailed" };
        var fleet = new Fleet { Id = Guid.NewGuid(), Competitors = new List<Competitor> { sailed } };
        _coreSeasonServiceMock.Setup(s => s.GetSeasons(clubId))
            .ReturnsAsync(new List<Season> { new() { Start = date.AddDays(-1), End = date.AddDays(1) } });
        _clubServiceMock.Setup(c => c.GetAllFleets(clubId)).ReturnsAsync(new List<Fleet> { fleet });
        _coreSeriesServiceMock.Setup(s => s.GetAllSeriesAsync(clubId, date, false, false))
            .ReturnsAsync(new List<Series>());
        SailScores.Api.Dtos.RaceDto saved = null;
        _coreRaceServiceMock.Setup(r => r.SaveAsync(It.IsAny<SailScores.Api.Dtos.RaceDto>()))
            .Callback<SailScores.Api.Dtos.RaceDto>(dto => saved = dto)
            .ReturnsAsync(Guid.NewGuid());
        var race = new RaceWithOptionsViewModel
        {
            ClubId = clubId,
            Date = date,
            Order = 1,
            FleetId = fleet.Id,
            RaceSetId = Guid.NewGuid(),
            State = state,
            Scores = withResults
                ? new List<ScoreViewModel> { new() { CompetitorId = sailed.Id, Place = 1 } }
                : new List<ScoreViewModel>()
        };

        await _service.SaveAsync(race);

        Assert.Equal(expected, saved.State);
    }

    [Fact]
    public async Task SaveAsync_ScheduledTeamRaceWithResults_Raced()
    {
        var clubId = Guid.NewGuid();
        var date = new DateTime(2026, 6, 6);
        var sailed = new Competitor { Id = Guid.NewGuid(), Name = "Sailed" };
        var fleet = new Fleet { Id = Guid.NewGuid(), Competitors = new List<Competitor> { sailed } };
        _coreSeasonServiceMock.Setup(s => s.GetSeasons(clubId))
            .ReturnsAsync(new List<Season> { new() { Start = date.AddDays(-1), End = date.AddDays(1) } });
        _clubServiceMock.Setup(c => c.GetAllFleets(clubId)).ReturnsAsync(new List<Fleet> { fleet });
        _coreSeriesServiceMock.Setup(s => s.GetAllSeriesAsync(clubId, date, false, false))
            .ReturnsAsync(new List<Series>());
        SailScores.Api.Dtos.RaceDto saved = null;
        _coreRaceServiceMock.Setup(r => r.SaveAsync(It.IsAny<SailScores.Api.Dtos.RaceDto>()))
            .Callback<SailScores.Api.Dtos.RaceDto>(dto => saved = dto)
            .ReturnsAsync(Guid.NewGuid());
        var race = new RaceWithOptionsViewModel
        {
            ClubId = clubId,
            Date = date,
            Order = 1,
            FleetId = fleet.Id,
            RegattaId = Guid.NewGuid(),
            TeamRace = new TeamRaceEntryViewModel(),
            State = RaceState.Scheduled,
            Scores = new List<ScoreViewModel> { new() { CompetitorId = sailed.Id, Place = 1 } }
        };

        await _service.SaveAsync(race);

        Assert.Equal(RaceState.Raced, saved.State);
    }
}
