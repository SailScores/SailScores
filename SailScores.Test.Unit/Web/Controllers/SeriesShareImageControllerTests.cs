using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using SailScores.Web.Controllers;
using SailScores.Web.Models.SailScores;
using SailScores.Web.Services.Interfaces;
using Xunit;

namespace SailScores.Test.Unit.Web.Controllers;

public class SeriesShareImageControllerTests
{
    private readonly Mock<ISeriesShareImageService> _imageService = new();
    private readonly SeriesShareImageController _controller;
    private readonly byte[] _png = { 1, 2, 3 };

    public SeriesShareImageControllerTests()
    {
        _controller = new SeriesShareImageController(_imageService.Object)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
    }

    private void SetupImage(SeriesShareImageResult result) =>
        _imageService.Setup(s => s.GetImageAsync(
                "LSC", "2026", "ilca4", "abc", It.IsAny<SeriesShareImageVariant>()))
            .ReturnsAsync(result);

    private Task<IActionResult> GetImage(string variant = "wide") =>
        _controller.Image("LSC", "2026", "ilca4", "abc", variant);

    [Fact]
    public async Task Image_FoundAtRequestedVersion_ReturnsPngCachedForADay()
    {
        SetupImage(new SeriesShareImageResult(_png, true));

        var file = Assert.IsType<FileContentResult>(await GetImage());

        Assert.Equal("image/png", file.ContentType);
        Assert.Equal(_png, file.FileContents);
        Assert.Equal("max-age=86400", _controller.Response.Headers.CacheControl);
    }

    [Fact]
    public async Task Image_OtherVersion_IsCachedBriefly()
    {
        SetupImage(new SeriesShareImageResult(_png, false));

        await GetImage();

        Assert.Equal("max-age=300", _controller.Response.Headers.CacheControl);
    }

    // Response caching stores public responses and fails on a zero s-maxage, and a stored image
    // would outlive a club turning images off.
    [Fact]
    public async Task Image_Found_IsNotStoredByResponseCaching()
    {
        SetupImage(new SeriesShareImageResult(_png, true));

        await GetImage();

        var cacheControl = _controller.Response.Headers.CacheControl.ToString();
        Assert.DoesNotContain("public", cacheControl);
        Assert.DoesNotContain("s-maxage", cacheControl);
    }

    [Fact]
    public async Task Image_Found_AsksSearchEnginesNotToIndexIt()
    {
        SetupImage(new SeriesShareImageResult(_png, true));

        await GetImage();

        Assert.Equal("noindex", _controller.Response.Headers["X-Robots-Tag"]);
    }

    [Fact]
    public async Task Image_NoImage_ReturnsNotFound()
    {
        SetupImage(null);

        Assert.IsType<NotFoundResult>(await GetImage());
    }

    [Theory]
    [InlineData("wide", SeriesShareImageVariant.Wide)]
    [InlineData("tall", SeriesShareImageVariant.Tall)]
    public async Task Image_Variant_AsksForThatImage(string variant, SeriesShareImageVariant expected)
    {
        SetupImage(new SeriesShareImageResult(_png, true));

        await GetImage(variant);

        _imageService.Verify(s => s.GetImageAsync("LSC", "2026", "ilca4", "abc", expected), Times.Once);
    }
}
