using SailScores.Core.Mapping;
using SailScores.Web.Models.SailScores;
using Model = SailScores.Core.Model;

namespace SailScores.Web.Mapping;

public static class ScoringSystemMappings
{
    /// <summary>IsDeletable and PreventDeleteReason are left for the caller.</summary>
    public static ScoringSystemDeleteViewModel ToDeleteViewModel(this Model.ScoringSystem source)
    {
        if (source == null)
        {
            return null;
        }

        var target = new ScoringSystemDeleteViewModel();
        source.CopyTo(target);
        return target;
    }

    /// <summary>The option lists are left for the caller.</summary>
    public static ScoringSystemWithOptionsViewModel ToWithOptionsViewModel(this Model.ScoringSystem source)
    {
        if (source == null)
        {
            return null;
        }

        var target = new ScoringSystemWithOptionsViewModel();
        source.CopyTo(target);
        return target;
    }
}
