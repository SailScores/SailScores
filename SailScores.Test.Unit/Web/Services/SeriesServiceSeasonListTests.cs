using Moq;
using SailScores.Api.Enumerations;
using SailScores.Core.Model;
using SailScores.Core.Services;
using SailScores.Core.Services.Interfaces;
using SailScores.Web.Models.SailScores;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Xunit;
using WebSeriesService = SailScores.Web.Services.SeriesService;

namespace SailScores.Test.Unit.Web.Services;

public class SeriesServiceSeasonListTests
{
    private const string Club = "LSC";

    private readonly Guid _clubId = Guid.NewGuid();
    private readonly Season _season = new() { Id = Guid.NewGuid(), Name = "2026", UrlName = "2026" };
    private readonly Season _oldSeason = new() { Id = Guid.NewGuid(), Name = "2025", UrlName = "2025" };
    private readonly Fleet _mc = new() { Id = Guid.NewGuid(), ShortName = "MC", Name = "MC Scows", IsActive = true };
    private readonly Fleet _ilca = new() { Id = Guid.NewGuid(), ShortName = "ILCA", Name = "ILCAs", IsActive = true };
    private readonly Fleet _retired = new() { Id = Guid.NewGuid(), ShortName = "Old", Name = "Old boats" };
    private readonly List<Series> _series = new();
    private readonly Mock<ISeriesService> _coreSeries = new();
    private readonly Mock<IRaceService> _races = new();
    private readonly WebSeriesService _service;

    public SeriesServiceSeasonListTests()
    {
        var clubs = new Mock<IClubService>();
        clubs.Setup(c => c.GetClubId(Club)).ReturnsAsync(_clubId);
        var seasons = new Mock<ISeasonService>();
        seasons.Setup(s => s.GetSeasons(_clubId)).ReturnsAsync(new List<Season> { _season, _oldSeason });
        var fleets = new Mock<IFleetService>();
        fleets.Setup(f => f.GetAllFleetsForClub(_clubId)).ReturnsAsync(new[] { _mc, _ilca, _retired });
        _races.Setup(r => r.GetMostRecentRacedSeasonAsync(_clubId)).ReturnsAsync(_season);
        _coreSeries.Setup(s => s.GetSeriesInSeasonAsync(_clubId, _season.Id, It.IsAny<bool>()))
            .ReturnsAsync(_series);

        _service = new WebSeriesService(
            clubs.Object,
            _coreSeries.Object,
            Mock.Of<IScoringService>(),
            seasons.Object,
            fleets.Object,
            Mock.Of<IHandicapService>(),
            Mock.Of<ISeriesResultsTemplateService>(),
            _races.Object);
    }

    [Theory]
    [InlineData("current")]
    [InlineData("Current")]
    [InlineData(null)]
    public async Task GetSeasonSeriesListAsync_CurrentSeason_UsesSeasonOfLastRace(string season)
    {
        AddSeries("A");

        var result = await _service.GetSeasonSeriesListAsync(Club, season, null, SeriesListFilter.All);

        Assert.True(result.IsFiltered);
        Assert.Equal("2026", result.SeasonName);
        Assert.Equal("A", Assert.Single(result.List).Name);
    }

    [Fact]
    public async Task GetSeasonSeriesListAsync_NamedSeason_LoadsThatSeason()
    {
        _coreSeries.Setup(s => s.GetSeriesInSeasonAsync(_clubId, _oldSeason.Id, true))
            .ReturnsAsync(new List<Series> { new() { Name = "Old", Season = _oldSeason, Races = new List<Race>() } });

        var result = await _service.GetSeasonSeriesListAsync(Club, "2025", null, SeriesListFilter.All);

        Assert.Equal("2025", result.SeasonName);
        Assert.Equal("Old", Assert.Single(result.List).Name);
    }

    [Fact]
    public async Task GetSeasonSeriesListAsync_NoCurrentSeason_IsEmpty()
    {
        _races.Setup(r => r.GetMostRecentRacedSeasonAsync(_clubId)).ReturnsAsync((Season)null);

        var result = await _service.GetSeasonSeriesListAsync(Club, "current", null, SeriesListFilter.All);

        Assert.True(result.IsFiltered);
        Assert.Empty(result.List);
    }

    [Fact]
    public async Task GetSeasonSeriesListAsync_UnknownSeason_IsEmpty()
    {
        AddSeries("A");

        Assert.Empty((await _service.GetSeasonSeriesListAsync(Club, "1999", null, SeriesListFilter.All)).List);
    }

    [Fact]
    public async Task GetSeasonSeriesListAsync_Fleet_UsesSeriesFleetThenRaceFleets()
    {
        AddSeries("Set to MC", fleet: _mc);
        AddSeries("Set to ILCA, raced by MC", fleet: _ilca, raceFleets: _mc);
        AddSeries("Raced by both", raceFleets: new[] { _ilca, _mc });
        AddSeries("Raced by ILCA", raceFleets: _ilca);
        AddSeries("No races");

        var result = await _service.GetSeasonSeriesListAsync(Club, "current", "mc", SeriesListFilter.All);

        Assert.Equal("MC Scows", result.FleetName);
        Assert.Equal(new[] { "Raced by both", "Set to MC" }, result.List.Select(s => s.Name));
    }

