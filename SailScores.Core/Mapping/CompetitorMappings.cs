using System.Collections.Generic;
using Db = SailScores.Database.Entities;
using Dto = SailScores.Api.Dtos;

namespace SailScores.Core.Mapping;

/// <summary>
/// <c>ToModel()</c> leaves Fleets null. <c>ToModelGraph()</c> also converts the loaded
/// fleets, and through them their competitors (see <see cref="GraphMappingContext"/>).
/// </summary>
public static class CompetitorMappings
{
    /// <summary>
    /// Own fields, BoatClass, ChangeHistory and CustomFieldValues; Fleets is left null.
    /// </summary>
    public static Model.Competitor ToModel(this Db.Competitor source)
    {
        if (source == null)
        {
            return null;
        }

        return new Model.Competitor
        {
            Id = source.Id,
            ClubId = source.ClubId,
            Name = source.Name,
            SailNumber = source.SailNumber,
            AlternativeSailNumber = source.AlternativeSailNumber,
            BoatName = source.BoatName,
            HomeClubName = source.HomeClubName,
            IsActive = source.IsActive ?? true,
            Notes = source.Notes,
            BoatClassId = source.BoatClassId,
            BoatClass = source.BoatClass.ToModel(),
            UrlName = source.UrlName,
            UrlId = source.UrlId,
            Created = source.Created,
            ChangeHistory = source.ChangeHistory.MapList(c => c.ToModel()),
            CustomFieldValues = source.CustomFieldValues.MapList(v => v.ToModel())
        };
    }

    /// <summary>Converts the whole loaded graph; see <see cref="GraphMappingContext"/>.</summary>
    public static Model.Competitor ToModelGraph(this Db.Competitor source)
        => source.ToModelGraph(new GraphMappingContext());

    /// <summary>One graph for the whole list: shared objects stay shared.</summary>
    public static List<Model.Competitor> ToModelGraph(this IEnumerable<Db.Competitor> source)
    {
        var context = new GraphMappingContext();
        return source.MapList(c => c.ToModelGraph(context));
    }

    internal static Model.Competitor ToModelGraph(this Db.Competitor source, GraphMappingContext context)
    {
        if (source == null)
        {
            return null;
        }
        if (context.TryGet(source, out Model.Competitor done))
        {
            return done;
        }

        var result = source.ToModel();
        context.Add(source, result);
        result.Fleets = source.CompetitorFleets.MapList(cf => cf.Fleet.ToModelGraph(context));
        return result;
    }

    /// <summary>
    /// Own fields and BoatClassId. BoatClass, Fleets, ChangeHistory and CustomFieldValues
    /// are not converted: callers save those themselves, and a filled-in BoatClass
    /// would make EF insert a duplicate.
    /// </summary>
    public static Db.Competitor ToDb(this Model.Competitor source)
    {
        if (source == null)
        {
            return null;
        }

        return new Db.Competitor
        {
            Id = source.Id,
            ClubId = source.ClubId,
            Name = source.Name,
            SailNumber = source.SailNumber,
            AlternativeSailNumber = source.AlternativeSailNumber,
            BoatName = source.BoatName,
            HomeClubName = source.HomeClubName,
            IsActive = source.IsActive,
            Notes = source.Notes,
            BoatClassId = source.BoatClassId,
            UrlName = source.UrlName,
            UrlId = source.UrlId,
            Created = source.Created
        };
    }

    public static Model.CompetitorChange ToModel(this Db.CompetitorChange source)
    {
        if (source == null)
        {
            return null;
        }

        return new Model.CompetitorChange
        {
            ChangedBy = source.ChangedBy,
            ChangeTimeStamp = source.ChangeTimeStamp,
            NewValue = source.NewValue,
            Summary = source.Summary
        };
    }

    public static Dto.CompetitorDto ToDto(this Model.Competitor source)
    {
        if (source == null)
        {
            return null;
        }

        return new Dto.CompetitorDto
        {
            Id = source.Id,
            ClubId = source.ClubId,
            Name = source.Name,
            SailNumber = source.SailNumber,
            AlternativeSailNumber = source.AlternativeSailNumber,
            BoatName = source.BoatName,
            HomeClubName = source.HomeClubName,
            Notes = source.Notes,
            IsActive = source.IsActive,
            BoatClassId = source.BoatClassId,
            FleetIds = source.Fleets.MapList(x => x.Id),
            Created = source.Created
        };
    }

    /// <summary>Own fields only: BoatClass and Fleets are left as a new competitor has them.</summary>
    public static Model.Competitor ToModel(this Dto.CompetitorDto source)
    {
        if (source == null)
        {
            return null;
        }

        return new Model.Competitor
        {
            Id = source.Id,
            ClubId = source.ClubId,
            Name = source.Name,
            SailNumber = source.SailNumber,
            AlternativeSailNumber = source.AlternativeSailNumber,
            BoatName = source.BoatName,
            HomeClubName = source.HomeClubName,
            Notes = source.Notes,
            IsActive = source.IsActive,
            BoatClassId = source.BoatClassId,
            Created = source.Created
        };
    }

    /// <summary>
    /// Copies every property onto another Competitor, such as a view model that inherits
    /// from it. Lists are new lists of the same objects (a missing list becomes empty);
    /// BoatClass is the same object.
    /// </summary>
    public static void CopyTo(this Model.Competitor source, Model.Competitor target)
    {
        if (source == null)
        {
            return;
        }

        target.Id = source.Id;
        target.ClubId = source.ClubId;
        target.Name = source.Name;
        target.SailNumber = source.SailNumber;
        target.AlternativeSailNumber = source.AlternativeSailNumber;
        target.BoatName = source.BoatName;
        target.HomeClubName = source.HomeClubName;
        target.IsActive = source.IsActive;
        target.Notes = source.Notes;
        target.BoatClassId = source.BoatClassId;
        target.BoatClass = source.BoatClass;
        target.Fleets = source.Fleets.MapList(x => x);
        target.UrlName = source.UrlName;
        target.UrlId = source.UrlId;
        target.Created = source.Created;
        target.ChangeHistory = source.ChangeHistory.MapList(x => x);
        target.CustomFieldValues = source.CustomFieldValues.MapList(x => x);
    }
}
