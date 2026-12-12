using System;
using System.Linq;
using System.Threading.Tasks;
using Moq;
using SailScores.Core.Model;
using SailScores.Web.Models.SailScores;
using SailScores.Web.Services;
using SailScores.Web.Services.Interfaces;
using Xunit;
using ISeriesService = SailScores.Web.Services.Interfaces.ISeriesService;

namespace SailScores.Test.Unit.Web.Services;

public sealed class SeriesShareImageServiceTests : IDisposable
{
    private const string CurrentVersion = "current";

    private readonly Mock<ISeriesService> _seriesService = new();
    private readonly Mock<SailScores.Core.Services.IClubService> _clubService = new();
    private readonly Mock<ISeriesShareService> _shareService = new();
    private readonly Mock<ISeriesShareImageRenderer> _renderer = new();
    private readonly SeriesShareImageCache _cache = new();
    private readonly SeriesShareImageService _service;
    private readonly byte[] _png = { 1, 2, 3 };

    public SeriesShareImageServiceTests()
    {
        _seriesService.Setup(s => s.GetSeriesAsync("LSC", "2026", "ilca4")).ReturnsAsync(new Series());
        _clubService.Setup(c => c.GetMinimalClub("LSC")).ReturnsAsync(new Club());
        _shareService.Setup(s => s.GetLinkPreview(It.IsAny<Series>(), It.IsAny<Club>()))
            .Returns(new SeriesLinkPreview("Title", "Description", "Meta") { ImageVersion = CurrentVersion });
        _shareService.Setup(s => s.GetImageModel(
                It.IsAny<Series>(), It.IsAny<Club>(), It.IsAny<SeriesShareImageVariant>()))
            .Returns(new SeriesShareImageModel());
        _renderer.Setup(r => r.Render(It.IsAny<SeriesShareImageModel>(), It.IsAny<byte[]>())).Returns(_png);

        _service = new SeriesShareImageService(
            _seriesService.Object, _clubService.Object, _shareService.Object, _renderer.Object, _cache);
    }

    private Task<SeriesShareImageResult> GetImage(
        string version = CurrentVersion,
        SeriesShareImageVariant variant = SeriesShareImageVariant.Wide) =>
        _service.GetImageAsync("LSC", "2026", "ilca4", version, variant);

    [Fact]
    public async Task GetImageAsync_CurrentVersion_ReturnsImage()
    {
        var result = await GetImage();

        Assert.Equal(_png, result.Png);
        Assert.True(result.IsRequestedVersion);
    }

    [Fact]
    public async Task GetImageAsync_NoSuchSeries_ReturnsNull()
    {
        var result = await _service.GetImageAsync(
            "LSC", "2026", "nope", CurrentVersion, SeriesShareImageVariant.Wide);

        Assert.Null(result);
    }

    [Fact]
    public async Task GetImageAsync_ClubTurnedImagesOff_ReturnsNull()
    {
        _shareService.Setup(s => s.GetLinkPreview(It.IsAny<Series>(), It.IsAny<Club>()))
            .Returns(new SeriesLinkPreview("Title", "Description", "Meta"));

        Assert.Null(await GetImage());
        _renderer.Verify(r => r.Render(It.IsAny<SeriesShareImageModel>(), It.IsAny<byte[]>()), Times.Never);
    }

    [Fact]
    public async Task GetImageAsync_RepeatRequest_UsesNeitherDatabaseNorRenderer()
    {
        await GetImage();
        await GetImage();

        _seriesService.Verify(s => s.GetSeriesAsync("LSC", "2026", "ilca4"), Times.Once);
        _renderer.Verify(r => r.Render(It.IsAny<SeriesShareImageModel>(), It.IsAny<byte[]>()), Times.Once);
    }

    [Fact]
    public async Task GetImageAsync_UrlInDifferentCase_SharesTheImage()
    {
        _seriesService.Setup(s => s.GetSeriesAsync("lsc", "2026", "ILCA4")).ReturnsAsync(new Series());
        _clubService.Setup(c => c.GetMinimalClub("lsc")).ReturnsAsync(new Club());
        await GetImage();

        await _service.GetImageAsync("lsc", "2026", "ILCA4", CurrentVersion, SeriesShareImageVariant.Wide);

        _renderer.Verify(r => r.Render(It.IsAny<SeriesShareImageModel>(), It.IsAny<byte[]>()), Times.Once);
    }

