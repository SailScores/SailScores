using System.Globalization;
using System.IO;
using System.Text;
using SkiaSharp;
using SkiaSharp.HarfBuzz;

namespace SailScores.Web.Services;

// Measures and draws text in the bundled fonts, switching font within a string so any name can
// be drawn. Not thread safe: the renderer draws one image at a time.
internal sealed class ShareImageText : IDisposable
{
    private const int MaxTextElements = 300;

    private readonly Face _regular;
    private readonly Face _bold;
    private readonly IReadOnlyList<Face> _fallbacks;

    public ShareImageText(string fontsDirectory)
    {
        Face Load(string fileName) => new(Path.Combine(fontsDirectory, fileName));

        _regular = Load("NotoSans-Regular.ttf");
        _bold = Load("NotoSans-Bold.ttf");
        // The Chinese font is large, and comes last so it's only loaded for text that needs it.
        _fallbacks = new[]
        {
            Load("NotoSansArabic-Regular.ttf"),
            Load("NotoSansHebrew-Regular.ttf"),
            Load("NotoSansThai-Regular.ttf"),
            Load("NotoSansSC-Regular.otf")
        };
    }

    // Whether a bundled font can draw this text, for tests of what's covered.
    public bool CanDraw(string text) =>
        text.EnumerateRunes().All(rune => FindFace(rune.Value, _regular) != null);

    public float Measure(string text, float size, bool bold) =>
        GetRuns(text, bold).Sum(run => MeasureRun(run, size, bold));

    public void Draw(SKCanvas canvas, string text, float x, float baseline, float size, bool bold, SKColor color)
    {
        using var paint = new SKPaint { Color = color, IsAntialias = true };
        var runs = GetRuns(text, bold);
        if (IsRightToLeft(text))
        {
            runs.Reverse();
        }

        foreach (var run in runs)
        {
            using var font = MakeFont(run.Face, size, bold);
            canvas.DrawShapedText(run.Face.Shaper, run.Text, x, baseline, SKTextAlign.Left, font, paint);
            x += MeasureRun(run, size, bold);
        }
    }

    public void DrawRightAligned(
        SKCanvas canvas, string text, float right, float baseline, float size, bool bold, SKColor color) =>
        Draw(canvas, text, right - Measure(text, size, bold), baseline, size, bold, color);

    // The text, cut with an ellipsis if it's wider than maxWidth.
    public string Fit(string text, float maxWidth, float size, bool bold)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var elements = GetTextElements(text);
        if (elements.Count <= MaxTextElements && Measure(text, size, bold) <= maxWidth)
        {
            return text;
        }

