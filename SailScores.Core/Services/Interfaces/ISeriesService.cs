using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using SailScores.Core.Model;

namespace SailScores.Core.Services
{
    public interface ISeriesService
    {
        Task<Core.Model.Series> GetSeriesDetailsAsync(
            string clubInitials,
            string seasonName,
            string seriesUrlName);

        Task<IList<Model.Series>> GetAllSeriesAsync(
            Guid clubId,
            DateTime? date,
            bool includeRegatta,
            bool includeSummary);

        /// <summary>Every series in a season, with its races and their fleets.</summary>
        Task<IList<Model.Series>> GetSeriesInSeasonAsync(
            Guid clubId,
            Guid seasonId,
            bool includeRegatta);

        Task<Model.Series> GetOneSeriesAsync(Guid seriesId);
        Task<Guid> SaveNewSeries(Series series, Club club);
        Task<Guid> SaveNewSeries(Series series);
        Task Update(Series model);
        Task Delete(Guid seriesId);
        Task UpdateSeriesResults(Guid seriesId, string updatedBy,
            bool calculateParents = true);
        Task UpdateParentSeriesResults(Guid seriesId, string updatedBy);
        Task<FlatModel.FlatResults> GetHistoricalResults(Series series);
        Task<FlatModel.FlatChartData> GetChartData(Guid seriesId);
        Task<FlatModel.FlatChartData> CalculateChartDataForSeries(Series series);
        Task<Model.Series> CalculateWhatIfScoresAsync(
            Guid seriesId,
            Guid scoringSystemId,
            int discards,
            decimal? participationPercent);

        /// <summary>
        /// Populates the Fleet navigation property for series that don't have a direct FleetId
        /// by loading the most recent race's fleet. Efficient for clubs with many races.
        /// </summary>
        Task PopulateSeriesFleets(IList<Model.Series> series, Guid clubId);
    }
}