    [Fact]
    public async Task GetImageAsync_OldVersionRequestedAgain_UsesCacheWithoutDatabase()
    {
        await GetImage();
        await GetImage("old");
        _seriesService.Invocations.Clear();

        var result = await GetImage("old");

        Assert.Equal(_png, result.Png);
        Assert.False(result.IsRequestedVersion);
        _seriesService.Verify(s => s.GetSeriesAsync("LSC", "2026", "ilca4"), Times.Never);
    }

    // Found by hiding names just after an image was cached: the new URL served the old image,
    // names included, and a crawler could have kept it.
    [Fact]
    public async Task GetImageAsync_NewVersionRightAfterOldWasCached_NeverServesOldImage()
    {
        await GetImage();
        var hiddenNamesPng = new byte[] { 7, 7, 7 };
        _shareService.Setup(s => s.GetLinkPreview(It.IsAny<Series>(), It.IsAny<Club>()))
            .Returns(new SeriesLinkPreview("Title", "Description", "Meta") { ImageVersion = "new" });
        _renderer.Setup(r => r.Render(It.IsAny<SeriesShareImageModel>(), It.IsAny<byte[]>()))
            .Returns(hiddenNamesPng);

        var result = await GetImage("new");

        Assert.Equal(hiddenNamesPng, result.Png);
        Assert.True(result.IsRequestedVersion);
    }

    [Fact]
    public async Task GetImageAsync_ClubTurnsImagesOffRightAfterImageWasCached_NewRequestGetsNothing()
    {
        await GetImage();
        _shareService.Setup(s => s.GetLinkPreview(It.IsAny<Series>(), It.IsAny<Club>()))
            .Returns(new SeriesLinkPreview("Title", "Description", "Meta"));

        Assert.Null(await GetImage("other"));
        Assert.Null(await GetImage("other"));
    }

    [Fact]
    public async Task GetImageAsync_FirstRequestWithOldVersion_ReturnsCurrentImageMarkedOther()
    {
        var result = await GetImage("old");

        Assert.Equal(_png, result.Png);
        Assert.False(result.IsRequestedVersion);
    }

    [Fact]
    public async Task GetImageAsync_BothVariants_RenderEach()
    {
        await GetImage(variant: SeriesShareImageVariant.Wide);
        await GetImage(variant: SeriesShareImageVariant.Tall);

        _renderer.Verify(r => r.Render(It.IsAny<SeriesShareImageModel>(), It.IsAny<byte[]>()), Times.Exactly(2));
    }

    [Fact]
    public async Task GetImageAsync_ModelHasLogo_PassesLogoToRenderer()
    {
        var logoId = Guid.NewGuid();
        var logo = new byte[] { 9, 9 };
        _shareService.Setup(s => s.GetImageModel(
                It.IsAny<Series>(), It.IsAny<Club>(), It.IsAny<SeriesShareImageVariant>()))
            .Returns(new SeriesShareImageModel { LogoFileId = logoId });
        _clubService.Setup(c => c.GetFileAsync(logoId))
            .ReturnsAsync(new SailScores.Database.Entities.File { FileContents = logo });

        await GetImage();

        _renderer.Verify(r => r.Render(It.IsAny<SeriesShareImageModel>(), logo), Times.Once);
    }

    [Fact]
    public async Task GetImageAsync_ModelHasNoLogo_DoesNotLoadOne()
    {
        await GetImage();

        _clubService.Verify(c => c.GetFileAsync(It.IsAny<Guid>()), Times.Never);
    }

    [Fact]
    public async Task GetOrRenderImageAsync_ConcurrentRequests_RenderOnce()
    {
        var renders = 0;
        var release = new TaskCompletionSource<byte[]>();

        var requests = Enumerable.Range(0, 10)
            .Select(_ => _cache.GetOrRenderImageAsync("key", () =>
            {
                System.Threading.Interlocked.Increment(ref renders);
                return release.Task;
            }))
            .ToList();
        release.SetResult(_png);
        var images = await Task.WhenAll(requests);

        Assert.Equal(1, renders);
        Assert.All(images, image => Assert.Equal(_png, image));
    }

    public void Dispose() => _cache.Dispose();
}
