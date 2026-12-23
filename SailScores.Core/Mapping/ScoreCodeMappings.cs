using Db = SailScores.Database.Entities;
using Dto = SailScores.Api.Dtos;

namespace SailScores.Core.Mapping;

public static class ScoreCodeMappings
{
    /// <summary>
    /// ClubId is left empty. FormulaValue comes from the decimal column.
    /// </summary>
    public static Model.ScoreCode ToModel(this Db.ScoreCode source)
    {
        if (source == null)
        {
            return null;
        }

        return new Model.ScoreCode
        {
            Id = source.Id,
            ScoringSystemId = source.ScoringSystemId,
            Name = source.Name,
            Description = source.Description,
            Formula = source.Formula,
            FormulaValue = source.FormulaValueDecimal,
            ScoreLike = source.ScoreLike,
            Discardable = source.Discardable,
            CameToStart = source.CameToStart,
            Started = source.Started,
            Finished = source.Finished,
            PreserveResult = source.PreserveResult,
            AdjustOtherScores = source.AdjustOtherScores,
            CountAsParticipation = source.CountAsParticipation,
            IncludeInAverage = source.IncludeInAverage
        };
    }

    public static Db.ScoreCode ToDb(this Model.ScoreCode source)
    {
        if (source == null)
        {
            return null;
        }

        var target = new Db.ScoreCode();
        source.CopyTo(target);
        return target;
    }

    /// <summary>
    /// Copies every value, Id included. FormulaValue goes to the decimal column.
    /// </summary>
    public static void CopyTo(this Model.ScoreCode source, Db.ScoreCode target)
    {
        if (source == null)
        {
            return;
        }

        target.Id = source.Id;
        target.ScoringSystemId = source.ScoringSystemId;
        target.Name = source.Name;
        target.Description = source.Description;
        target.Formula = source.Formula;
        target.FormulaValueDecimal = source.FormulaValue;
        target.ScoreLike = source.ScoreLike;
        target.Discardable = source.Discardable;
        target.CameToStart = source.CameToStart;
        target.Started = source.Started;
        target.Finished = source.Finished;
        target.PreserveResult = source.PreserveResult;
        target.AdjustOtherScores = source.AdjustOtherScores;
        target.CountAsParticipation = source.CountAsParticipation;
        target.IncludeInAverage = source.IncludeInAverage;
    }

    public static Dto.ScoreCodeDto ToDto(this Model.ScoreCode source)
    {
        if (source == null)
        {
            return null;
        }

        return new Dto.ScoreCodeDto
        {
            Id = source.Id,
            ClubId = source.ClubId,
            Name = source.Name,
            Description = source.Description,
            Formula = source.Formula,
            FormulaValue = source.FormulaValue,
            ScoreLike = source.ScoreLike,
            Discardable = source.Discardable,
            CameToStart = source.CameToStart,
            Started = source.Started,
            Finished = source.Finished,
            PreserveResult = source.PreserveResult,
            AdjustOtherScores = source.AdjustOtherScores
        };
    }
}
