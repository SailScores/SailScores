using System.IO;
using SailScores.Web.Models.SailScores;
using SailScores.Web.Services.Interfaces;
using SkiaSharp;

namespace SailScores.Web.Services;

public sealed class SeriesShareImageRenderer : ISeriesShareImageRenderer, IDisposable
{
    private static readonly SKColor Banner = SKColor.Parse("#051154");
    private static readonly SKColor BannerText = SKColors.White;
    private static readonly SKColor BannerMutedText = SKColor.Parse("#C9D6E3");
    private static readonly SKColor Background = SKColors.White;
    private static readonly SKColor Stripe = SKColor.Parse("#F1F4F8");
    private static readonly SKColor Line = SKColor.Parse("#D9E0E7");
    private static readonly SKColor Text = SKColor.Parse("#1B2733");
    private static readonly SKColor MutedText = SKColor.Parse("#566676");
    private static readonly SKColor Notice = SKColor.Parse("#FFC107");

    private const int TallWidth = 1080;
    private const int TallMinHeight = 1080;
    private const int TallMaxHeight = 1350;
    private const int TallRowsBeforeCompact = 14;

    private readonly System.Threading.Lock _drawLock = new();
    private readonly ShareImageText _text;
    private readonly string _markPath;

    public SeriesShareImageRenderer()
        : this(Path.Combine(AppContext.BaseDirectory, "ShareImageAssets"))
    {
    }

    public SeriesShareImageRenderer(string assetsDirectory)
    {
        _text = new ShareImageText(Path.Combine(assetsDirectory, "Fonts"));
        _markPath = Path.Combine(assetsDirectory, "sailscores-mark.png");
    }

    public byte[] Render(SeriesShareImageModel model, byte[] logo)
    {
        var layout = GetLayout(model);
        lock (_drawLock)
        {
            using var surface = SKSurface.Create(
                new SKImageInfo(layout.Width, layout.Height, SKColorType.Rgba8888, SKAlphaType.Opaque));
            var canvas = surface.Canvas;
            canvas.Clear(Background);

            var logoWidth = DrawLogo(canvas, logo, layout);
            DrawBanner(canvas, model, layout, logoWidth);
            if (string.IsNullOrWhiteSpace(model.EmptyText))
            {
                DrawHeaders(canvas, model, layout);
                DrawRows(canvas, model, layout);
            }
            else
            {
                DrawEmpty(canvas, model, layout);
            }
            DrawFooter(canvas, model, layout);

            using var image = surface.Snapshot();
            using var png = image.Encode(SKEncodedImageFormat.Png, 100);
            return png.ToArray();
        }
    }

    public bool CanDraw(string text) => _text.CanDraw(text);

    private static Layout GetLayout(SeriesShareImageModel model)
    {
        if (model.Variant == SeriesShareImageVariant.Wide)
        {
            return new Layout
            {
                Width = SeriesShareImagePaths.WideWidth,
                Height = SeriesShareImagePaths.WideHeight,
                Margin = 44,
                BannerHeight = 196,
                ClubSize = 26,
                TitleSizes = new float[] { 58, 50 },
                TitleWrappedSize = 36,
                SummarySize = 28,
                HeaderHeight = 36,
                HeaderSize = 22,
                RowHeight = 64,
                RowTextSize = 34,
                FooterHeight = 78,
                FooterSize = 24,
                MarkSize = 34
            };
        }

        var rowCount = Math.Max(model.Rows.Count, 1);
        var compact = rowCount > TallRowsBeforeCompact;
        var bannerHeight = compact ? 186 : 250;
        var headerHeight = compact ? 34 : 46;
        var footerHeight = compact ? 62 : 92;
        var chrome = bannerHeight + headerHeight + footerHeight;
        // Short lists get taller rows, so the image doesn't end in empty space.
        var rowHeight = Math.Clamp((TallMaxHeight - chrome) / rowCount, 38, 112);
        return new Layout
        {
            Width = TallWidth,
            Height = Math.Clamp(chrome + (rowHeight * rowCount), TallMinHeight, TallMaxHeight),
            Margin = 48,
            BannerHeight = bannerHeight,
            ClubSize = compact ? 28 : 34,
            TitleSizes = compact ? new float[] { 54, 46 } : new float[] { 76, 64, 54 },
            TitleWrappedSize = compact ? 30 : 46,
            SummarySize = compact ? 28 : 34,
            HeaderHeight = headerHeight,
            HeaderSize = compact ? 22 : 28,
            RowHeight = rowHeight,
            RowTextSize = Math.Min(rowHeight * 0.68f, 56),
            FooterHeight = footerHeight,
            FooterSize = compact ? 24 : 30,
            MarkSize = compact ? 32 : 44
        };
    }

