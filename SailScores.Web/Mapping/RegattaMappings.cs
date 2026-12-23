using SailScores.Core.Mapping;
using SailScores.Web.Models.SailScores;
using Model = SailScores.Core.Model;

namespace SailScores.Web.Mapping;

public static class RegattaMappings
{
    /// <summary>
    /// Fleets and Series become summaries; Season is the same object. ClubInitials,
    /// ClubName and ClubLogoFileId are left for the caller.
    /// </summary>
    public static RegattaSummaryViewModel ToSummaryViewModel(this Model.Regatta source)
    {
        if (source == null)
        {
            return null;
        }

        return new RegattaSummaryViewModel
        {
            Id = source.Id,
            ClubId = source.ClubId,
            Name = source.Name,
            UrlName = source.UrlName,
            Description = source.Description,
            Fleets = source.Fleets.MapList(x => x.ToSummary()),
            Season = source.Season,
            StartDate = source.StartDate,
            EndDate = source.EndDate,
            UpdatedDate = source.UpdatedDate,
            Series = source.Series.MapList(x => x.ToSummary())
        };
    }

    /// <summary>
    /// The regatta with its season's id (empty when Season isn't loaded).
    /// RegattaResultsTemplate is left for the caller.
    /// </summary>
    public static RegattaViewModel ToViewModel(this Model.Regatta source)
    {
        if (source == null)
        {
            return null;
        }

        var target = new RegattaViewModel();
        source.CopyTo(target);
        target.SeasonId = source.Season?.Id ?? Guid.Empty;
        return target;
    }

    /// <summary>
    /// The regatta with its season's id (empty when Season isn't loaded) and fleet ids. The
    /// option lists are left for the caller.
    /// </summary>
    public static RegattaWithOptionsViewModel ToWithOptionsViewModel(this Model.Regatta source)
    {
        if (source == null)
        {
            return null;
        }

        var target = new RegattaWithOptionsViewModel();
        source.CopyTo(target);
        target.SeasonId = source.Season?.Id ?? Guid.Empty;
        target.FleetIds = source.Fleets.MapList(x => x.Id);
        return target;
    }
}
