using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using Db = SailScores.Database.Entities;
using Dto = SailScores.Api.Dtos;

namespace SailScores.Core.Mapping;

/// <summary>
/// <c>ToModel()</c> converts the club's own fields and its simple children (weather
/// settings, boat classes, handicap system, custom field definitions) and leaves the
/// graph lists (Fleets, Competitors, Seasons, Series, Races, Regattas, ScoringSystems,
/// DefaultScoringSystem) null. <c>ToModelGraph()</c> converts those too, sharing
/// objects across them (see <see cref="GraphMappingContext"/>).
/// </summary>
public static class ClubMappings
{
    public static Model.Club ToModel(this Db.Club source)
    {
        if (source == null)
        {
            return null;
        }

        return new Model.Club
        {
            Id = source.Id,
            Name = source.Name,
            Initials = source.Initials,
            Description = source.Description,
            HomePageDescription = source.HomePageDescription,
            LogoFileId = source.LogoFileId,
            IsHidden = source.IsHidden,
            ShowClubInResults = source.ShowClubInResults,
            ShowResultsInLinkPreviews = source.ShowResultsInLinkPreviews,
            ShowCalendarInNav = source.ShowCalendarInNav,
            Url = source.Url,
            UseAdvancedFeatures = source.UseAdvancedFeatures,
            Features = source.Features,
            AdvancedFeaturesEnabledDate = source.AdvancedFeaturesEnabledDate,
            SubscriptionType = source.SubscriptionType,
            DefaultRaceDateOffset = source.DefaultRaceDateOffset,
            WeatherSettings = source.WeatherSettings.ToModel(),
            Locale = source.Locale,
            DefaultDateFormat = source.DefaultDateFormat,
            BoatClasses = source.BoatClasses.MapList(b => b.ToModel()),
            DefaultScoringSystemId = source.DefaultScoringSystemId,
            DefaultHandicapSystem = source.DefaultHandicapSystem.ToModel(),
            DefaultHandicapSystemId = source.DefaultHandicapSystemId,
            EnableHandicapScoring = source.EnableHandicapScoring,
            EnableAlternativeSailNumbers = source.EnableAlternativeSailNumbers,
            DefaultSeriesResultsTemplateId = source.DefaultSeriesResultsTemplateId,
            DefaultRegattaSeriesResultsTemplateId = source.DefaultRegattaSeriesResultsTemplateId,
            DefaultSummarySeriesResultsTemplateId = source.DefaultSummarySeriesResultsTemplateId,
            EnableCustomCompetitorFields = source.EnableCustomCompetitorFields,
            StatisticsDescription = source.StatisticsDescription,
            CompetitorFieldDefinitions = source.CompetitorFieldDefinitions.MapList(d => d.ToModel())
        };
    }

    /// <summary>Converts the whole loaded graph; see <see cref="GraphMappingContext"/>.</summary>
    public static Model.Club ToModelGraph(this Db.Club source)
    {
        if (source == null)
        {
            return null;
        }

        var context = new GraphMappingContext();
        var result = source.ToModel();
        result.Fleets = source.Fleets.MapList(f => f.ToModelGraph(context));
        result.Competitors = source.Competitors.MapList(c => c.ToModelGraph(context));
        result.Seasons = source.Seasons.MapList(s => s.ToModelGraph(context));
        result.Series = source.Series.MapList(s => s.ToModelGraph(context));
        result.Races = source.Races.MapList(r => r.ToModelGraph(context));
        result.Regattas = source.Regattas.MapList(r => r.ToModelGraph(context));
        result.DefaultScoringSystem = source.DefaultScoringSystem.ToModelGraph(context);
        result.ScoringSystems = source.ScoringSystems.MapList(s => s.ToModelGraph(context));
        return result;
    }