    [Fact]
    public async Task GetSeasonSeriesListAsync_FleetWithSummarySeries_UsesChildSeries()
    {
        var mcChild = AddSeries("MC child", raceFleets: _mc);
        var ilcaChild = AddSeries("ILCA child", raceFleets: _ilca);
        AddSeries("MC summary", type: SeriesType.Summary).ChildrenSeriesIds = new List<Guid> { mcChild.Id };
        AddSeries("ILCA summary", type: SeriesType.Summary).ChildrenSeriesIds = new List<Guid> { ilcaChild.Id };

        var result = await _service.GetSeasonSeriesListAsync(Club, "current", "MC", SeriesListFilter.All);

        Assert.Equal(new[] { "MC child", "MC summary" }, result.List.Select(s => s.Name));
        Assert.Equal("MC Scows", result.List.Last().FleetName);
    }

    [Fact]
    public async Task GetSeasonSeriesListAsync_UnknownFleet_IsEmpty()
    {
        AddSeries("A", fleet: _mc);

        Assert.Empty((await _service.GetSeasonSeriesListAsync(Club, "current", "Laser", SeriesListFilter.All)).List);
    }

    [Theory]
    [InlineData(SeriesListFilter.All, true)]
    [InlineData(SeriesListFilter.NoRegattas, false)]
    public async Task GetSeasonSeriesListAsync_Regattas_AreLeftOutByTheQuery(SeriesListFilter show, bool includeRegattas)
    {
        await _service.GetSeasonSeriesListAsync(Club, "current", null, show);

        _coreSeries.Verify(s => s.GetSeriesInSeasonAsync(_clubId, _season.Id, includeRegattas), Times.Once);
    }

    [Theory]
    [InlineData(SeriesListFilter.Summary, "Important summary", "Summary")]
    [InlineData(SeriesListFilter.Top, "Important regatta", "Important summary")]
    public async Task GetSeasonSeriesListAsync_Filter_ListsOnlyMatchingSeries(
        SeriesListFilter show, params string[] expected)
    {
        AddSeries("Standard");
        AddSeries("Summary", type: SeriesType.Summary);
        AddSeries("Important summary", type: SeriesType.Summary).IsImportantSeries = true;
        AddSeries("Important regatta", type: SeriesType.Regatta).IsImportantSeries = true;

        var result = await _service.GetSeasonSeriesListAsync(Club, "current", null, show);

        Assert.Equal(expected, result.List.Select(s => s.Name));
    }

    [Fact]
    public async Task GetSeasonSeriesListAsync_SummaryFilterWithFleet_UsesChildSeries()
    {
        var mcChild = AddSeries("MC child", raceFleets: _mc);
        AddSeries("MC summary", type: SeriesType.Summary).ChildrenSeriesIds = new List<Guid> { mcChild.Id };
        AddSeries("Other summary", type: SeriesType.Summary);

        var result = await _service.GetSeasonSeriesListAsync(Club, "current", "MC", SeriesListFilter.Summary);

        var summary = Assert.Single(result.List);
        Assert.Equal("MC summary", summary.Name);
        Assert.Equal("MC Scows", summary.FleetName);
    }

    [Fact]
    public async Task GetSeasonSeriesListAsync_Order_IsRecentThenImportantThenName()
    {
        AddSeries("B other");
        AddSeries("A other");
        AddSeries("Z important").IsImportantSeries = true;
        AddSeries("Raced last week", raceFleets: _mc).Races[0].Date = DateTime.Today.AddDays(-7);
        AddSeries("Raced yesterday", raceFleets: _mc).Races[0].Date = DateTime.Today.AddDays(-1);
        var scheduled = AddSeries("C only scheduled", raceFleets: _mc).Races[0];
        scheduled.Date = DateTime.Today.AddDays(3);
        scheduled.State = RaceState.Scheduled;

        var result = await _service.GetSeasonSeriesListAsync(Club, "current", null, SeriesListFilter.All);

        Assert.Equal(
            new[] { "Raced yesterday", "Raced last week", "Z important", "A other", "B other", "C only scheduled" },
            result.List.Select(s => s.Name));
    }

    [Fact]
    public async Task GetFleetsForSeriesListAsync_InactiveFleet_OnlyWhenAskedFor()
    {
        Assert.Equal(new[] { "ILCA", "MC" },
            (await _service.GetFleetsForSeriesListAsync(_clubId, null)).Select(f => f.ShortName));
        Assert.Equal(new[] { "ILCA", "MC", "Old" },
            (await _service.GetFleetsForSeriesListAsync(_clubId, _retired.Id)).Select(f => f.ShortName));
    }

    private Series AddSeries(
        string name, Fleet fleet = null, SeriesType type = SeriesType.Standard, params Fleet[] raceFleets)
    {
        var series = new Series
        {
            Id = Guid.NewGuid(),
            Name = name,
            Season = _season,
            FleetId = fleet?.Id,
            Type = type,
            Races = raceFleets
                .Select(f => new Race { Fleet = f, Date = DateTime.Today.AddDays(-60), State = RaceState.Raced })
                .ToList()
        };
        _series.Add(series);
        return series;
    }
}
