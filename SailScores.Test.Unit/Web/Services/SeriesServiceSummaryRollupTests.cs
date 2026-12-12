using Moq;
using SailScores.Api.Enumerations;
using SailScores.Core.Model;
using SailScores.Core.Services;
using SailScores.Core.Services.Interfaces;
using SailScores.Web.Models.SailScores;
using System;
using System.Collections.Generic;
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
            null);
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
    public async Task GetSummaryRollupErrorAsync_RankAsRace_DoesNotLoadSystem()
    {
        var error = await _service.GetSummaryRollupErrorAsync(
            _clubId, _seasonId, _hppSystemId, SummaryRollupMode.ChildRankAsRace);

        Assert.Null(error);
        _scoring.Verify(s => s.GetScoringSystemAsync(It.IsAny<Guid>()), Times.Never);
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
}
