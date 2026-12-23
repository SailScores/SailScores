using SailScores.Web.Models.SailScores;
using Model = SailScores.Core.Model;

namespace SailScores.Web.Mapping;

public static class HandicapSystemMappings
{
    /// <summary>ParentSystemName is left for the caller.</summary>
    public static HandicapSystemSummary ToSummary(this Model.HandicapSystem source)
    {
        if (source == null)
        {
            return null;
        }

        return new HandicapSystemSummary
        {
            Id = source.Id,
            Name = source.Name,
            SystemType = source.SystemType,
            Description = source.Description,
            ParentSystemId = source.ParentSystemId
        };
    }
}
