using SailScores.Web.Models.SailScores;
using Db = SailScores.Database.Entities;

namespace SailScores.Web.Mapping;

public static class ClubStatsMappings
{
    public static ClubSeasonStatsViewModel ToViewModel(this Db.ClubSeasonStats source)
    {
        if (source == null)
        {
            return null;
        }

        return new ClubSeasonStatsViewModel
        {
            SeasonName = source.SeasonName,
            SeasonUrlName = source.SeasonUrlName,
            SeasonStart = source.SeasonStart,
            ClassName = source.ClassName,
            RaceCount = source.RaceCount,
            CompetitorsStarted = source.CompetitorsStarted,
            DistinctCompetitorsStarted = source.DistinctCompetitorsStarted,
            DistinctDaysRaced = source.DistinctDaysRaced,
            AverageCompetitorsPerRace = (double?)source.AverageCompetitorsPerRace,
            LastRace = source.LastRace,
            FirstRace = source.FirstRace
        };
    }

    public static AllClubStatsViewModel ToViewModel(this Db.SiteStats source)
    {
        if (source == null)
        {
            return null;
        }

        return new AllClubStatsViewModel
        {
            ClubName = source.ClubName,
            ClubInitials = source.ClubInitials,
            LastRaceDate = source.LastRaceDate,
            LastRaceUpdate = source.LastRaceUpdate,
            RaceCount = source.RaceCount,
            ScoreCount = source.ScoreCount
        };
    }
}
