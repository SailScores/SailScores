using SailScores.Web.Models.SailScores;

namespace SailScores.Web.Services.Interfaces;

public interface ISeriesShareImageService
{
    // Null when there's no image to show: no such series, or the club turned images off.
    Task<SeriesShareImageResult> GetImageAsync(
        string clubInitials,
        string season,
        string seriesName,
        string version,
        SeriesShareImageVariant variant);
}
