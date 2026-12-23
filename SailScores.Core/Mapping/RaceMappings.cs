using System.Collections.Generic;
using Db = SailScores.Database.Entities;
using System;
using Dto = SailScores.Api.Dtos;

namespace SailScores.Core.Mapping;

/// <summary>
/// <c>ToModel()</c> leaves Fleet, Scores and Series null. <c>ToModelGraph()</c> converts
/// them too (see <see cref="GraphMappingContext"/>): each score's Race is then this race,
/// which scoring relies on. Season is never converted; RaceService sets it.
/// </summary>
public static class RaceMappings
{
    /// <summary>Own fields and Weather; Fleet, Scores and Series are left null.</summary>
    public static Model.Race ToModel(this Db.Race source)
    {
        if (source == null)
        {
            return null;
        }

        return new Model.Race
        {
            Id = source.Id,
            ClubId = source.ClubId,
            Name = source.Name,
            Date = source.Date,
            Order = source.Order,
            Description = source.Description,
            TrackingUrl = source.TrackingUrl,
            State = source.State,
            Weather = source.Weather.ToModel(),
            UpdatedDate = source.UpdatedDate,
            UpdatedBy = source.UpdatedBy,
            StartTime = source.StartTime,
            TrackTimes = source.TrackTimes,
            CourseDistance = source.CourseDistance,
            PhrfTotB = source.PhrfTotB,
            RaceSetId = source.RaceSetId,
            StartName = source.StartName,
            StartRank = source.StartRank
        };
    }

    /// <summary>Converts the whole loaded graph; see <see cref="GraphMappingContext"/>.</summary>
    public static Model.Race ToModelGraph(this Db.Race source)
        => source.ToModelGraph(new GraphMappingContext());

    /// <summary>One graph for the whole list: shared objects stay shared.</summary>
    public static List<Model.Race> ToModelGraph(this IEnumerable<Db.Race> source)
    {
        var context = new GraphMappingContext();
        return source.MapList(r => r.ToModelGraph(context));
    }

    internal static Model.Race ToModelGraph(this Db.Race source, GraphMappingContext context)
    {
        if (source == null)
        {
            return null;
        }
        if (context.TryGet(source, out Model.Race done))
        {
            return done;
        }

        var result = source.ToModel();
        context.Add(source, result);
        result.Fleet = source.Fleet.ToModelGraph(context);
        result.Scores = source.Scores.MapList(s => s.ToModelGraph(context));
        result.Series = source.SeriesRaces.MapList(sr => sr.Series.ToModelGraph(context));
        return result;
    }

    /// <summary>
    /// Own fields and Weather (a new row, saved with the race). Fleet, Scores and Series
    /// are not converted: the race's fleet id is a shadow property, so the caller sets
    /// Fleet to the tracked fleet, and adds the scores and series links itself.
    /// </summary>
    public static Db.Race ToDb(this Model.Race source)
    {
        if (source == null)
        {
            return null;
        }

        return new Db.Race
        {
            Id = source.Id,
            ClubId = source.ClubId,
            Name = source.Name,
            Date = source.Date,
            State = source.State,
            Order = source.Order,
            Description = source.Description,
            TrackingUrl = source.TrackingUrl,
            UpdatedDate = source.UpdatedDate,
            UpdatedBy = source.UpdatedBy,
            Weather = source.Weather.ToDb(),
            StartTime = source.StartTime,
            TrackTimes = source.TrackTimes,
            CourseDistance = source.CourseDistance,
            PhrfTotB = source.PhrfTotB,
            RaceSetId = source.RaceSetId,
            StartName = source.StartName,
            StartRank = source.StartRank
        };
    }

    /// <summary>
    /// FleetId is the id of Fleet (empty when that isn't loaded); RegattaId is left null.
    /// </summary>
    public static Dto.RaceDto ToDto(this Model.Race source)
    {
        if (source == null)
        {
            return null;
        }

        return new Dto.RaceDto
        {
            Id = source.Id,
            ClubId = source.ClubId,
            Name = source.Name,
            Date = source.Date,
            Order = source.Order,
            Description = source.Description,
            TrackingUrl = source.TrackingUrl,
            FleetId = source.Fleet?.Id ?? Guid.Empty,
            ScoreIds = source.Scores.MapList(x => x.Id),
            Scores = source.Scores.MapList(x => x.ToDto()),
            SeriesIds = source.Series.MapList(x => x.Id),
            State = source.State ?? default,
            Weather = source.Weather.ToDto(),
            UpdatedDate = source.UpdatedDate,
            UpdatedBy = source.UpdatedBy,
            StartTime = source.StartTime,
            TrackTimes = source.TrackTimes,
            CourseDistance = source.CourseDistance,
            PhrfTotB = source.PhrfTotB
        };
    }
}
