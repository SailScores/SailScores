using Microsoft.EntityFrameworkCore;
using SailScores.Core.FlatModel;
using SailScores.Core.Model;
using SailScores.Core.Services;
using SailScores.Database.Entities;
using SailScores.Database.Migrations;
using SailScores.Web.Models.SailScores;
using SailScores.Web.Services.Interfaces;

namespace SailScores.Web.Services;

public class WhatIfService : IWhatIfService
{
    private readonly IScoringService _coreScoringService;
    private readonly Core.Services.ISeriesService _coreSeriesService;
    private readonly IMapper _mapper;

    public WhatIfService(
        Core.Services.IScoringService scoringService,
        Core.Services.ISeriesService seriesService,
        IMapper mapper)
    {
        _coreScoringService = scoringService;
        _coreSeriesService = seriesService;
        _mapper = mapper;
    }

    public async Task<IList<Core.Model.ScoringSystem>> GetScoringSystemOptions(Guid clubId)
    {
        var scoringSystemOptions = (await _coreScoringService.GetScoringSystemsAsync(clubId, true))
            .Where(s => Core.Scoring.ScoringCalculatorRegistry.AllowsWhatIf(s.CalculatorType))
            .ToList();
        scoringSystemOptions.Add(new Core.Model.ScoringSystem
        {
            Id = Guid.Empty,
            Name = "<Use Default>"
        });
        return scoringSystemOptions.OrderBy(s => s.Name).ToList();
    }

    public async Task<WhatIfResultsViewModel> GetResults(WhatIfViewModel options)
    {
        Guid seriesId = options.SeriesId ?? options.Series?.Id ?? default;

        var series = await _coreSeriesService.GetOneSeriesAsync(seriesId);
        if (!await CanTryAsync(series))
        {
            throw new WhatIfNotAllowedException();
        }
        if (options.SelectedScoringSystemId == null || options.SelectedScoringSystemId == Guid.Empty)
        {
            options.SelectedScoringSystemId = await _coreScoringService.GetClubDefaultScoringSystemId(series.ClubId);
        }
        if (options.SelectedScoringSystemId is Guid selectedId && selectedId != Guid.Empty)
        {
            var selected = await _coreScoringService.GetScoringSystemAsync(selectedId);
            if (!Core.Scoring.ScoringCalculatorRegistry.AllowsWhatIf(selected?.CalculatorType))
            {
                throw new WhatIfNotAllowedException();
            }
        }
        var newSeries = await _coreSeriesService.CalculateWhatIfScoresAsync(seriesId,
            options.SelectedScoringSystemId ?? default,
            options.Discards, 
            options.ParticipationPercent);

        FillInChanges(newSeries, series);

        // Get original chart data
        var originalChartData = await _coreSeriesService.GetChartData(seriesId);

        // Calculate alternate chart data
        var alternateChartData = await _coreSeriesService.CalculateChartDataForSeries(newSeries);

        var vm = new WhatIfResultsViewModel
        {
            SeriesId = seriesId,
            Series = series,
            AlternateResults = newSeries.FlatResults,
            OriginalChartData = originalChartData,
            AlternateChartData = alternateChartData
        };
        return vm;
    }

    public async Task<bool> CanTryAsync(Core.Model.Series series)
    {
        if (series == null)
        {
            return false;
        }
        var systems = await _coreScoringService.GetScoringSystemsFromCacheAsync(new List<Core.Model.Series> { series });
        return systems.TryGetValue(series.Id, out var system)
            && Core.Scoring.ScoringCalculatorRegistry.AllowsWhatIf(system?.CalculatorType);
    }

    private void FillInChanges(Core.Model.Series newSeries, Core.Model.Series series)
    {
        newSeries.FlatResults.CalculatedScores = newSeries.FlatResults.CalculatedScores.ToList();
        foreach (var competitor in newSeries.FlatResults.Competitors)
        {
            var oldRank = series.FlatResults.GetScore(competitor)?.Rank;
            var newRank = newSeries.FlatResults.GetScore(competitor)?.Rank;
            if (oldRank == null || newRank == null)
            {
                continue;
            }
            var score = newSeries.FlatResults .CalculatedScores.FirstOrDefault(s => s.CompetitorId == competitor.Id);
            if (score != default) {
                score.Trend = oldRank - newRank;
            }
        }
    }
}
