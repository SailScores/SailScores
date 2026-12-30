using Moq;
using SailScores.Api.Enumerations;
using SailScores.Core.Model;
using SailScores.Core.Scoring;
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

public class SeriesServiceSummaryRollupTests
{
    private readonly Guid _clubId = Guid.NewGuid();
    private readonly Guid _seasonId = Guid.NewGuid();
    private readonly Guid _hppSystemId = Guid.NewGuid();
    private readonly Guid _appendixASystemId = Guid.NewGuid();
    private readonly Mock<IScoringService> _scoring = new();
    private readonly Mock<ISeasonService> _seasons = new();
    private readonly Mock<ISeriesService> _coreSeries = new();
    private readonly WebSeriesService _service;
    private Guid? _seasonDefault;

    public SeriesServiceSummaryRollupTests()
    {
        _scoring.Setup(s => s.GetScoringSystemAsync(_hppSystemId)).ReturnsAsync(new ScoringSystem
        {
            Id = _hppSystemId,
            Name = "HPP",
            CalculatorType = ScoringCalculatorType.HighPointPercentage
        });
        _scoring.Setup(s => s.GetScoringSystemAsync(_appendixASystemId)).ReturnsAsync(new ScoringSystem
        {
            Id = _appendixASystemId,
            Name = "App A",
            CalculatorType = ScoringCalculatorType.AppendixA
        });
        _seasons.Setup(s => s.GetSeasons(_clubId)).ReturnsAsync(() => new List<Season>
        {
            new()
            {
                Id = _seasonId,
                Start = DateTime.Today.AddMonths(-1),
                End = DateTime.Today.AddMonths(1),
                DefaultScoringSystemId = _seasonDefault
            }
        });

        _service = new WebSeriesService(
            Mock.Of<IClubService>(),
            _coreSeries.Object,
            _scoring.Object,
            _seasons.Object,
            Mock.Of<IFleetService>(),
            Mock.Of<IHandicapService>(),
            Mock.Of<ISeriesResultsTemplateService>(),
            Mock.Of<IRaceService>());
    }

    [Fact]
    public async Task GetSummaryRollupErrorAsync_ScoreAsRaceWithHighPointPercentage_ReturnsMessage()
    {
        var error = await _service.GetSummaryRollupErrorAsync(
            _clubId, _seasonId, _hppSystemId, SummaryRollupMode.ChildScoreAsRace);

        Assert.NotNull(error);
    }

    [Fact]
    public async Task GetSummaryRollupErrorAsync_ScoreAsRaceWithAppendixA_ReturnsNull()
    {
        var error = await _service.GetSummaryRollupErrorAsync(
            _clubId, _seasonId, _appendixASystemId, SummaryRollupMode.ChildScoreAsRace);

        Assert.Null(error);
    }

    [Fact]
    public async Task GetSummaryRollupErrorAsync_NoSystemChosenAndSeasonDefaultIsHpp_ReturnsMessage()
    {
        _seasonDefault = _hppSystemId;

        var error = await _service.GetSummaryRollupErrorAsync(
            _clubId, _seasonId, Guid.Empty, SummaryRollupMode.ChildScoreAsRace);

        Assert.NotNull(error);
    }

    [Fact]
    public async Task GetSummaryRollupErrorAsync_NoSystemChosenAndClubDefaultIsHpp_ReturnsMessage()
    {
        _scoring.Setup(s => s.GetClubDefaultScoringSystemId(_clubId)).ReturnsAsync(_hppSystemId);

        var error = await _service.GetSummaryRollupErrorAsync(
            _clubId, _seasonId, null, SummaryRollupMode.ChildScoreAsRace);

        Assert.NotNull(error);
    }

    [Fact]
    public async Task GetSummaryRollupErrorAsync_RankAsRaceForOrdinarySystem_ReturnsNull()
    {
        var error = await _service.GetSummaryRollupErrorAsync(
            _clubId, _seasonId, _hppSystemId, SummaryRollupMode.ChildRankAsRace);

        Assert.Null(error);
    }

    [Fact]
    public async Task GetSummaryRollupErrorAsync_BotyWithRankAsRace_RequiresDivisionScores()
    {
        var id = Guid.NewGuid();
        _scoring.Setup(s => s.GetScoringSystemAsync(id)).ReturnsAsync(new ScoringSystem
        {
            CalculatorType = ScoringCalculatorType.VarcLinearHighPoint,
            EffectiveSettings = new ScoringSystemSettings { NormalizeDivisionChampionships = true }
        });

        var error = await _service.GetSummaryRollupErrorAsync(
            _clubId, _seasonId, id, SummaryRollupMode.ChildRankAsRace);

        Assert.Contains("division series scores", error);
    }

    [Fact]
    public async Task CreateMultipleAsync_NewSummaryWithInvalidRollup_ThrowsBeforeCreatingSeries()
    {
        var model = new MultipleSeriesWithOptionsViewModel
        {
            SeasonId = _seasonId,
            ScoringSystemId = _hppSystemId,
            SummarySummaryOption = "create",
            SummarySeriesName = "Championship",
            SummaryRollupMode = SummaryRollupMode.ChildScoreAsRace,
            Series = new List<MultipleSeriesRowViewModel> { new() { Name = "Spring" } }
        };

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _service.CreateMultipleAsync("TEST", _clubId, model, "tester"));

        _coreSeries.Verify(s => s.SaveNewSeries(It.IsAny<Series>()), Times.Never);
    }

    [Fact]
    public async Task GetChildSeriesSummariesAsync_Boty_IncludesOtherSeasonsAndSummaryDivisions()
    {
        var systemId = Guid.NewGuid();
        var currentId = Guid.NewGuid();
        var otherSeason = new Season { Id = Guid.NewGuid(), Start = DateTime.Today };
        var eventSeries = new Series { Id = Guid.NewGuid(), Name = "Season", Season = otherSeason,
            Type = SeriesType.Standard };
        var division = new Series { Id = Guid.NewGuid(), Name = "Division", Season = otherSeason,
            Type = SeriesType.Summary };
        var current = new Series { Id = currentId, Name = "BOTY", Season = otherSeason,
            Type = SeriesType.Summary };
        var type = ScoringCalculatorRegistry.All.Single(r => r.Fields.Any(f =>
            f.PropertyName == nameof(ScoringSystemSettings.NormalizeDivisionChampionships))).CalculatorType;
        _scoring.Setup(s => s.GetScoringSystemAsync(systemId)).ReturnsAsync(new ScoringSystem
        {
            CalculatorType = type,
            EffectiveSettings = new ScoringSystemSettings { NormalizeDivisionChampionships = true }
        });
        _coreSeries.Setup(s => s.GetAllSeriesAsync(_clubId, null, false, true))
            .ReturnsAsync(new List<Series> { eventSeries, division, current });
        var service = new WebSeriesService(Mock.Of<IClubService>(), _coreSeries.Object, _scoring.Object,
            _seasons.Object, Mock.Of<IFleetService>(), Mock.Of<IHandicapService>(),
            Mock.Of<ISeriesResultsTemplateService>(), Mock.Of<IRaceService>());

        var choices = (await service.GetChildSeriesSummariesAsync(_clubId, _seasonId, systemId, currentId))
            .Select(s => s.Id).ToList();

        Assert.Contains(eventSeries.Id, choices);
        Assert.Contains(division.Id, choices);
        Assert.DoesNotContain(currentId, choices);
    }
}
