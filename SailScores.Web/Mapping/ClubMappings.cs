using SailScores.Core.Mapping;
using SailScores.Web.Models.SailScores;
using Model = SailScores.Core.Model;

namespace SailScores.Web.Mapping;

public static class ClubMappings
{
    /// <summary>
    /// The club home page's club: series, races and regattas become summaries; the other
    /// lists are new lists of the same objects. CanEdit and IsClubAdmin are left for the
    /// caller.
    /// </summary>
    public static ClubSummaryViewModel ToSummaryViewModel(this Model.Club source)
    {
        if (source == null)
        {
            return null;
        }

        return new ClubSummaryViewModel
        {
            Id = source.Id,
            Name = source.Name,
            Initials = source.Initials,
            Description = source.Description,
            HomePageDescription = source.HomePageDescription,
            LogoFileId = source.LogoFileId,
            IsHidden = source.IsHidden,
            Url = source.Url,
            Fleets = source.Fleets.MapList(x => x),
            Competitors = source.Competitors.MapList(x => x),
            BoatClasses = source.BoatClasses.MapList(x => x),
            Seasons = source.Seasons.MapList(x => x),
            Series = source.Series.MapList(x => x.ToSummary()),
            Races = source.Races.MapList(x => x.ToSummaryViewModel()),
            Regattas = source.Regattas.MapList(x => x.ToSummaryViewModel()),
            DefaultScoringSystem = source.DefaultScoringSystem,
            ScoringSystems = source.ScoringSystems.MapList(x => x)
        };
    }

    /// <summary>
    /// The club admin page's club: fleets, boat classes, seasons and scoring systems become
    /// delete view models, and weather settings are flattened. The option lists, users,
    /// handicap systems, tips, Locale and the permission flags are left for the caller.
    /// </summary>
    public static AdminViewModel ToAdminViewModel(this Model.Club source)
    {
        if (source == null)
        {
            return null;
        }

        return new AdminViewModel
        {
            Id = source.Id,
            Name = source.Name,
            Initials = source.Initials,
            Url = source.Url,
            Description = source.Description,
            HomePageDescription = source.HomePageDescription,
            LogoFileId = source.LogoFileId,
            IsHidden = source.IsHidden,
            ShowClubInResults = source.ShowClubInResults ?? false,
            ShowResultsInLinkPreviews = source.ShowResultsInLinkPreviews,
            ShowCalendarInNav = source.ShowCalendarInNav ?? false,
            EnableHandicapScoring = source.EnableHandicapScoring,
            EnableAlternativeSailNumbers = source.EnableAlternativeSailNumbers ?? false,
            EnableCustomCompetitorFields = source.EnableCustomCompetitorFields,
            DefaultHandicapSystemId = source.DefaultHandicapSystemId,
            Fleets = source.Fleets.MapList(x => x.ToDeleteViewModel()),
            BoatClasses = source.BoatClasses.MapList(x => x.ToDeleteViewModel()),
            Seasons = source.Seasons.MapList(x => x.ToDeleteViewModel()),
            Series = source.Series.MapList(x => x),
            Regattas = source.Regattas.MapList(x => x),
            DefaultScoringSystemName = source.DefaultScoringSystem?.Name,
            DefaultScoringSystemId = source.DefaultScoringSystemId,
            ScoringSystems = source.ScoringSystems.MapList(x => x.ToDeleteViewModel()),
            Latitude = source.WeatherSettings?.Latitude,
            Longitude = source.WeatherSettings?.Longitude,
            TemperatureUnits = source.WeatherSettings?.TemperatureUnits,
            SpeedUnits = source.WeatherSettings?.WindSpeedUnits,
            DefaultRaceDateOffset = source.DefaultRaceDateOffset,
            DefaultDateFormat = source.DefaultDateFormat,
            DefaultSeriesResultsTemplateId = source.DefaultSeriesResultsTemplateId,
            DefaultRegattaSeriesResultsTemplateId = source.DefaultRegattaSeriesResultsTemplateId
        };
    }

