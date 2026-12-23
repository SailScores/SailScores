using System.Collections.Generic;
using Db = SailScores.Database.Entities;
using Dto = SailScores.Api.Dtos;

namespace SailScores.Core.Mapping;

/// <summary>
/// <c>ToModel()</c> leaves Competitors null. <c>ToModelGraph()</c> also converts the
/// loaded competitors, and through them their fleets (see <see cref="GraphMappingContext"/>).
/// Series, Regatta and RegattaId have no database counterpart and stay null.
/// </summary>
public static class FleetMappings
{
    /// <summary>Own fields, BoatClasses and DefaultHandicapSystem; Competitors is left null.</summary>
    public static Model.Fleet ToModel(this Db.Fleet source)
    {
        if (source == null)
        {
            return null;
        }

        return new Model.Fleet
        {
            Id = source.Id,
            ClubId = source.ClubId,
            ShortName = source.ShortName,
            Name = source.Name,
            NickName = source.NickName,
            Description = source.Description,
            IsActive = source.IsActive ?? true,
            FleetType = source.FleetType,
            BoatClasses = source.FleetBoatClasses.MapList(fbc => fbc.BoatClass.ToModel()),
            DefaultHandicapSystemId = source.DefaultHandicapSystemId,
            DefaultHandicapSystem = source.DefaultHandicapSystem.ToModel()
        };
    }

    /// <summary>Converts the whole loaded graph; see <see cref="GraphMappingContext"/>.</summary>
    public static Model.Fleet ToModelGraph(this Db.Fleet source)
        => source.ToModelGraph(new GraphMappingContext());

    /// <summary>One graph for the whole list: shared objects stay shared.</summary>
    public static List<Model.Fleet> ToModelGraph(this IEnumerable<Db.Fleet> source)
    {
        var context = new GraphMappingContext();
        return source.MapList(f => f.ToModelGraph(context));
    }

    internal static Model.Fleet ToModelGraph(this Db.Fleet source, GraphMappingContext context)
    {
        if (source == null)
        {
            return null;
        }
        if (context.TryGet(source, out Model.Fleet done))
        {
            return done;
        }

        var result = source.ToModel();
        context.Add(source, result);
        result.Competitors = source.CompetitorFleets.MapList(cf => cf.Competitor.ToModelGraph(context));
        return result;
    }

    /// <summary>
    /// Own fields and DefaultHandicapSystemId. BoatClasses and Competitors are not
    /// converted: FleetService saves the memberships itself.
    /// </summary>
    public static Db.Fleet ToDb(this Model.Fleet source)
    {
        if (source == null)
        {
            return null;
        }

        return new Db.Fleet
        {
            Id = source.Id,
            ClubId = source.ClubId,
            ShortName = source.ShortName,
            Name = source.Name,
            NickName = source.NickName,
            Description = source.Description,
            IsActive = source.IsActive,
            FleetType = source.FleetType,
            DefaultHandicapSystemId = source.DefaultHandicapSystemId
        };
    }

    public static Dto.FleetDto ToDto(this Model.Fleet source)
    {
        if (source == null)
        {
            return null;
        }

        return new Dto.FleetDto
        {
            Id = source.Id,
            ClubId = source.ClubId,
            ShortName = source.ShortName,
            Name = source.Name,
            Description = source.Description,
            FleetType = source.FleetType,
            BoatClassIds = source.BoatClasses.MapList(x => x.Id),
            CompetitorIds = source.Competitors.MapList(x => x.Id)
        };
    }

    /// <summary>Own fields only: the id lists are not converted.</summary>
    public static Model.Fleet ToModel(this Dto.FleetDto source)
    {
        if (source == null)
        {
            return null;
        }

        return new Model.Fleet
        {
            Id = source.Id,
            ClubId = source.ClubId,
            ShortName = source.ShortName,
            Name = source.Name,
            Description = source.Description,
            FleetType = source.FleetType
        };
    }

    /// <summary>
    /// Copies every property onto another Fleet, such as a view model that inherits from
    /// it. Lists are new lists of the same objects (a missing list becomes empty); other
    /// linked objects are the same objects, not copies.
    /// </summary>
    public static void CopyTo(this Model.Fleet source, Model.Fleet target)
    {
        if (source == null)
        {
            return;
        }

        target.Id = source.Id;
        target.ClubId = source.ClubId;
        target.ShortName = source.ShortName;
        target.Name = source.Name;
        target.NickName = source.NickName;
        target.Description = source.Description;
        target.IsActive = source.IsActive;
        target.FleetType = source.FleetType;
        target.BoatClasses = source.BoatClasses.MapList(x => x);
        target.Competitors = source.Competitors.MapList(x => x);
        target.Series = source.Series.MapList(x => x);
        target.Regatta = source.Regatta;
        target.RegattaId = source.RegattaId;
        target.DefaultHandicapSystem = source.DefaultHandicapSystem;
        target.DefaultHandicapSystemId = source.DefaultHandicapSystemId;
    }
}
