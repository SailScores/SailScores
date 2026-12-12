using Microsoft.AspNetCore.Mvc;
using SailScores.Web.Models.SailScores;
using SailScores.Web.Services.Interfaces;

namespace SailScores.Web.Controllers;

public class SeriesShareImageController : Controller
{
    // Not marked public, so response caching won't hold the image: it couldn't notice a club
    // turning images off. Repeat requests are served from the image cache instead.
    private const string CurrentVersionCacheControl = "max-age=86400";
    private const string OtherVersionCacheControl = "max-age=300";

    private readonly ISeriesShareImageService _imageService;

    public SeriesShareImageController(ISeriesShareImageService imageService)
    {
        _imageService = imageService;
    }

    public async Task<IActionResult> Image(
        string clubInitials,
        string season,
        string seriesName,
        string version,
        string variant)
    {
        Response.Headers["X-Robots-Tag"] = "noindex";

        var image = await _imageService.GetImageAsync(
            clubInitials,
            season,
            seriesName,
            version,
            variant == "tall" ? SeriesShareImageVariant.Tall : SeriesShareImageVariant.Wide);
        if (image == null)
        {
            return NotFound();
        }

        Response.Headers.CacheControl = image.IsRequestedVersion
            ? CurrentVersionCacheControl
            : OtherVersionCacheControl;
        return File(image.Png, "image/png");
    }
}
