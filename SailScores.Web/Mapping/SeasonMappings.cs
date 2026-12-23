using SailScores.Core.Mapping;
using SailScores.Web.Models.SailScores;
using Model = SailScores.Core.Model;

namespace SailScores.Web.Mapping;

public static class SeasonMappings
{
    /// <summary>IsDeletable and PreventDeleteReason are left for the caller.</summary>
    public static SeasonDeleteViewModel ToDeleteViewModel(this Model.Season source)
    {
        if (source == null)
        {
            return null;
        }

        var target = new SeasonDeleteViewModel();
        source.CopyTo(target);
        return target;
    }
}
