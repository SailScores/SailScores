using SailScores.Core.Model.Summary;
using SailScores.Web.Models.SailScores;

namespace SailScores.Web.Mapping;

public static class ClubSummaryMappings
{
    /// <summary>Only the club's own fields: the lists and permissions are left empty.</summary>
    public static ClubSummaryViewModel ToViewModel(this ClubSummary source)
    {
        if (source == null)
        {
            return null;
        }

        return new ClubSummaryViewModel
        {
            Id = source.Id,
            Name = source.Name,
            Initials = source.Initials,
            Description = source.Description,
            LogoFileId = source.LogoFileId,
            IsHidden = source.IsHidden
        };
    }
}
