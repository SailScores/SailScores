using SailScores.Core.Mapping;
using SailScores.Web.Models.SailScores;
using Model = SailScores.Core.Model;

namespace SailScores.Web.Mapping;

public static class BoatClassMappings
{
    /// <summary>IsDeletable and PreventDeleteReason are left for the caller.</summary>
    public static BoatClassDeleteViewModel ToDeleteViewModel(this Model.BoatClass source)
    {
        if (source == null)
        {
            return null;
        }

        var target = new BoatClassDeleteViewModel();
        source.CopyTo(target);
        return target;
    }
}