    // Returns the banner width the logo takes up.
    private static float DrawLogo(SKCanvas canvas, byte[] logo, Layout layout)
    {
        using var paint = new SKPaint { Color = Banner };
        canvas.DrawRect(0, 0, layout.Width, layout.BannerHeight, paint);

        if (logo == null || logo.Length == 0)
        {
            return 0;
        }

        using var image = SKImage.FromEncodedData(logo);
        if (image == null)
        {
            return 0;
        }

        const float padding = 10;
        var boxHeight = layout.BannerHeight - (layout.Margin * 1.2f);
        var imageHeight = boxHeight - (padding * 2);
        var imageWidth = Math.Min(imageHeight * image.Width / image.Height, imageHeight * 2);
        var fittedHeight = imageWidth * image.Height / image.Width;
        var boxWidth = imageWidth + (padding * 2);
        var boxX = layout.Width - layout.Margin - boxWidth;
        var boxY = (layout.BannerHeight - boxHeight) / 2;

        paint.Color = SKColors.White;
        paint.IsAntialias = true;
        canvas.DrawRoundRect(boxX, boxY, boxWidth, boxHeight, 10, 10, paint);
        canvas.DrawImage(
            image,
            SKRect.Create(boxX + padding, boxY + ((boxHeight - fittedHeight) / 2), imageWidth, fittedHeight),
            GetSampling(image.Width, imageWidth));
        return boxWidth + 24;
    }

