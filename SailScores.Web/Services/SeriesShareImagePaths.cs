using SailScores.Web.Models.SailScores;

namespace SailScores.Web.Services;

public static class SeriesShareImagePaths
{
    public const int WideWidth = 1200;
    public const int WideHeight = 630;

    // The version is in the path, not the query, because response caching ignores query strings.
    public static string GetPath(
        string clubInitials,
        string season,
        string seriesName,
        string version,
        SeriesShareImageVariant variant)
    {
        var file = variant == SeriesShareImageVariant.Wide ? "wide.png" : "tall.png";
        return $"/{Uri.EscapeDataString(clubInitials)}/{Uri.EscapeDataString(season)}"
            + $"/{Uri.EscapeDataString(seriesName)}/share/{Uri.EscapeDataString(version)}/{file}";
    }
}