        var fitting = FindFittingCount(elements, maxWidth - Measure("…", size, bold), size, bold);
        return string.Concat(elements.Take(fitting)).TrimEnd() + "…";
    }

    // Breaks text into at most maxLines, at a space where there is one. Text with no spaces,
    // such as Chinese, breaks anywhere. Whatever doesn't fit is cut with an ellipsis.
    public IList<string> Wrap(string text, float maxWidth, float size, bool bold, int maxLines)
    {
        var lines = new List<string>();
        var remaining = text;
        while (lines.Count < maxLines - 1 && Measure(remaining, size, bold) > maxWidth)
        {
            var elements = GetTextElements(remaining);
            var fitting = Math.Max(1, FindFittingCount(elements, maxWidth, size, bold));
            var lastSpace = elements.Take(fitting).ToList().FindLastIndex(string.IsNullOrWhiteSpace);
            var lineLength = lastSpace > 0 ? lastSpace : fitting;

            lines.Add(string.Concat(elements.Take(lineLength)).TrimEnd());
            remaining = string.Concat(elements.Skip(lineLength)).TrimStart();
        }
        lines.Add(Fit(remaining, maxWidth, size, bold));
        return lines;
    }

    private int FindFittingCount(IList<string> elements, float maxWidth, float size, bool bold)
    {
        var low = 0;
        var high = Math.Min(elements.Count, MaxTextElements);
        while (low < high)
        {
            var middle = (low + high + 1) / 2;
            if (Measure(string.Concat(elements.Take(middle)), size, bold) <= maxWidth)
            {
                low = middle;
            }
            else
            {
                high = middle - 1;
            }
        }
        return low;
    }

    private static List<string> GetTextElements(string text)
    {
        var elements = new List<string>();
        var enumerator = StringInfo.GetTextElementEnumerator(text);
        while (enumerator.MoveNext())
        {
            elements.Add(enumerator.GetTextElement());
        }
        return elements;
    }

    private List<Run> GetRuns(string text, bool bold)
    {
        var primary = bold ? _bold : _regular;
        var runs = new List<(Face Face, StringBuilder Text)>();
        foreach (var element in GetTextElements(text ?? string.Empty))
        {
            if (IsUndrawableSymbol(element, primary))
            {
                continue;
            }

            var face = ChooseFace(element, primary, runs.LastOrDefault().Face);
            if (runs.Count > 0 && runs[^1].Face == face)
            {
                runs[^1].Text.Append(element);
            }
            else
            {
                runs.Add((face, new StringBuilder(element)));
            }
        }
        return runs.Select(run => new Run(run.Face, run.Text.ToString())).ToList();
    }

    // Emoji would draw as empty boxes, so they're left out. A letter no font has stays as a box
    // rather than quietly changing someone's name.
    private bool IsUndrawableSymbol(string element, Face primary)
    {
        var first = element.EnumerateRunes().First();
        return !Rune.IsLetter(first)
            && !Rune.IsWhiteSpace(first)
            && !Rune.IsControl(first)
            && FindFace(first.Value, primary) == null;
    }

    // Spaces and punctuation stay with the text around them, so Arabic keeps joining and a
    // Chinese name stays in one font.
    private Face ChooseFace(string element, Face primary, Face previous)
    {
        var first = element.EnumerateRunes().First();
        if (previous != null && !Rune.IsLetter(first) && previous.Contains(first.Value))
        {
            return previous;
        }
        return FindFace(first.Value, primary) ?? primary;
    }

    private Face FindFace(int codePoint, Face primary)
    {
        if (primary.Contains(codePoint))
        {
            return primary;
        }
        return _fallbacks.FirstOrDefault(face => face.Contains(codePoint));
    }

    private float MeasureRun(Run run, float size, bool bold)
    {
        using var font = MakeFont(run.Face, size, bold);
        return run.Face.Shaper.Shape(run.Text, font).Width;
    }

    // The fallback fonts have one weight, so their bold is synthesized.
    private SKFont MakeFont(Face face, float size, bool bold) => new(face.Typeface, size)
    {
        Embolden = bold && face != _bold,
        Subpixel = true,
        Edging = SKFontEdging.Antialias
    };

    private static bool IsRightToLeft(string text)
    {
        foreach (var rune in text.EnumerateRunes())
        {
            if (!Rune.IsLetter(rune))
            {
                continue;
            }
            return rune.Value is (>= 0x0590 and <= 0x08FF) or (>= 0xFB1D and <= 0xFDFF) or (>= 0xFE70 and <= 0xFEFF);
        }
        return false;
    }

    public void Dispose()
    {
        _regular.Dispose();
        _bold.Dispose();
        foreach (var face in _fallbacks)
        {
            face.Dispose();
        }
    }

    private sealed record Run(Face Face, string Text);

    private sealed class Face : IDisposable
    {
        private readonly Lazy<SKTypeface> _typeface;
        private readonly Lazy<SKShaper> _shaper;
        private readonly Lazy<SKFont> _coverage;

        public Face(string path)
        {
            _typeface = new Lazy<SKTypeface>(() => SKTypeface.FromFile(path)
                ?? throw new FileNotFoundException("Share image font not found.", path));
            _shaper = new Lazy<SKShaper>(() => new SKShaper(_typeface.Value));
            _coverage = new Lazy<SKFont>(() => new SKFont(_typeface.Value));
        }

        public SKTypeface Typeface => _typeface.Value;
        public SKShaper Shaper => _shaper.Value;

        public bool Contains(int codePoint) => _coverage.Value.ContainsGlyph(codePoint);

        public void Dispose()
        {
            if (_coverage.IsValueCreated)
            {
                _coverage.Value.Dispose();
            }
            if (_shaper.IsValueCreated)
            {
                _shaper.Value.Dispose();
            }
            if (_typeface.IsValueCreated)
            {
                _typeface.Value.Dispose();
            }
        }
    }
}