    // Cubic sampling alone skips pixels when shrinking an image a lot, which leaves jagged
    // edges, so shrinking blends through mipmaps instead.
    private static SKSamplingOptions GetSampling(int sourceWidth, float drawnWidth) =>
        drawnWidth < sourceWidth
            ? new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear)
            : new SKSamplingOptions(SKCubicResampler.Mitchell);

    private void DrawBanner(SKCanvas canvas, SeriesShareImageModel model, Layout layout, float logoWidth)
    {
        var maxWidth = layout.Width - (layout.Margin * 2) - logoWidth;
        var clubBaseline = layout.Margin + (layout.ClubSize * 0.65f);
        _text.Draw(
            canvas, _text.Fit(model.ClubName, maxWidth, layout.ClubSize, false),
            layout.Margin, clubBaseline, layout.ClubSize, false, BannerMutedText);

        var summaryBaseline = layout.BannerHeight - (layout.SummarySize * 0.9f);
        var summaryTop = summaryBaseline - (layout.SummarySize * 0.75f);
        DrawTitle(canvas, model.SeriesName, layout, maxWidth, clubBaseline, summaryTop);

        var summaryX = (float)layout.Margin;
        if (!string.IsNullOrWhiteSpace(model.Summary))
        {
            _text.Draw(
                canvas, _text.Fit(model.Summary, maxWidth, layout.SummarySize, false),
                summaryX, summaryBaseline, layout.SummarySize, false, BannerMutedText);
            summaryX += _text.Measure(model.Summary, layout.SummarySize, false) + 24;
        }
        if (!string.IsNullOrWhiteSpace(model.PreliminaryText))
        {
            _text.Draw(
                canvas, model.PreliminaryText,
                summaryX, summaryBaseline, layout.SummarySize, true, Notice);
        }
    }

    private void DrawTitle(
        SKCanvas canvas, string title, Layout layout, float maxWidth, float top, float bottom)
    {
        foreach (var size in layout.TitleSizes)
        {
            if (_text.Measure(title, size, true) <= maxWidth)
            {
                var baseline = top + ((bottom - top) / 2) + (size * 0.36f);
                _text.Draw(canvas, title, layout.Margin, baseline, size, true, BannerText);
                return;
            }
        }

        var wrappedSize = layout.TitleWrappedSize;
        var lineHeight = wrappedSize * 1.18f;
        var lines = _text.Wrap(title, maxWidth, wrappedSize, true, 2);
        var firstBaseline = top + ((bottom - top) / 2) + (wrappedSize * 0.36f)
            - (lineHeight * (lines.Count - 1) / 2);
        for (var i = 0; i < lines.Count; i++)
        {
            _text.Draw(canvas, lines[i], layout.Margin, firstBaseline + (lineHeight * i), wrappedSize, true, BannerText);
        }
    }

    private void DrawHeaders(SKCanvas canvas, SeriesShareImageModel model, Layout layout)
    {
        var baseline = layout.BannerHeight + (layout.HeaderHeight * 0.72f);
        _text.Draw(canvas, model.PlaceHeader, layout.Margin, baseline, layout.HeaderSize, false, MutedText);
        _text.DrawRightAligned(
            canvas, model.TotalHeader, layout.Width - layout.Margin, baseline, layout.HeaderSize, false, MutedText);
    }

    private void DrawRows(SKCanvas canvas, SeriesShareImageModel model, Layout layout)
    {
        var size = layout.RowTextSize;
        var rankWidth = Math.Max(
            model.Rows.Max(r => _text.Measure(r.Rank ?? string.Empty, size, true)),
            _text.Measure(model.PlaceHeader ?? string.Empty, layout.HeaderSize, false));
        var totalWidth = Math.Max(
            model.Rows.Max(r => _text.Measure(r.Total ?? string.Empty, size, true)),
            _text.Measure(model.TotalHeader ?? string.Empty, layout.HeaderSize, false));

        var right = layout.Width - layout.Margin;
        var nameX = layout.Margin + rankWidth + 24;
        var nameRight = right - totalWidth - 32;
        var hasDetail = model.Rows.Any(r => !string.IsNullOrWhiteSpace(r.Detail));
        var detailWidth = hasDetail ? (nameRight - nameX) * 0.32f : 0;
        var nameWidth = nameRight - nameX - (hasDetail ? detailWidth + 24 : 0);

        using var stripe = new SKPaint { Color = Stripe };
        var top = (float)(layout.BannerHeight + layout.HeaderHeight);
        for (var i = 0; i < model.Rows.Count; i++)
        {
            var row = model.Rows[i];
            if (i % 2 == 0)
            {
                canvas.DrawRect(0, top, layout.Width, layout.RowHeight, stripe);
            }

            var baseline = top + (layout.RowHeight / 2f) + (size * 0.36f);
            _text.Draw(canvas, row.Rank ?? string.Empty, layout.Margin, baseline, size, true, Text);
            _text.Draw(canvas, _text.Fit(row.Name, nameWidth, size, false), nameX, baseline, size, false, Text);
            if (hasDetail)
            {
                _text.Draw(
                    canvas, _text.Fit(row.Detail, detailWidth, size * 0.82f, false),
                    nameRight - detailWidth, baseline, size * 0.82f, false, MutedText);
            }
            _text.DrawRightAligned(
                canvas, row.Total ?? string.Empty, right, baseline, size, !row.TotalIsMuted,
                row.TotalIsMuted ? MutedText : Text);
            top += layout.RowHeight;
        }
    }

    private void DrawEmpty(SKCanvas canvas, SeriesShareImageModel model, Layout layout)
    {
        var size = layout.RowTextSize * 1.3f;
        var text = _text.Fit(model.EmptyText, layout.Width - (layout.Margin * 2), size, false);
        var middle = (layout.BannerHeight + layout.Height - layout.FooterHeight) / 2f;
        _text.Draw(
            canvas, text,
            (layout.Width - _text.Measure(text, size, false)) / 2,
            middle + (size * 0.36f), size, false, MutedText);
    }

    private void DrawFooter(SKCanvas canvas, SeriesShareImageModel model, Layout layout)
    {
        var top = layout.Height - layout.FooterHeight;
        using var line = new SKPaint { Color = Line, StrokeWidth = 2 };
        canvas.DrawLine(0, top, layout.Width, top, line);

        var middle = top + (layout.FooterHeight / 2f);
        var baseline = middle + (layout.FooterSize * 0.36f);
        var right = layout.Width - layout.Margin;
        var word = "SailScores";
        var wordWidth = _text.Measure(word, layout.FooterSize, true);
        _text.DrawRightAligned(canvas, word, right, baseline, layout.FooterSize, true, Text);

        var markRight = right - wordWidth - 10;
        if (File.Exists(_markPath))
        {
            using var mark = SKImage.FromEncodedData(_markPath);
            if (mark != null)
            {
                canvas.DrawImage(
                    mark,
                    SKRect.Create(markRight - layout.MarkSize, middle - (layout.MarkSize / 2f), layout.MarkSize, layout.MarkSize),
                    GetSampling(mark.Width, layout.MarkSize));
            }
        }

        if (!string.IsNullOrWhiteSpace(model.CutOffText))
        {
            var maxWidth = markRight - layout.MarkSize - layout.Margin - 24;
            _text.Draw(
                canvas, _text.Fit(model.CutOffText, maxWidth, layout.FooterSize, true),
                layout.Margin, baseline, layout.FooterSize, true, Text);
        }
    }

    public void Dispose() => _text.Dispose();

    private sealed class Layout
    {
        public int Width { get; init; }
        public int Height { get; init; }
        public int Margin { get; init; }
        public int BannerHeight { get; init; }
        public float ClubSize { get; init; }
        public float[] TitleSizes { get; init; }
        public float TitleWrappedSize { get; init; }
        public float SummarySize { get; init; }
        public int HeaderHeight { get; init; }
        public float HeaderSize { get; init; }
        public int RowHeight { get; init; }
        public float RowTextSize { get; init; }
        public int FooterHeight { get; init; }
        public float FooterSize { get; init; }
        public int MarkSize { get; init; }
    }
}
