using SailScores.Core.Model;
using SailScores.Web.Models.SailScores;

namespace SailScores.Web.Services.Interfaces;

public interface ISeriesShareService
{
    // Uses only the series and club it's given, so it adds no queries to a page load.
    SeriesLinkPreview GetLinkPreview(Series series, Club club);

    // Null when the club has turned generated images off.
    SeriesShareImageModel GetImageModel(Series series, Club club, SeriesShareImageVariant variant);
}
