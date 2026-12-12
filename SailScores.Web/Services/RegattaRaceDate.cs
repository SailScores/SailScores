namespace SailScores.Web.Services;

// The date a new race in a regatta starts with, on the race form and the round-robin schedule.
public static class RegattaRaceDate
{
    // Today during the regatta, else the day of its last race (IRegattaService.GetLastRaceDateAsync),
    // else its first day. Null without a start date.
    public static DateTime? For(DateTime today, DateTime? start, DateTime? end, DateTime? lastRaceDate)
    {
        if (!start.HasValue)
        {
            return null;
        }
        if (today.Date >= start.Value.Date && today.Date <= (end ?? start).Value.Date)
        {
            return today.Date;
        }
        return (lastRaceDate ?? start).Value.Date;
    }
}
