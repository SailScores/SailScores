using SailScores.Web.Models.SailScores;
using Model = SailScores.Core.Model;

namespace SailScores.Web.Mapping;

public static class ScoreCodeMappings
{
    /// <summary>Flags the code leaves unset become false, except IncludeInAverage.</summary>
    public static ScoreCodeWithOptionsViewModel ToWithOptionsViewModel(this Model.ScoreCode source)
    {
        if (source == null)
        {
            return null;
        }

        return new ScoreCodeWithOptionsViewModel
        {
            Id = source.Id,
            ClubId = source.ClubId,
            ScoringSystemId = source.ScoringSystemId,
            Name = source.Name,
            Description = source.Description,
            Formula = source.Formula,
            FormulaValue = source.FormulaValue,
            ScoreLike = source.ScoreLike,
            Discardable = source.Discardable ?? false,
            CameToStart = source.CameToStart ?? false,
            Started = source.Started ?? false,
            Finished = source.Finished ?? false,
            PreserveResult = source.PreserveResult ?? false,
            AdjustOtherScores = source.AdjustOtherScores ?? false,
            CountAsParticipation = source.CountAsParticipation ?? false,
            IncludeInAverage = source.IncludeInAverage
        };
    }

    public static Model.ScoreCode ToModel(this ScoreCodeWithOptionsViewModel source)
    {
        if (source == null)
        {
            return null;
        }

        return new Model.ScoreCode
        {
            Id = source.Id,
            ClubId = source.ClubId,
            ScoringSystemId = source.ScoringSystemId,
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
            AdjustOtherScores = source.AdjustOtherScores,
            CountAsParticipation = source.CountAsParticipation,
            IncludeInAverage = source.IncludeInAverage
        };
    }
}
