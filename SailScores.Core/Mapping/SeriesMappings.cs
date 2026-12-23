using System.Collections.Generic;
using System.Linq;
using Db = SailScores.Database.Entities;
using System;
using Dto = SailScores.Api.Dtos;

namespace SailScores.Core.Mapping;

/// <summary>
/// <c>ToModel()</c> leaves Races, Season, ScoringSystem and Fleet null.
/// <c>ToModelGraph()</c> converts them too (see <see cref="GraphMappingContext"/>).
/// Results, FlatResults, Competitors, ParentSeries and RaceSets are filled by SeriesService.
/// </summary>
public static class SeriesMappings
{
    /// <summary>
    /// Own fields, child and parent series ids, HandicapSystem and SeriesResultsTemplate;
    /// Races, Season, ScoringSystem and Fleet are left null.
    /// </summary>
    public static Model.Series ToModel(this Db.Series source)
    {
        if (source == null)
        {
            return null;
        }

        return new Model.Series
        {
            Id = source.Id,
            ClubId = source.ClubId,
            Name = source.Name,
            UrlName = source.UrlName,
            Description = source.Description,
            Type = (Model.SeriesType)(source.Type ?? 0),
            SummaryRollupMode = source.SummaryRollupMode,
            IncludeUnrankedChildScores = source.IncludeUnrankedChildScores ?? false,
            ChildrenSeriesIds = source.ChildLinks.MapList(l => l.ChildSeriesId),
            ParentSeriesIds = source.ParentLinks.MapList(l => l.ParentSeriesId),
            RaceCount = source.RaceCount,
            IsImportantSeries = source.IsImportantSeries ?? false,
            ResultsLocked = source.ResultsLocked ?? false,
            UpdatedDate = source.UpdatedDate,
            UpdatedBy = source.UpdatedBy,
            ScoringSystemId = source.ScoringSystemId,
            HandicapSystemId = source.HandicapSystemId,
            HandicapSystem = source.HandicapSystem.ToModel(),
            TrendOption = source.TrendOption,
            FleetId = source.FleetId,
            UseFullRaceScores = source.UseFullRaceScores,
            PreferAlternativeSailNumbers = source.PreferAlternativeSailNumbers,
            SeriesResultsTemplateId = source.SeriesResultsTemplateId,
            SeriesResultsTemplate = source.SeriesResultsTemplate.ToModel(),
            HideDncDiscards = source.HideDncDiscards ?? false,
            ExcludeFromCompetitorStats = source.ExcludeFromCompetitorStats ?? false,
            DateRestricted = source.DateRestricted,
            EnforcedStartDate = source.EnforcedStartDate,
            EnforcedEndDate = source.EnforcedEndDate,
            StartDate = source.StartDate,
            EndDate = source.EndDate
        };
    }

    /// <summary>Converts the whole loaded graph; see <see cref="GraphMappingContext"/>.</summary>
    public static Model.Series ToModelGraph(this Db.Series source)
        => source.ToModelGraph(new GraphMappingContext());

    /// <summary>One graph for the whole list: shared objects stay shared.</summary>
    public static List<Model.Series> ToModelGraph(this IEnumerable<Db.Series> source)
    {
        var context = new GraphMappingContext();
        return source.MapList(s => s.ToModelGraph(context));
    }

    internal static Model.Series ToModelGraph(this Db.Series source, GraphMappingContext context)
    {
        if (source == null)
        {
            return null;
        }
        if (context.TryGet(source, out Model.Series done))
        {
            return done;
        }

        var result = source.ToModel();
        context.Add(source, result);
        result.Races = source.RaceSeries.MapList(rs => rs.Race.ToModelGraph(context));
        result.Season = source.Season.ToModelGraph(context);
        result.ScoringSystem = source.ScoringSystem.ToModelGraph(context);
        result.Fleet = source.Fleet.ToModelGraph(context);
        return result;
    }

    /// <summary>
    /// Own fields and foreign-key ids. Races, Season, child links and the navigations
    /// are not converted: the season id is a shadow property, so DbObjectBuilder sets
    /// Season to the tracked season and adds the races and links itself.
    /// </summary>
    public static Db.Series ToDb(this Model.Series source)
    {
        if (source == null)
        {
            return null;
        }

        return new Db.Series
        {
            Id = source.Id,
            ClubId = source.ClubId,
            Name = source.Name,
            UrlName = source.UrlName,
            Description = source.Description,
            Type = (Db.SeriesType)source.Type,
            IsImportantSeries = source.IsImportantSeries,
            ResultsLocked = source.ResultsLocked,
            UpdatedDate = source.UpdatedDate,
            UpdatedBy = source.UpdatedBy,
            ScoringSystemId = source.ScoringSystemId,
            HandicapSystemId = source.HandicapSystemId,
            TrendOption = source.TrendOption,
            FleetId = source.FleetId,
            UseFullRaceScores = source.UseFullRaceScores,
            PreferAlternativeSailNumbers = source.PreferAlternativeSailNumbers,
            SeriesResultsTemplateId = source.SeriesResultsTemplateId,
            ExcludeFromCompetitorStats = source.ExcludeFromCompetitorStats,
            HideDncDiscards = source.HideDncDiscards,
            SummaryRollupMode = source.SummaryRollupMode,
            IncludeUnrankedChildScores = source.IncludeUnrankedChildScores,
            RaceCount = source.RaceCount,
            DateRestricted = source.DateRestricted,
            EnforcedStartDate = source.EnforcedStartDate,
            EnforcedEndDate = source.EnforcedEndDate,
            StartDate = source.StartDate,
            EndDate = source.EndDate
        };
    }

