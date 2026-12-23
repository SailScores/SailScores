using System.Collections.Generic;
using Db = SailScores.Database.Entities;

namespace SailScores.Core.Mapping;

/// <summary>
/// <c>ToModel()</c> leaves Series, Fleets, Season and ScoringSystem null.
/// <c>ToModelGraph()</c> converts them too (see <see cref="GraphMappingContext"/>).
/// Documents is filled by RegattaService.
/// </summary>
public static class RegattaMappings
{
    /// <summary>Own fields and Announcements; Series, Fleets, Season and ScoringSystem are left null.</summary>
    public static Model.Regatta ToModel(this Db.Regatta source)
    {
        if (source == null)
        {
            return null;
        }

        return new Model.Regatta
        {
            Id = source.Id,
            ClubId = source.ClubId,
            Name = source.Name,
            UrlName = source.UrlName,
            Description = source.Description,
            Url = source.Url,
            UpdatedDate = source.UpdatedDate,
            HideFromFrontPage = source.HideFromFrontPage ?? false,
            HideFromClubHomePage = source.HideFromClubHomePage ?? false,
            StartDate = source.StartDate,
            EndDate = source.EndDate,
            ScoringSystemId = source.ScoringSystemId,
            PreferAlternateSailNumbers = source.PreferAlternateSailNumbers ?? false,
            Announcements = source.Announcements.MapList(a => a.ToModel())
        };
    }

    /// <summary>Converts the whole loaded graph; see <see cref="GraphMappingContext"/>.</summary>
    public static Model.Regatta ToModelGraph(this Db.Regatta source)
        => source.ToModelGraph(new GraphMappingContext());

    /// <summary>One graph for the whole list: shared objects stay shared.</summary>
    public static List<Model.Regatta> ToModelGraph(this IEnumerable<Db.Regatta> source)
    {
        var context = new GraphMappingContext();
        return source.MapList(r => r.ToModelGraph(context));
    }

    internal static Model.Regatta ToModelGraph(this Db.Regatta source, GraphMappingContext context)
    {
        if (source == null)
        {
            return null;
        }

        var result = source.ToModel();
        result.Series = source.RegattaSeries.MapList(rs => rs.Series.ToModelGraph(context));
        result.Season = source.Season.ToModelGraph(context);
        result.Fleets = source.RegattaFleet.MapList(rf => rf.Fleet.ToModelGraph(context));
        result.ScoringSystem = source.ScoringSystem.ToModelGraph(context);
        return result;
    }

    /// <summary>
    /// Own fields and ScoringSystemId. Series, Fleets, Season and Announcements are not
    /// converted: the season id is a shadow property, so DbObjectBuilder sets Season to
    /// the tracked season and adds the series and fleet links itself.
    /// </summary>
    public static Db.Regatta ToDb(this Model.Regatta source)
    {
        if (source == null)
        {
            return null;
        }

        return new Db.Regatta
        {
            Id = source.Id,
            ClubId = source.ClubId,
            Name = source.Name,
            UrlName = source.UrlName,
            Description = source.Description,
            Url = source.Url,
            StartDate = source.StartDate,
            EndDate = source.EndDate,
            UpdatedDate = source.UpdatedDate,
            ScoringSystemId = source.ScoringSystemId,
            PreferAlternateSailNumbers = source.PreferAlternateSailNumbers,
            HideFromFrontPage = source.HideFromFrontPage,
            HideFromClubHomePage = source.HideFromClubHomePage
        };
    }

    /// <summary>
    /// Copies every property onto another Regatta, such as a view model that inherits from
    /// it. Lists are new lists of the same objects (a missing list becomes empty); Season
    /// and ScoringSystem are the same objects.
    /// </summary>
    public static void CopyTo(this Model.Regatta source, Model.Regatta target)
    {
        if (source == null)
        {
            return;
        }

        target.Id = source.Id;
        target.ClubId = source.ClubId;
        target.Name = source.Name;
        target.UrlName = source.UrlName;
        target.Description = source.Description;
        target.Url = source.Url;
        target.Series = source.Series.MapList(x => x);
        target.Season = source.Season;
        target.Fleets = source.Fleets.MapList(x => x);
        target.UpdatedDate = source.UpdatedDate;
        target.HideFromFrontPage = source.HideFromFrontPage;
        target.HideFromClubHomePage = source.HideFromClubHomePage;
        target.StartDate = source.StartDate;
        target.EndDate = source.EndDate;
        target.ScoringSystemId = source.ScoringSystemId;
        target.ScoringSystem = source.ScoringSystem;
        target.PreferAlternateSailNumbers = source.PreferAlternateSailNumbers;
        target.Announcements = source.Announcements.MapList(x => x);
        target.Documents = source.Documents.MapList(x => x);
    }
}
