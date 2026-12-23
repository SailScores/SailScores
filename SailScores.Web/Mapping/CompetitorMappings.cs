using SailScores.Core.Mapping;
using SailScores.Web.Models.SailScores;
using Model = SailScores.Core.Model;

namespace SailScores.Web.Mapping;

public static class CompetitorMappings
{
    /// <summary>SeasonStats and the handicap fields are left for the caller.</summary>
    public static CompetitorStatsViewModel ToStatsViewModel(this Model.Competitor source)
    {
        if (source == null)
        {
            return null;
        }

        return new CompetitorStatsViewModel
        {
            Id = source.Id,
            Name = source.Name,
            SailNumber = source.SailNumber,
            BoatName = source.BoatName,
            HomeClubName = source.HomeClubName
        };
    }

    /// <summary>
    /// The deletable and raced-date fields and the custom field values are left for the
    /// caller. BoatClass is the same object.
    /// </summary>
    public static CompetitorIndexViewModel ToIndexViewModel(this Model.Competitor source)
    {
        if (source == null)
        {
            return null;
        }

        return new CompetitorIndexViewModel
        {
            Id = source.Id,
            Name = source.Name,
            SailNumber = source.SailNumber,
            AlternativeSailNumber = source.AlternativeSailNumber,
            BoatName = source.BoatName,
            HomeClubName = source.HomeClubName,
            IsActive = source.IsActive,
            Notes = source.Notes,
            UrlName = source.UrlName,
            Created = source.Created,
            BoatClass = source.BoatClass
        };
    }

    /// <summary>
    /// The competitor with its fleet ids. CustomFieldValues (the view model's own list) is
    /// left empty for the caller; the option lists, history and ratings are too.
    /// </summary>
    public static CompetitorWithOptionsViewModel ToWithOptionsViewModel(this Model.Competitor source)
    {
        if (source == null)
        {
            return null;
        }

        var target = new CompetitorWithOptionsViewModel();
        source.CopyTo(target);
        target.FleetIds = source.Fleets.MapList(x => x.Id);
        // The view model hides the competitor's CustomFieldValues with its own list; the
        // hidden one stays null, as with AutoMapper.
        ((Model.Competitor)target).CustomFieldValues = null;
        target.CustomFieldValues = new List<CompetitorCustomFieldViewModel>();
        return target;
    }

    /// <summary>
    /// A row of the multiple-competitor form. IsActive is true; ClubId, BoatClassId,
    /// AlternativeSailNumber, Notes, Fleets and custom field values are left for the caller.
    /// </summary>
    public static Model.Competitor ToModel(this CompetitorViewModel source)
    {
        if (source == null)
        {
            return null;
        }

        return new Model.Competitor
        {
            Id = source.Id,
            Name = source.Name,
            SailNumber = source.SailNumber,
            BoatName = source.BoatName,
            HomeClubName = source.HomeClubName,
            IsActive = true
        };
    }
}
