using SailScores.Api.Dtos;
using SailScores.Web.Models.SailScores;
using Model = SailScores.Core.Model;

namespace SailScores.Web.Mapping;

public static class ScoreMappings
{
    /// <summary>
    /// CodePointsString shows CodePoints in the current culture with up to two decimals,
    /// or is empty. ScoreCode is left null; Competitor and Race are the same objects.
    /// </summary>
    public static ScoreViewModel ToViewModel(this Model.Score source)
    {
        if (source == null)
        {
            return null;
        }

        return new ScoreViewModel
        {
            Id = source.Id,
            Competitor = source.Competitor,
            CompetitorId = source.CompetitorId,
            Race = source.Race,
            RaceId = source.RaceId,
            Place = source.Place,
            Code = source.Code,
            CodePoints = source.CodePoints,
            CodePointsString = source.CodePoints.HasValue
                ? source.CodePoints.Value.ToString("0.##", CultureInfo.CurrentCulture)
                : String.Empty,
            FinishTime = source.FinishTime,
            ElapsedTime = source.ElapsedTime,
            CorrectedTime = source.CorrectedTime,
            HandicapValue = source.HandicapValue
        };
    }

    /// <summary>
    /// CodePoints is read from CodePointsString (see <see cref="ParseDecimal"/>), not from
    /// CodePoints.
    /// </summary>
    public static Model.Score ToModel(this ScoreViewModel source)
    {
        if (source == null)
        {
            return null;
        }

        return new Model.Score
        {
            Id = source.Id,
            Competitor = source.Competitor,
            CompetitorId = source.CompetitorId,
            Race = source.Race,
            RaceId = source.RaceId,
            Place = source.Place,
            Code = source.Code,
            CodePoints = ParseDecimal(source.CodePointsString),
            FinishTime = source.FinishTime,
            ElapsedTime = source.ElapsedTime,
            CorrectedTime = source.CorrectedTime,
            HandicapValue = source.HandicapValue
        };
    }

    /// <summary>CodePoints is read from CodePointsString, as in <see cref="ToModel"/>.</summary>
    public static ScoreDto ToDto(this ScoreViewModel source)
    {
        if (source == null)
        {
            return null;
        }

        return new ScoreDto
        {
            Id = source.Id,
            CompetitorId = source.CompetitorId,
            RaceId = source.RaceId,
            Place = source.Place,
            Code = source.Code,
            CodePoints = ParseDecimal(source.CodePointsString),
            FinishTime = source.FinishTime,
            ElapsedTime = source.ElapsedTime
        };
    }

    /// <summary>CodePointsString is left null.</summary>
    public static ScoreViewModel ToViewModel(this ScoreDto source)
    {
        if (source == null)
        {
            return null;
        }

        return new ScoreViewModel
        {
            Id = source.Id,
            CompetitorId = source.CompetitorId,
            RaceId = source.RaceId,
            Place = source.Place,
            Code = source.Code,
            CodePoints = source.CodePoints,
            FinishTime = source.FinishTime,
            ElapsedTime = source.ElapsedTime
        };
    }

    /// <summary>
    /// The current culture first, then the invariant culture; null when neither reads it.
    /// </summary>
    public static decimal? ParseDecimal(string decimalString)
    {
        if (Decimal.TryParse(decimalString, out var output))
        {
            return output;
        }
        if (Decimal.TryParse(decimalString, NumberStyles.Any, CultureInfo.InvariantCulture, out output))
        {
            return output;
        }
        return null;
    }
}
