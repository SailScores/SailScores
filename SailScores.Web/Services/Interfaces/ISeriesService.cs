using SailScores.Web.Models.SailScores;
using Microsoft.AspNetCore.Http;

namespace SailScores.Web.Services.Interfaces;

public interface ISeriesService
{
    Task<IEnumerable<SeriesSummary>> GetNonRegattaSeriesSummariesAsync(string clubInitials);

    /// <summary>
    /// One season's series, recently raced first. The season is a URL name, or "current" (also
    /// the default) for the season of the club's last race. The fleet is a short name; null for
    /// all. A season or fleet the club doesn't have gives an empty list.
    /// </summary>
    Task<SeriesListViewModel> GetSeasonSeriesListAsync(
        string clubInitials,
        string season,
        string fleet,
        SeriesListFilter show);

    /// <summary>The fleets to offer for a season's series list.</summary>
    Task<IList<FleetSummary>> GetFleetsForSeriesListAsync(Guid clubId, Guid? alwaysIncludeFleetId);
    Task<IEnumerable<SeriesSummary>> GetChildSeriesSummariesAsync(
        Guid clubId,
        Guid seasonId,
        Guid? scoringSystemId,
        Guid seriesId);
    Task<IEnumerable<SeriesSummary>> GetSummarySeriesAsync(Guid clubId);
    Task<Core.Model.Series> GetSeriesAsync(string clubInitials, string season, string seriesUrlName);
    Task<Core.Model.Series> GetSeriesAsync(Guid seriesId);
    Task<Guid> SaveNew(SeriesWithOptionsViewModel model);
    Task Update(SeriesWithOptionsViewModel model);
    Task DeleteAsync(Guid id);
    Task<Core.FlatModel.FlatChartData> GetChartData(Guid seriesId);
    Task<SeriesWithOptionsViewModel> GetBlankVmForCreate(string clubInitials);
    Task<MultipleSeriesWithOptionsViewModel> GetBlankVmForCreateMultiple(string clubInitials);
    Task<IList<Guid>> CreateMultipleAsync(string clubInitials, Guid clubId, MultipleSeriesWithOptionsViewModel model, string updatedBy);
    Task<IEnumerable<string>> GetSeriesNamesAsync(Guid clubId, Guid seasonId);
    Task<string> GetSummaryRollupErrorAsync(
        Guid clubId,
        Guid seasonId,
        Guid? scoringSystemId,
        Api.Enumerations.SummaryRollupMode mode);
    Task<IcalImportResult> ImportIcalAsync(string clubInitials, Guid seasonId, IFormFile file, string url);
}
