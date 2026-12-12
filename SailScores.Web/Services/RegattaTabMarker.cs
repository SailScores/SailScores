using System.Globalization;
using SailScores.Core.Model;

namespace SailScores.Web.Services;

// The short note on the Scorekeeping page's Regattas tab: "Now" while a regatta
// is on, or the start date of the next one within a few weeks.
public static class RegattaTabMarker
{
    public const int UpcomingDays = 30;

    public static string For(IEnumerable<Regatta> regattas, DateTime today, CultureInfo culture = null)
    {
        if (regattas == null)
        {
            return null;
        }
        today = today.Date;
        var dated = regattas.Where(r => r?.StartDate != null).ToList();

        if (dated.Any(r => r.StartDate.Value.Date <= today
                           && today <= (r.EndDate ?? r.StartDate).Value.Date))
        {
            return "Now";
        }

        var next = dated
            .Select(r => r.StartDate.Value.Date)
            .Where(d => d > today && d <= today.AddDays(UpcomingDays))
            .OrderBy(d => d)
            .Cast<DateTime?>()
            .FirstOrDefault();

        // "M" is the culture's month and day pattern, such as "May 14" or "14 May".
        return next == null
            ? null
            : "Next: " + next.Value.ToString("M", culture ?? CultureInfo.CurrentCulture);
    }
}
