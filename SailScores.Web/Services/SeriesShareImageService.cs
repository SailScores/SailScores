using SailScores.Web.Models.SailScores;
using SailScores.Web.Services.Interfaces;
using ISeriesService = SailScores.Web.Services.Interfaces.ISeriesService;

namespace SailScores.Web.Services;

public class SeriesShareImageService : ISeriesShareImageService
{
    private readonly ISeriesService _seriesService;
    private readonly Core.Services.IClubService _clubService;
    private readonly ISeriesShareService _shareService;
    private readonly ISeriesShareImageRenderer _renderer;
    private readonly SeriesShareImageCache _cache;

    public SeriesShareImageService(
        ISeriesService seriesService,
        Core.Services.IClubService clubService,
        ISeriesShareService shareService,
        ISeriesShareImageRenderer renderer,
        SeriesShareImageCache cache)
    {
        _seriesService = seriesService;
        _clubService = clubService;
        _shareService = shareService;
        _renderer = renderer;
        _cache = cache;
    }

    public async Task<SeriesShareImageResult> GetImageAsync(
        string clubInitials,
        string season,
        string seriesName,
        string version,
        SeriesShareImageVariant variant)
    {
        var seriesKey = $"{clubInitials}/{season}/{seriesName}".ToUpperInvariant();

        // A version we haven't seen may be newer than the cached image, so it's always checked:
        // serving the old image would put hidden names at the new URL for crawlers to keep.
        var checkedVersion = _cache.GetCheckedVersion(seriesKey);
        if (checkedVersion != null
            && (checkedVersion.Version == version || _cache.IsKnownOutOfDate(seriesKey, version)))
        {
            if (checkedVersion.Version == null)
            {
                return null;
            }

            var cached = _cache.GetImage(ImageKey(seriesKey, checkedVersion.Version, variant));
            if (cached != null)
            {
                return new SeriesShareImageResult(cached, checkedVersion.Version == version);
            }
        }

        var series = await _seriesService.GetSeriesAsync(clubInitials, season, seriesName);
        var club = series == null ? null : await _clubService.GetMinimalClub(clubInitials);
        var preview = series == null ? null : _shareService.GetLinkPreview(series, club);
        _cache.SetCheckedVersion(seriesKey, preview?.ImageVersion);
        if (preview?.ImageVersion != version)
        {
            _cache.SetOutOfDate(seriesKey, version);
        }
        if (preview?.ImageVersion == null)
        {
            return null;
        }

        var model = _shareService.GetImageModel(series, club, variant);
        var png = await _cache.GetOrRenderImageAsync(
            ImageKey(seriesKey, preview.ImageVersion, variant),
            async () =>
            {
                var logo = await GetLogoAsync(model.LogoFileId);
                return await Task.Run(() => _renderer.Render(model, logo));
            });
        return new SeriesShareImageResult(png, preview.ImageVersion == version);
    }

    private async Task<byte[]> GetLogoAsync(Guid? logoFileId)
    {
        if (!logoFileId.HasValue)
        {
            return null;
        }
        var file = await _clubService.GetFileAsync(logoFileId.Value);
        return file?.FileContents;
    }

    private static string ImageKey(string seriesKey, string version, SeriesShareImageVariant variant) =>
        $"image:{seriesKey}:{version}:{variant}";
}
