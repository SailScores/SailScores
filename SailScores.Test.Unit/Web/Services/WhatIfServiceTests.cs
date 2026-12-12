using AutoMapper;
using Moq;
using SailScores.Api.Enumerations;
using SailScores.Core.Model;
using SailScores.Core.Scoring;
using SailScores.Web.Models.SailScores;
using SailScores.Web.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace SailScores.Test.Unit.Web.Services;

public class WhatIfServiceTests
{
    private readonly Mock<SailScores.Core.Services.IScoringService> _scoringService = new();
    private readonly Mock<SailScores.Core.Services.ISeriesService> _seriesService = new();
    private readonly WhatIfService _service;

    private readonly Guid _clubId = Guid.NewGuid();
    private readonly ScoringSystem _appendixA;
    private readonly ScoringSystem _hms;
    private readonly ScoringSystem _shrs;
    private readonly ScoringSystem _teams;

    public WhatIfServiceTests()
    {
        _appendixA = System("Appendix A", ScoringCalculatorType.AppendixA);
        _hms = System("HMS", ScoringCalculatorType.Hms2022);
        _shrs = System("SHRS", ScoringCalculatorType.Shrs2026);
        _teams = System("Team Racing", ScoringCalculatorType.TeamRacingAppendixD);
        _scoringService.Setup(s => s.GetScoringSystemsAsync(_clubId, true))
            .ReturnsAsync(new List<ScoringSystem> { _appendixA, _hms, _shrs, _teams });
        foreach (var system in new[] { _appendixA, _hms, _shrs, _teams })
        {
            _scoringService.Setup(s => s.GetScoringSystemAsync(system.Id)).ReturnsAsync(system);
        }
        _service = new WhatIfService(_scoringService.Object, _seriesService.Object, Mock.Of<IMapper>());
    }

    private static ScoringSystem System(string name, ScoringCalculatorType type) =>
        new() { Id = Guid.NewGuid(), Name = name, CalculatorType = type };

    private Series SeriesScoredBy(ScoringSystem system)
    {
        var series = new Series { Id = Guid.NewGuid(), ClubId = _clubId };
        _seriesService.Setup(s => s.GetOneSeriesAsync(series.Id)).ReturnsAsync(series);
        _scoringService.Setup(s => s.GetScoringSystemsFromCacheAsync(
                It.Is<IList<Series>>(l => l.Single().Id == series.Id)))
            .ReturnsAsync(new Dictionary<Guid, ScoringSystem> { [series.Id] = system });
        return series;
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData(ScoringCalculatorType.AppendixA, true)]
    [InlineData(ScoringCalculatorType.HighPointPercentage, true)]
    [InlineData(ScoringCalculatorType.Hms2022, false)]
    [InlineData(ScoringCalculatorType.Shrs2026, false)]
    [InlineData(ScoringCalculatorType.TeamRacingAppendixD, false)]
    public void AllowsWhatIf_CalculatorType_OnlySingleStart(ScoringCalculatorType? type, bool expected)
    {
        Assert.Equal(expected, ScoringCalculatorRegistry.AllowsWhatIf(type));
    }

    [Fact]
    public async Task GetScoringSystemOptions_HeatAndTeamSystems_Excluded()
    {
        var options = await _service.GetScoringSystemOptions(_clubId);

        Assert.Equal(new[] { "<Use Default>", "Appendix A" }, options.Select(o => o.Name));
    }

    [Fact]
    public async Task CanTryAsync_SeriesScoringSystem_OnlySingleStart()
    {
        Assert.True(await _service.CanTryAsync(SeriesScoredBy(_appendixA)));
        Assert.False(await _service.CanTryAsync(SeriesScoredBy(_hms)));
        Assert.False(await _service.CanTryAsync(SeriesScoredBy(_shrs)));
        Assert.False(await _service.CanTryAsync(SeriesScoredBy(_teams)));
    }

    [Fact]
    public async Task GetResults_HeatSeries_Refused()
    {
        var series = SeriesScoredBy(_hms);

        await Assert.ThrowsAsync<WhatIfNotAllowedException>(() => _service.GetResults(
            new WhatIfViewModel { SeriesId = series.Id, SelectedScoringSystemId = _appendixA.Id }));
        _seriesService.Verify(s => s.CalculateWhatIfScoresAsync(
            It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<int>(), It.IsAny<decimal?>()), Times.Never);
    }

    [Fact]
    public async Task GetResults_TeamSystemChosen_Refused()
    {
        var series = SeriesScoredBy(_appendixA);

        await Assert.ThrowsAsync<WhatIfNotAllowedException>(() => _service.GetResults(
            new WhatIfViewModel { SeriesId = series.Id, SelectedScoringSystemId = _teams.Id }));
        _seriesService.Verify(s => s.CalculateWhatIfScoresAsync(
            It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<int>(), It.IsAny<decimal?>()), Times.Never);
    }

    [Fact]
    public async Task GetResults_ClubDefaultIsShrs_Refused()
    {
        var series = SeriesScoredBy(_appendixA);
        _scoringService.Setup(s => s.GetClubDefaultScoringSystemId(_clubId)).ReturnsAsync(_shrs.Id);

        await Assert.ThrowsAsync<WhatIfNotAllowedException>(() => _service.GetResults(
            new WhatIfViewModel { SeriesId = series.Id, SelectedScoringSystemId = Guid.Empty }));
    }
}