    /// <summary>
    /// The admin page's values for the settings form; RaceCount and LogoFile are left for
    /// the caller. The boat class, season and scoring system lists keep the same items, with
    /// their delete flags.
    /// </summary>
    public static AdminEditViewModel ToEditViewModel(this AdminViewModel source)
    {
        if (source == null)
        {
            return null;
        }

        return new AdminEditViewModel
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
            EnableHandicapScoring = source.EnableHandicapScoring,
            EnableAlternativeSailNumbers = source.EnableAlternativeSailNumbers,
            EnableCustomCompetitorFields = source.EnableCustomCompetitorFields,
            DefaultHandicapSystemId = source.DefaultHandicapSystemId,
            HandicapSystemOptions = source.HandicapSystemOptions.MapList(x => x),
            Url = source.Url,
            BoatClasses = source.BoatClasses.MapList(x => x),
            Seasons = source.Seasons.MapList(x => x),
            ScoringSystems = source.ScoringSystems.MapList(x => x),
            Users = source.Users.MapList(x => x),
            HandicapSystems = source.HandicapSystems.MapList(x => x),
            DefaultScoringSystemName = source.DefaultScoringSystemName,
            DefaultScoringSystemId = source.DefaultScoringSystemId,
            ScoringSystemOptions = source.ScoringSystemOptions.MapList(x => x),
            Latitude = source.Latitude,
            Longitude = source.Longitude,
            TemperatureUnits = source.TemperatureUnits,
            SpeedUnits = source.SpeedUnits,
            SpeedUnitOptions = source.SpeedUnitOptions.MapList(x => x),
            TemperatureUnitOptions = source.TemperatureUnitOptions.MapList(x => x),
            DefaultRaceDateOffset = source.DefaultRaceDateOffset,
            Locale = source.Locale,
            DefaultDateFormat = source.DefaultDateFormat,
            LocaleOptions = source.LocaleOptions.MapList(x => x)
        };
    }

    /// <summary>
    /// The settings form's club. Only the club's own settings: lists, weather settings,
    /// the default systems, Locale and StatisticsDescription are left for the caller.
    /// </summary>
    public static Model.Club ToModel(this AdminEditViewModel source)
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
            EnableHandicapScoring = source.EnableHandicapScoring,
            EnableAlternativeSailNumbers = source.EnableAlternativeSailNumbers,
            EnableCustomCompetitorFields = source.EnableCustomCompetitorFields,
            DefaultHandicapSystemId = source.DefaultHandicapSystemId,
            Url = source.Url,
            DefaultScoringSystemId = source.DefaultScoringSystemId,
            DefaultRaceDateOffset = source.DefaultRaceDateOffset,
            DefaultDateFormat = source.DefaultDateFormat
        };
    }

    /// <summary>
    /// The admin page's club, for saving one setting. The delete view models are put in
    /// the club's lists as they are (each is a fleet, boat class, season or scoring
    /// system); weather settings and the default systems are left null.
    /// </summary>
    public static Model.Club ToModel(this AdminViewModel source)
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
            Url = source.Url,
            Description = source.Description,
            HomePageDescription = source.HomePageDescription,
            LogoFileId = source.LogoFileId,
            IsHidden = source.IsHidden,
            ShowClubInResults = source.ShowClubInResults,
            ShowResultsInLinkPreviews = source.ShowResultsInLinkPreviews,
            ShowCalendarInNav = source.ShowCalendarInNav,
            EnableHandicapScoring = source.EnableHandicapScoring,
            EnableAlternativeSailNumbers = source.EnableAlternativeSailNumbers,
            EnableCustomCompetitorFields = source.EnableCustomCompetitorFields,
            DefaultHandicapSystemId = source.DefaultHandicapSystemId,
            Fleets = source.Fleets.MapList(x => (Model.Fleet)x),
            BoatClasses = source.BoatClasses.MapList(x => (Model.BoatClass)x),
            Seasons = source.Seasons.MapList(x => (Model.Season)x),
            Series = source.Series.MapList(x => x),
            Regattas = source.Regattas.MapList(x => x),
            DefaultScoringSystemId = source.DefaultScoringSystemId,
            ScoringSystems = source.ScoringSystems.MapList(x => (Model.ScoringSystem)x),
            DefaultRaceDateOffset = source.DefaultRaceDateOffset,
            Locale = source.Locale,
            DefaultDateFormat = source.DefaultDateFormat,
            DefaultSeriesResultsTemplateId = source.DefaultSeriesResultsTemplateId,
            DefaultRegattaSeriesResultsTemplateId = source.DefaultRegattaSeriesResultsTemplateId
        };
    }
}
