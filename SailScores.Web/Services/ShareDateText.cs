using System.Globalization;

namespace SailScores.Web.Services;

// Dates for link previews. Always whole dates, never "yesterday": sites keep the text they
// first read, so it has to stay true as it ages.
public static class ShareDateText
{
    // "5/1/2026", or "5/1/2026 – 5/3/2026" across days, in the club's date format when it has one.
    // Null when there's no start date.
    public static string GetRange(DateOnly? start, DateOnly? end, string dateFormat)
    {
        if (!start.HasValue)
        {
            return null;
        }

        var format = string.IsNullOrWhiteSpace(dateFormat) ? "d" : dateFormat;
        var startText = start.Value.ToString(format, CultureInfo.CurrentCulture);
        if (!end.HasValue || end.Value <= start.Value)
        {
            return startText;
        }
        return $"{startText} – {end.Value.ToString(format, CultureInfo.CurrentCulture)}";
    }

    public static string GetRange(DateTime? start, DateTime? end, string dateFormat) =>
        GetRange(
            start.HasValue ? DateOnly.FromDateTime(start.Value) : null,
            end.HasValue ? DateOnly.FromDateTime(end.Value) : null,
            dateFormat);
}