    /// <summary>SeasonId is the id of Season (empty when that isn't loaded).</summary>
    public static Dto.SeriesDto ToDto(this Model.Series source)
    {
        if (source == null)
        {
            return null;
        }

        return new Dto.SeriesDto
        {
            Id = source.Id,
            ClubId = source.ClubId,
            Name = source.Name,
            UrlName = source.UrlName,
            Description = source.Description,
            RaceIds = source.Races.MapList(x => x.Id),
            SeasonId = source.Season?.Id ?? Guid.Empty,
            IsImportantSeries = source.IsImportantSeries,
            ResultsLocked = source.ResultsLocked,
            UpdatedDate = source.UpdatedDate,
            UpdatedBy = source.UpdatedBy,
            TrendOption = source.TrendOption
        };
    }

    /// <summary>
    /// Own fields; RaceIds are not converted. Season is a new season with only its Id
    /// set, as AutoMapper made it.
    /// </summary>
    public static Model.Series ToModel(this Dto.SeriesDto source)
    {
        if (source == null)
        {
            return null;
        }

        return new Model.Series
        {
            Id = source.Id,
            ClubId = source.ClubId,
            Name = source.Name,
            UrlName = source.UrlName,
            Description = source.Description,
            Season = new Model.Season { Id = source.SeasonId },
            IsImportantSeries = source.IsImportantSeries ?? false,
            ResultsLocked = source.ResultsLocked ?? false,
            UpdatedDate = source.UpdatedDate,
            UpdatedBy = source.UpdatedBy,
            TrendOption = source.TrendOption
        };
    }

    /// <summary>
    /// Copies every property onto another Series, such as a view model that inherits from
    /// it. Lists are new lists of the same objects (a missing list becomes empty); other
    /// linked objects, such as Season and Results, are the same objects.
    /// </summary>
    public static void CopyTo(this Model.Series source, Model.Series target)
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
        target.Type = source.Type;
        target.SummaryRollupMode = source.SummaryRollupMode;
        target.IncludeUnrankedChildScores = source.IncludeUnrankedChildScores;
        target.ChildrenSeriesIds = source.ChildrenSeriesIds.MapList(x => x);
        target.ParentSeriesIds = source.ParentSeriesIds.MapList(x => x);
        target.ParentSeries = source.ParentSeries.MapList(x => x);
        target.Races = source.Races.MapList(x => x);
        target.RaceSets = source.RaceSets.MapList(x => x);
        target.RaceCount = source.RaceCount;
        target.Season = source.Season;
        target.Results = source.Results;
        target.Competitors = source.Competitors.MapList(x => x);
        target.FlatResults = source.FlatResults;
        target.IsImportantSeries = source.IsImportantSeries;
        target.ResultsLocked = source.ResultsLocked;
        target.UpdatedDate = source.UpdatedDate;
        target.UpdatedBy = source.UpdatedBy;
        target.ScoringSystemId = source.ScoringSystemId;
        target.ScoringSystem = source.ScoringSystem;
        target.HandicapSystemId = source.HandicapSystemId;
        target.HandicapSystem = source.HandicapSystem;
        target.TrendOption = source.TrendOption;
        target.FleetId = source.FleetId;
        target.Fleet = source.Fleet;
        target.UseFullRaceScores = source.UseFullRaceScores;
        target.PreferAlternativeSailNumbers = source.PreferAlternativeSailNumbers;
        target.SeriesResultsTemplateId = source.SeriesResultsTemplateId;
        target.SeriesResultsTemplate = source.SeriesResultsTemplate;
        target.HideDncDiscards = source.HideDncDiscards;
        target.ExcludeFromCompetitorStats = source.ExcludeFromCompetitorStats;
        target.DateRestricted = source.DateRestricted;
        target.EnforcedStartDate = source.EnforcedStartDate;
        target.EnforcedEndDate = source.EnforcedEndDate;
        target.StartDate = source.StartDate;
        target.EndDate = source.EndDate;
    }
}
