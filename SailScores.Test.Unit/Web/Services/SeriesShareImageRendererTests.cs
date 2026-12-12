using System.Collections.Generic;
using System.IO;
using System.Linq;
using SailScores.Web.Models.SailScores;
using SailScores.Web.Services;
using SkiaSharp;
using Xunit;

namespace SailScores.Test.Unit.Web.Services;

public sealed class SeriesShareImageRendererTests : System.IDisposable
{
    private readonly SeriesShareImageRenderer _renderer = new();

    private static SeriesShareImageModel MakeModel(
        SeriesShareImageVariant variant,
        int rowCount = 5,
        string name = "Jane Smith",
        string seriesName = "2026 ILCA 4") => new()
        {
            Variant = variant,
            ClubName = "Lake Sailing Club",
            SeriesName = seriesName,
            Summary = "After 12 races",
            PlaceHeader = "Place",
            TotalHeader = "Total",
            Rows = Enumerable.Range(1, rowCount)
                .Select(i => new SeriesShareImageRow { Rank = $"{i}", Name = name, Total = $"{i * 2.5m}" })
                .ToList()
        };

    private static SKBitmap Decode(byte[] png)
    {
        Assert.NotNull(png);
        var bitmap = SKBitmap.Decode(png);
        Assert.NotNull(bitmap);
        return bitmap;
    }

    private static byte[] MakeLogo()
    {
        using var surface = SKSurface.Create(new SKImageInfo(200, 100));
        surface.Canvas.Clear(SKColors.Red);
        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    [Fact]
    public void Render_Wide_Is1200By630()
    {
        using var bitmap = Decode(_renderer.Render(MakeModel(SeriesShareImageVariant.Wide), null));

        Assert.Equal(1200, bitmap.Width);
        Assert.Equal(630, bitmap.Height);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(6)]
    [InlineData(14)]
    [InlineData(15)]
    [InlineData(25)]
    public void Render_Tall_StaysWithinFeedSize(int rowCount)
    {
        var model = MakeModel(SeriesShareImageVariant.Tall, rowCount);

        using var bitmap = Decode(_renderer.Render(model, null));

        Assert.Equal(1080, bitmap.Width);
        Assert.InRange(bitmap.Height, 1080, 1350);
    }

    [Fact]
    public void Render_LongNames_DrawsSameSizeImage()
    {
        var longName = new string('W', 400);
        var model = MakeModel(SeriesShareImageVariant.Wide, name: longName, seriesName: longName);
        model.Rows[0].Detail = longName;
        model.CutOffText = longName;

        using var bitmap = Decode(_renderer.Render(model, null));

        Assert.Equal(1200, bitmap.Width);
    }

    [Theory]
    [InlineData("张继琸")]
    [InlineData("嗒")]
    [InlineData("محمد علي")]
    [InlineData("דוד כהן")]
    [InlineData("สมชาย ใจดี")]
    [InlineData("Ђорђе Јовановић")]
    [InlineData("Νίκος")]
    [InlineData("Søren Åkesson")]
    public void CanDraw_NamesInBundledScripts_AreCovered(string name)
    {
        Assert.True(_renderer.CanDraw(name.Replace(" ", string.Empty)));
    }

    [Theory]
    [InlineData("张继琸")]
    [InlineData("محمد علي")]
    [InlineData("สมชาย ใจดี")]
    [InlineData("Jane 张 محمد")]
    [InlineData("👩🏽‍⛵ Jane")]
    public void Render_MixedAndUncoveredScripts_DrawsImage(string name)
    {
        var model = MakeModel(SeriesShareImageVariant.Wide, name: name, seriesName: name);

        using var bitmap = Decode(_renderer.Render(model, null));

        Assert.Equal(630, bitmap.Height);
    }

    [Fact]
    public void Render_NameWithEmoji_DrawsNameWithoutEmptyBoxes()
    {
        var withEmoji = _renderer.Render(MakeModel(SeriesShareImageVariant.Wide, name: "👩🏽‍⛵Jane Smith"), null);
        var withoutEmoji = _renderer.Render(MakeModel(SeriesShareImageVariant.Wide, name: "Jane Smith"), null);

        Assert.Equal(withoutEmoji, withEmoji);
    }

    [Fact]
    public void Render_DifferentNames_DrawDifferentImages()
    {
        var first = _renderer.Render(MakeModel(SeriesShareImageVariant.Wide, name: "张继琸"), null);
        var second = _renderer.Render(MakeModel(SeriesShareImageVariant.Wide, name: "计项腾"), null);

        Assert.NotEqual(first, second);
    }

    [Fact]
    public void Render_MissingValues_DrawsImage()
    {
        var model = MakeModel(SeriesShareImageVariant.Wide);
        model.Rows[0].Rank = null;
        model.Rows[0].Name = null;
        model.Rows[0].Total = string.Empty;

        using var bitmap = Decode(_renderer.Render(model, null));

        Assert.Equal(1200, bitmap.Width);
    }

    [Theory]
    [InlineData(SeriesShareImageVariant.Wide)]
    [InlineData(SeriesShareImageVariant.Tall)]
    public void Render_EmptySeries_DrawsNoResultsImage(SeriesShareImageVariant variant)
    {
        var model = new SeriesShareImageModel
        {
            Variant = variant,
            ClubName = "Lake Sailing Club",
            SeriesName = "2026 ILCA 4",
            EmptyText = "No results yet"
        };

        using var bitmap = Decode(_renderer.Render(model, null));

        Assert.True(bitmap.Width >= 1080);
    }

    [Fact]
    public void Render_WithLogo_DrawsLogoInBanner()
    {
        var model = MakeModel(SeriesShareImageVariant.Wide);

        using var bitmap = Decode(_renderer.Render(model, MakeLogo()));

        Assert.Equal(SKColors.Red, bitmap.GetPixel(1100, 98));
    }

    [Theory]
    [InlineData(new byte[0])]
    [InlineData(new byte[] { 1, 2, 3, 4 })]
    public void Render_UnreadableLogo_LeavesLogoOff(byte[] logo)
    {
        var model = MakeModel(SeriesShareImageVariant.Wide);

        var withBadLogo = _renderer.Render(model, logo);

        Assert.Equal(_renderer.Render(model, null), withBadLogo);
    }

    [Fact]
    public void Render_AlwaysDrawsSailScoresMark()
    {
        var withMark = _renderer.Render(MakeModel(SeriesShareImageVariant.Wide), null);

        var assets = Path.Combine(System.AppContext.BaseDirectory, "ShareImageAssets");
        Assert.True(File.Exists(Path.Combine(assets, "sailscores-mark.png")));
        using var bitmap = Decode(withMark);
        var footerPixels = new HashSet<SKColor>();
        for (var x = 980; x < 1030; x++)
        {
            footerPixels.Add(bitmap.GetPixel(x, 591));
        }
        Assert.True(footerPixels.Count > 2);
    }

    public void Dispose() => _renderer.Dispose();
}
