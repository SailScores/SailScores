using Db = SailScores.Database.Entities;

namespace SailScores.Core.Mapping;

public static class CompetitorStatsMappings
{
    public static Model.PlaceCount ToModel(this Db.CompetitorRankStats source)
    {
        if (source == null)
        {
            return null;
        }

        return new Model.PlaceCount
        {
            Place = source.Place,
            Code = source.Code,
            Count = source.Count
        };
    }

    /// <summary>The corrected (handicap) values are left empty.</summary>
    public static Model.CompetitorSeasonStats ToModel(this Db.CompetitorStatsSummary source)
    {
        if (source == null)
        {
            return null;
        }

        return new Model.CompetitorSeasonStats
        {
            SeasonName = source.SeasonName,
            SeasonUrlName = source.SeasonUrlName,
            SeasonStart = source.SeasonStart,
            SeasonEnd = source.SeasonEnd,
            RaceCount = source.RaceCount,
            AverageFinishRank = source.AverageFinishRank,
            DaysRaced = source.DaysRaced,
            BoatsRacedAgainst = source.BoatsRacedAgainst,
            BoatsBeat = source.BoatsBeat,
            LastRacedDate = source.LastRacedDate
        };
    }
}
