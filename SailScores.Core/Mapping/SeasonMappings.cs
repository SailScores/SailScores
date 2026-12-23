using System.Collections.Generic;
using Db = SailScores.Database.Entities;
using Dto = SailScores.Api.Dtos;

namespace SailScores.Core.Mapping;

/// <summary>
/// <c>ToModel()</c> leaves DefaultScoringSystem and Series null. <c>ToModelGraph()</c>
/// converts them too (see <see cref="GraphMappingContext"/>).
/// </summary>
public static class SeasonMappings
{
    /// <summary>Own fields; DefaultScoringSystem and Series are left null.</summary>
    public static Model.Season ToModel(this Db.Season source)
    {
        if (source == null)
        {
            return null;
        }

        return new Model.Season
        {
            Id = source.Id,
            ClubId = source.ClubId,
            Name = source.Name,
            UrlName = source.UrlName,
            Start = source.Start,
            End = source.End,
            DefaultScoringSystemId = source.DefaultScoringSystemId
        };
    }

    /// <summary>Converts the whole loaded graph; see <see cref="GraphMappingContext"/>.</summary>
    public static Model.Season ToModelGraph(this Db.Season source)
        => source.ToModelGraph(new GraphMappingContext());

    /// <summary>One graph for the whole list: shared objects stay shared.</summary>
    public static List<Model.Season> ToModelGraph(this IEnumerable<Db.Season> source)
    {
        var context = new GraphMappingContext();
        return source.MapList(s => s.ToModelGraph(context));
    }

    internal static Model.Season ToModelGraph(this Db.Season source, GraphMappingContext context)
    {
        if (source == null)
        {
            return null;
        }
        if (context.TryGet(source, out Model.Season done))
        {
            return done;
        }

        var result = source.ToModel();
        context.Add(source, result);
        result.DefaultScoringSystem = source.DefaultScoringSystem.ToModelGraph(context);
        result.Series = source.Series.MapList(s => s.ToModelGraph(context));
        return result;
    }

    /// <summary>Own fields and DefaultScoringSystemId; DefaultScoringSystem and Series are left null.</summary>
    public static Db.Season ToDb(this Model.Season source)
    {
        if (source == null)
        {
            return null;
        }

        return new Db.Season
        {
            Id = source.Id,
            ClubId = source.ClubId,
            Name = source.Name,
            UrlName = source.UrlName,
            Start = source.Start,
            End = source.End,
            DefaultScoringSystemId = source.DefaultScoringSystemId
        };
    }

    public static Dto.SeasonDto ToDto(this Model.Season source)
    {
        if (source == null)
        {
            return null;
        }

        return new Dto.SeasonDto
        {
            Id = source.Id,
            ClubId = source.ClubId,
            Name = source.Name,
            UrlName = source.UrlName,
            Start = source.Start,
            End = source.End,
            SeriesIds = source.Series.MapList(x => x.Id)
        };
    }

    /// <summary>Own fields only; Series is left null.</summary>
    public static Model.Season ToModel(this Dto.SeasonDto source)
    {
        if (source == null)
        {
            return null;
        }

        return new Model.Season
        {
            Id = source.Id,
            ClubId = source.ClubId,
            Name = source.Name,
            UrlName = source.UrlName,
            Start = source.Start,
            End = source.End
        };
    }

    /// <summary>
    /// Copies every property onto another Season, such as a view model that inherits from
    /// it. Series is a new list of the same series (a missing list becomes empty);
    /// DefaultScoringSystem is the same object.
    /// </summary>
    public static void CopyTo(this Model.Season source, Model.Season target)
    {
        if (source == null)
        {
            return;
        }

        target.Id = source.Id;
        target.ClubId = source.ClubId;
        target.Name = source.Name;
        target.UrlName = source.UrlName;
        target.Start = source.Start;
        target.End = source.End;
        target.DefaultScoringSystemId = source.DefaultScoringSystemId;
        target.DefaultScoringSystem = source.DefaultScoringSystem;
        target.Series = source.Series.MapList(x => x);
    }
}