    /// <summary>
    /// Own fields and WeatherSettings (a new row, saved with the club). No lists and
    /// no other navigations: ClubService.SaveNewClub adds the scoring systems itself.
    /// </summary>
    public static Db.Club ToDb(this Model.Club source)
    {
        if (source == null)
        {
            return null;
        }

        return new Db.Club
        {
            Id = source.Id,
            Name = source.Name,
            Initials = source.Initials,
            Description = source.Description,
            HomePageDescription = source.HomePageDescription,
            LogoFileId = source.LogoFileId,
            IsHidden = source.IsHidden,
            ShowClubInResults = source.ShowClubInResults,
            ShowResultsInLinkPreviews = source.ShowResultsInLinkPreviews,
            Url = source.Url,
            Locale = source.Locale,
            DefaultDateFormat = source.DefaultDateFormat,
            UseAdvancedFeatures = source.UseAdvancedFeatures,
            Features = source.Features,
            AdvancedFeaturesEnabledDate = source.AdvancedFeaturesEnabledDate,
            SubscriptionType = source.SubscriptionType,
            ShowCalendarInNav = source.ShowCalendarInNav,
            StatisticsDescription = source.StatisticsDescription,
            WeatherSettings = source.WeatherSettings.ToDb(),
            DefaultScoringSystemId = source.DefaultScoringSystemId,
            DefaultRaceDateOffset = source.DefaultRaceDateOffset,
            DefaultHandicapSystemId = source.DefaultHandicapSystemId,
            EnableHandicapScoring = source.EnableHandicapScoring,
            EnableAlternativeSailNumbers = source.EnableAlternativeSailNumbers,
            EnableCustomCompetitorFields = source.EnableCustomCompetitorFields,
            DefaultSeriesResultsTemplateId = source.DefaultSeriesResultsTemplateId,
            DefaultRegattaSeriesResultsTemplateId = source.DefaultRegattaSeriesResultsTemplateId,
            DefaultSummarySeriesResultsTemplateId = source.DefaultSummarySeriesResultsTemplateId
        };
    }

    /// <summary>For <c>IQueryable.Select</c>: EF translates it to SQL.</summary>
    public static readonly Expression<Func<Db.Club, Model.Summary.ClubSummary>> ToSummary =
        c => new Model.Summary.ClubSummary
        {
            Id = c.Id,
            Name = c.Name,
            Initials = c.Initials,
            Description = c.Description,
            LogoFileId = c.LogoFileId,
            IsHidden = c.IsHidden
        };

    public static Model.WeatherSettings ToModel(this Db.WeatherSettings source)
    {
        if (source == null)
        {
            return null;
        }

        return new Model.WeatherSettings
        {
            Latitude = source.Latitude,
            Longitude = source.Longitude,
            TemperatureUnits = source.TemperatureUnits,
            WindSpeedUnits = source.WindSpeedUnits
        };
    }

    /// <summary>Id is left empty, as AutoMapper left it: EF assigns one for a new row.</summary>
    public static Db.WeatherSettings ToDb(this Model.WeatherSettings source)
    {
        if (source == null)
        {
            return null;
        }

        return new Db.WeatherSettings
        {
            Latitude = source.Latitude,
            Longitude = source.Longitude,
            TemperatureUnits = source.TemperatureUnits,
            WindSpeedUnits = source.WindSpeedUnits
        };
    }

    /// <summary>
    /// Lists become ids. DefaultScoringSystemId is the id of DefaultScoringSystem (empty
    /// when that isn't loaded), not Club.DefaultScoringSystemId.
    /// </summary>
    public static Dto.ClubDto ToDto(this Model.Club source)
    {
        if (source == null)
        {
            return null;
        }

        return new Dto.ClubDto
        {
            Id = source.Id,
            Name = source.Name,
            Initials = source.Initials,
            Description = source.Description,
            IsHidden = source.IsHidden,
            FleetIds = source.Fleets.MapList(x => x.Id),
            CompetitorIds = source.Competitors.MapList(x => x.Id),
            BoatClassIds = source.BoatClasses.MapList(x => x.Id),
            SeasonIds = source.Seasons.MapList(x => x.Id),
            SeriesIds = source.Series.MapList(x => x.Id),
            RaceIds = source.Races.MapList(x => x.Id),
            DefaultScoringSystemId = source.DefaultScoringSystem?.Id ?? Guid.Empty,
            ScoringSystemIds = source.ScoringSystems.MapList(x => x.Id)
        };
    }

    /// <summary>
    /// Own fields; the id lists are not converted. DefaultScoringSystem is a new scoring
    /// system with only its Id set, as AutoMapper made it.
    /// </summary>
    public static Model.Club ToModel(this Dto.ClubDto source)
    {
        if (source == null)
        {
            return null;
        }

        return new Model.Club
        {
            Id = source.Id,
            Name = source.Name,
            Initials = source.Initials,
            Description = source.Description,
            IsHidden = source.IsHidden,
            DefaultScoringSystemId = source.DefaultScoringSystemId,
            DefaultScoringSystem = new Model.ScoringSystem { Id = source.DefaultScoringSystemId }
        };
    }
}
