using System.Collections.Generic;
using Db = SailScores.Database.Entities;
using Dto = SailScores.Api.Dtos;

namespace SailScores.Core.Mapping;

/// <summary>
/// <c>ToModel()</c> leaves Race and Competitor null. <c>ToModelGraph()</c> also converts
/// the loaded Race (see <see cref="GraphMappingContext"/>); Competitor stays null, as it
/// did with AutoMapper: SeriesService attaches the series' competitors itself.
/// </summary>
public static class ScoreMappings
{
    public static Model.Score ToModel(this Db.Score source)
    {
        if (source == null)
        {
            return null;
        }

        return new Model.Score
        {
            Id = source.Id,
            CompetitorId = source.CompetitorId,
            RaceId = source.RaceId,
            Place = source.Place,
            Code = source.Code,
            CodePoints = source.CodePoints,
            FinishTime = source.FinishTime,
            ElapsedTime = source.ElapsedTime
        };
    }

    /// <summary>Converts the whole loaded graph; see <see cref="GraphMappingContext"/>.</summary>
    public static Model.Score ToModelGraph(this Db.Score source)
        => source.ToModelGraph(new GraphMappingContext());

    /// <summary>One graph for the whole list: shared objects stay shared.</summary>
    public static List<Model.Score> ToModelGraph(this IEnumerable<Db.Score> source)
    {
        var context = new GraphMappingContext();
        return source.MapList(s => s.ToModelGraph(context));
    }

    internal static Model.Score ToModelGraph(this Db.Score source, GraphMappingContext context)
    {
        if (source == null)
        {
            return null;
        }
        if (context.TryGet(source, out Model.Score done))
        {
            return done;
        }

        var result = source.ToModel();
        context.Add(source, result);
        result.Race = source.Race.ToModelGraph(context);
        return result;
    }

    /// <summary>Ids only: Race and Competitor are left null.</summary>
    public static Db.Score ToDb(this Model.Score source)
    {
        if (source == null)
        {
            return null;
        }

        return new Db.Score
        {
            Id = source.Id,
            CompetitorId = source.CompetitorId,
            RaceId = source.RaceId,
            Place = source.Place,
            Code = source.Code,
            CodePoints = source.CodePoints,
            FinishTime = source.FinishTime,
            ElapsedTime = source.ElapsedTime
        };
    }

    public static Dto.ScoreDto ToDto(this Model.Score source)
    {
        if (source == null)
        {
            return null;
        }

        return new Dto.ScoreDto
        {
            Id = source.Id,
            CompetitorId = source.CompetitorId,
            RaceId = source.RaceId,
            Place = source.Place,
            Code = source.Code,
            CodePoints = source.CodePoints,
            FinishTime = source.FinishTime,
            ElapsedTime = source.ElapsedTime
        };
    }

    /// <summary>Competitor and Race are left null.</summary>
    public static Model.Score ToModel(this Dto.ScoreDto source)
    {
        if (source == null)
        {
            return null;
        }

        return new Model.Score
        {
            Id = source.Id,
            CompetitorId = source.CompetitorId,
            RaceId = source.RaceId,
            Place = source.Place,
            Code = source.Code,
            CodePoints = source.CodePoints,
            FinishTime = source.FinishTime,
            ElapsedTime = source.ElapsedTime
        };
    }
}
