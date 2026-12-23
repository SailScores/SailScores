using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using SailScores.Api.Dtos;
using SailScores.Core.Mapping;
using SailScores.Core.Model.OpenWeatherMap;
using SailScores.Core.Model.Summary;
using SailScores.Web.Mapping;
using SailScores.Web.Models.SailScores;
using Xunit;
using Db = SailScores.Database.Entities;
using Dto = SailScores.Api.Dtos;
using Model = SailScores.Core.Model;

namespace SailScores.Test.Unit.Mapping.Coverage;

/// <summary>
/// Every conversion in SailScores.Core/Mapping and SailScores.Web/Mapping, run on a source
/// with every property filled. A target property left empty fails the test unless the case
/// lists it: when a property is added to a model, add it to the conversion, or to the list
/// if the conversion leaves it for the caller. A listed property that is filled fails too,
/// so the lists stay true. The filled source never holds an object of its own type, so a
/// link to the same type (ParentSystem, ParentSeries) is empty and listed.
/// </summary>
public class MappingCoverageTests
{
    public static readonly IReadOnlyList<MappingCase> Cases = new List<MappingCase>
    {
        // Core: leaf types
        MappingCase.Of<Db.Weather, Model.Weather>("ToModel", s => s.ToModel()),
        MappingCase.Of<Model.Weather, Db.Weather>("ToDb", s => s.ToDb()),
        MappingCase.Of<WeatherDto, Db.Weather>("ToDb", s => s.ToDb(), "CreatedDate", "Id"),
        MappingCase.Of<CurrentWeatherResponse, Model.Weather>("ToModel", s => s.ToModel(),
            "Id", "TemperatureString", "WindDirectionString", "WindGustString", "WindSpeedString"),
        MappingCase.Of<Db.Announcement, Model.Announcement>("ToModel", s => s.ToModel()),
        MappingCase.Of<Model.Announcement, Db.Announcement>("ToDb", s => s.ToDb()),
        MappingCase.Of<Db.SystemAlert, Model.SystemAlert>("ToModel", s => s.ToModel()),
        MappingCase.Of<Db.Supporter, Model.Supporter>("ToModel", s => s.ToModel()),
        MappingCase.Of<Model.Supporter, Db.Supporter>("ToDb", s => s.ToDb()),
        MappingCase.Of<Db.Document, Model.Document>("ToModel", s => s.ToModel()),
        MappingCase.Of<Model.Document, Db.Document>("ToDb", s => s.ToDb()),
        MappingCase.Of<Db.ClubRequest, Model.ClubRequest>("ToModel", s => s.ToModel()),
        MappingCase.Of<Model.ClubRequest, Db.ClubRequest>("ToDb", s => s.ToDb()),
        MappingCase.Of<Db.HandicapSystem, Model.HandicapSystem>("ToModel", s => s.ToModel()),
        MappingCase.Of<Model.HandicapSystem, Db.HandicapSystem>("ToDb", s => s.ToDb(),
            "CompetitorHandicaps", "DefaultForClubs", "DefaultForFleets", "DefaultForSeries", "ParentSystem"),
        MappingCase.Of<Db.CompetitorHandicap, Model.CompetitorHandicap>("ToModel", s => s.ToModel(),
            "Competitor"),
        MappingCase.Of<Model.CompetitorHandicap, Db.CompetitorHandicap>("ToDb", s => s.ToDb(),
            "Competitor", "HandicapSystem"),
        MappingCase.Of<Db.ClassHandicap, Model.ClassHandicap>("ToModel", s => s.ToModel(), "BoatClass"),
        MappingCase.Of<Model.ClassHandicap, Db.ClassHandicap>("ToDb", s => s.ToDb(),
            "BoatClass", "HandicapSystem"),
        MappingCase.Of<Db.BoatClass, Model.BoatClass>("ToModel", s => s.ToModel(), "Club"),
        MappingCase.Of<Model.BoatClass, Db.BoatClass>("ToDb", s => s.ToDb()),
        MappingCase.Of<Db.ScoreCode, Model.ScoreCode>("ToModel", s => s.ToModel(), "ClubId"),
        MappingCase.Of<Model.ScoreCode, Db.ScoreCode>("ToDb", s => s.ToDb()),
        MappingCase.Of<Db.CompetitorRankStats, Model.PlaceCount>("ToModel", s => s.ToModel()),
        MappingCase.Of<Db.CompetitorStatsSummary, Model.CompetitorSeasonStats>("ToModel", s => s.ToModel()),
        MappingCase.Of<Db.CompetitorFieldDefinition, Model.CompetitorFieldDefinition>("ToModel", s => s.ToModel()),
        MappingCase.Of<Model.CompetitorFieldDefinition, Db.CompetitorFieldDefinition>("ToDb", s => s.ToDb(),
            "Club", "TemplateFields", "Values"),
        MappingCase.Of<Db.CompetitorFieldValue, Model.CompetitorFieldValue>("ToModel", s => s.ToModel()),
        MappingCase.Of<Model.CompetitorFieldValue, Db.CompetitorFieldValue>("ToDb", s => s.ToDb(),
            "Competitor", "FieldDefinition"),
        MappingCase.Of<Db.SeriesResultsTemplate, Model.SeriesResultsTemplate>("ToModel", s => s.ToModel()),
        MappingCase.Of<Db.SeriesResultsTemplateCustomField, Model.SeriesResultsTemplateCustomField>(
            "ToModel", s => s.ToModel()),
        MappingCase.Copy<WeatherDto, Db.Weather>((s, t) => s.CopyTo(t), "CreatedDate", "Id"),
        MappingCase.Copy<Model.Supporter, Db.Supporter>((s, t) => s.CopyTo(t)),
        MappingCase.Copy<Model.ScoreCode, Db.ScoreCode>((s, t) => s.CopyTo(t)),
        MappingCase.Copy<Model.CompetitorFieldDefinition, Db.CompetitorFieldDefinition>((s, t) => s.CopyTo(t),
            "Club", "TemplateFields", "Values"),
        MappingCase.Copy<Model.CompetitorFieldValue, Db.CompetitorFieldValue>((s, t) => s.CopyTo(t),
            "Competitor", "FieldDefinition"),

        // Core: linked types
        MappingCase.Of<Db.Score, Model.Score>("ToModel", s => s.ToModel(),
            "Competitor", "CorrectedTime", "HandicapValue", "PresetScoreValue", "Race"),
        MappingCase.Of<Db.Competitor, Model.Competitor>("ToModel", s => s.ToModel(), "Fleets"),
        MappingCase.Of<Db.Fleet, Model.Fleet>("ToModel", s => s.ToModel(),
            "Competitors", "Regatta", "RegattaId", "Series"),
        MappingCase.Of<Db.Race, Model.Race>("ToModel", s => s.ToModel(),
            "CompetitorIdsDiscardedInChild", "Fleet", "IsSeriesSummary", "Scores", "Season", "Series",
            "SourceChildSeriesId"),
        MappingCase.Of<Db.Series, Model.Series>("ToModel", s => s.ToModel(),
            "Competitors", "FlatResults", "Fleet", "ParentSeries", "RaceSets", "Races", "Results",
            "ScoringSystem", "Season"),
        MappingCase.Of<Db.Season, Model.Season>("ToModel", s => s.ToModel(),
            "DefaultScoringSystem", "Series"),
        MappingCase.Of<Db.ScoringSystem, Model.ScoringSystem>("ToModel", s => s.ToModel(),
            "EffectiveDiscardMethod", "InheritedScoreCodeGroups", "InheritedScoreCodes", "ParentSystem"),
        MappingCase.Of<Db.Regatta, Model.Regatta>("ToModel", s => s.ToModel(),
            "Documents", "Fleets", "ScoringSystem", "Season", "Series"),
        MappingCase.Of<Db.Club, Model.Club>("ToModel", s => s.ToModel(),
            "Competitors", "DefaultScoringSystem", "Fleets", "Races", "Regattas", "ScoringSystems", "Seasons",
            "Series"),
        MappingCase.Of<Db.CompetitorChange, Model.CompetitorChange>("ToModel", s => s.ToModel()),
        MappingCase.Of<Db.ScoreCodeGroup, Model.ScoreCodeGroup>("ToModel", s => s.ToModel()),
        MappingCase.Of<Db.WeatherSettings, Model.WeatherSettings>("ToModel", s => s.ToModel()),
        MappingCase.Of<Db.Score, Model.Score>("ToModelGraph", s => s.ToModelGraph(),
            "Competitor", "CorrectedTime", "HandicapValue", "PresetScoreValue"),
        MappingCase.Of<Db.Competitor, Model.Competitor>("ToModelGraph", s => s.ToModelGraph()),
        MappingCase.Of<Db.Fleet, Model.Fleet>("ToModelGraph", s => s.ToModelGraph(),
            "Regatta", "RegattaId", "Series"),
        MappingCase.Of<Db.Race, Model.Race>("ToModelGraph", s => s.ToModelGraph(),
            "CompetitorIdsDiscardedInChild", "IsSeriesSummary", "Season", "SourceChildSeriesId"),
        MappingCase.Of<Db.Series, Model.Series>("ToModelGraph", s => s.ToModelGraph(),
            "Competitors", "FlatResults", "ParentSeries", "RaceSets", "Results"),
        MappingCase.Of<Db.Season, Model.Season>("ToModelGraph", s => s.ToModelGraph()),
        MappingCase.Of<Db.ScoringSystem, Model.ScoringSystem>("ToModelGraph", s => s.ToModelGraph(),
            "EffectiveDiscardMethod", "InheritedScoreCodeGroups", "InheritedScoreCodes", "ParentSystem"),
        MappingCase.Of<Db.Regatta, Model.Regatta>("ToModelGraph", s => s.ToModelGraph(), "Documents"),
        MappingCase.Of<Db.Club, Model.Club>("ToModelGraph", s => s.ToModelGraph()),
        MappingCase.Of<List<Db.Race>, List<Model.Race>>("ToModelGraph", s => s.ToModelGraph(),
            "CompetitorIdsDiscardedInChild", "IsSeriesSummary", "Season", "SourceChildSeriesId"),
        MappingCase.Of<List<Db.Competitor>, List<Model.Competitor>>("ToModelGraph", s => s.ToModelGraph()),
        MappingCase.Of<List<Db.Fleet>, List<Model.Fleet>>("ToModelGraph", s => s.ToModelGraph(),
            "Regatta", "RegattaId", "Series"),
        MappingCase.Of<List<Db.Regatta>, List<Model.Regatta>>("ToModelGraph", s => s.ToModelGraph(),
            "Documents"),
        MappingCase.Of<List<Db.Score>, List<Model.Score>>("ToModelGraph", s => s.ToModelGraph(),
            "Competitor", "CorrectedTime", "HandicapValue", "PresetScoreValue"),
        MappingCase.Of<List<Db.ScoringSystem>, List<Model.ScoringSystem>>("ToModelGraph", s => s.ToModelGraph(),
            "EffectiveDiscardMethod", "InheritedScoreCodeGroups", "InheritedScoreCodes", "ParentSystem"),
        MappingCase.Of<List<Db.Season>, List<Model.Season>>("ToModelGraph", s => s.ToModelGraph()),
        MappingCase.Of<List<Db.Series>, List<Model.Series>>("ToModelGraph", s => s.ToModelGraph(),
            "Competitors", "FlatResults", "ParentSeries", "RaceSets", "Results"),
        MappingCase.Of<Model.Score, Db.Score>("ToDb", s => s.ToDb(), "Competitor", "Race", "RaceSetPlace"),
        MappingCase.Of<Model.Competitor, Db.Competitor>("ToDb", s => s.ToDb(),
            "BoatClass", "ChangeHistory", "CompetitorFleets", "CustomFieldValues", "Handicaps", "Scores"),
        MappingCase.Of<Model.Fleet, Db.Fleet>("ToDb", s => s.ToDb(),
            "CompetitorFleets", "DefaultHandicapSystem", "FleetBoatClasses", "IsHidden"),
        MappingCase.Of<Model.Race, Db.Race>("ToDb", s => s.ToDb(),
            "Fleet", "Flight", "RaceSet", "Scores", "SeriesRaces"),
        MappingCase.Of<Model.Series, Db.Series>("ToDb", s => s.ToDb(),
            "ChildLinks", "Fleet", "HandicapSystem", "ParentLinks", "RaceSeries", "RaceSets", "ScoringSystem",
            "Season", "SeriesResultsTemplate"),
        MappingCase.Of<Model.Season, Db.Season>("ToDb", s => s.ToDb(), "DefaultScoringSystem", "Series"),
        MappingCase.Of<Model.ScoringSystem, Db.ScoringSystem>("ToDb", s => s.ToDb(),
            "CalculatorType", "ClubAccess", "DefaultForClubs", "IsRestrictedToClubs", "IsSiteDefault",
            "ParentSystem", "ScoreCodeGroups", "ScoreCodes", "Settings"),
        MappingCase.Of<Model.Regatta, Db.Regatta>("ToDb", s => s.ToDb(),
            "Announcements", "RegattaFleet", "RegattaSeries", "ScoringSystem", "Season", "Teams"),
        MappingCase.Of<Model.Club, Db.Club>("ToDb", s => s.ToDb(),
            "BoatClasses", "ClubSequences", "CompetitorFieldDefinitions", "Competitors",
            "DefaultHandicapSystem", "DefaultScoringSystem", "Fleets", "Races", "Regattas", "ScoringSystems",
            "Seasons", "Series", "SeriesResultsTemplates"),
        MappingCase.Of<Model.ScoreCodeGroup, Db.ScoreCodeGroup>("ToDb", s => s.ToDb(), "ScoringSystem"),
        MappingCase.Of<Model.WeatherSettings, Db.WeatherSettings>("ToDb", s => s.ToDb(), "Id"),

        // Core: API DTOs
        MappingCase.Of<Model.BoatClass, Dto.BoatClassDto>("ToDto", s => s.ToDto()),
        MappingCase.Of<Model.Club, Dto.ClubDto>("ToDto", s => s.ToDto()),
        MappingCase.Of<ClubSummary, Dto.ClubDto>("ToDto", s => s.ToDto(),
            "BoatClassIds", "CompetitorIds", "DefaultScoringSystemId", "FleetIds", "RaceIds",
            "ScoringSystemIds", "SeasonIds", "SeriesIds"),
        MappingCase.Of<Model.Competitor, Dto.CompetitorDto>("ToDto", s => s.ToDto()),
        MappingCase.Of<Model.Fleet, Dto.FleetDto>("ToDto", s => s.ToDto()),
        MappingCase.Of<Model.Race, Dto.RaceDto>("ToDto", s => s.ToDto(), "RegattaId"),
        MappingCase.Of<Model.ScoreCode, Dto.ScoreCodeDto>("ToDto", s => s.ToDto()),
        MappingCase.Of<Model.Score, Dto.ScoreDto>("ToDto", s => s.ToDto()),
        MappingCase.Of<Model.Season, Dto.SeasonDto>("ToDto", s => s.ToDto()),
        MappingCase.Of<Model.Series, Dto.SeriesDto>("ToDto", s => s.ToDto()),
        MappingCase.Of<Model.Weather, Dto.WeatherDto>("ToDto", s => s.ToDto()),
        MappingCase.Of<Dto.BoatClassDto, Model.BoatClass>("ToModel", s => s.ToModel(), "Club"),
        MappingCase.Of<Dto.ClubDto, Model.Club>("ToModel", s => s.ToModel(),
            "AdvancedFeaturesEnabledDate", "BoatClasses", "CompetitorFieldDefinitions", "Competitors",
            "DefaultDateFormat", "DefaultHandicapSystem", "DefaultHandicapSystemId", "DefaultRaceDateOffset",
            "DefaultRegattaSeriesResultsTemplateId", "DefaultSeriesResultsTemplateId",
            "DefaultSummarySeriesResultsTemplateId", "EnableAlternativeSailNumbers",
            "EnableCustomCompetitorFields", "EnableHandicapScoring", "Features", "Fleets",
            "HomePageDescription", "Locale", "LogoFileId", "Races", "Regattas", "ScoringSystems", "Seasons",
            "Series", "ShowCalendarInNav", "ShowClubInResults", "StatisticsDescription", "SubscriptionType",
            "Url", "UseAdvancedFeatures", "WeatherSettings"),
        MappingCase.Of<Dto.CompetitorDto, Model.Competitor>("ToModel", s => s.ToModel(),
            "BoatClass", "ChangeHistory", "CustomFieldValues", "Fleets", "UrlId", "UrlName"),
        MappingCase.Of<Dto.FleetDto, Model.Fleet>("ToModel", s => s.ToModel(),
            "BoatClasses", "Competitors", "DefaultHandicapSystem", "DefaultHandicapSystemId", "IsActive",
            "NickName", "Regatta", "RegattaId", "Series"),
        MappingCase.Of<Dto.ScoreDto, Model.Score>("ToModel", s => s.ToModel(),
            "Competitor", "CorrectedTime", "HandicapValue", "PresetScoreValue", "Race"),
        MappingCase.Of<Dto.SeasonDto, Model.Season>("ToModel", s => s.ToModel(),
            "DefaultScoringSystem", "DefaultScoringSystemId", "Series"),
        MappingCase.Of<Dto.SeriesDto, Model.Series>("ToModel", s => s.ToModel(),
            "ChildrenSeriesIds", "Competitors", "DateRestricted", "EndDate", "EnforcedEndDate",
            "EnforcedStartDate", "ExcludeFromCompetitorStats", "FlatResults", "Fleet", "FleetId",
            "HandicapSystem", "HandicapSystemId", "HideDncDiscards", "IncludeUnrankedChildScores",
            "ParentSeries", "ParentSeriesIds", "PreferAlternativeSailNumbers", "RaceCount", "RaceSets",
            "Races", "Results", "ScoringSystem", "ScoringSystemId", "SeriesResultsTemplate",
            "SeriesResultsTemplateId", "StartDate", "SummaryRollupMode", "Type", "UseFullRaceScores"),

        // Web: simple view models
        MappingCase.Of<Model.BoatClass, BoatClassDeleteViewModel>("ToDeleteViewModel", s => s.ToDeleteViewModel(),
            "IsDeletable", "PreventDeleteReason"),
        MappingCase.Of<Model.Fleet, FleetDeleteViewModel>("ToDeleteViewModel", s => s.ToDeleteViewModel(),
            "IsDeletable", "PreventDeleteReason"),
        MappingCase.Of<Model.Season, SeasonDeleteViewModel>("ToDeleteViewModel", s => s.ToDeleteViewModel(),
            "IsDeletable", "PreventDeleteReason"),
        MappingCase.Of<Model.ScoringSystem, ScoringSystemDeleteViewModel>(
            "ToDeleteViewModel", s => s.ToDeleteViewModel(),
            "IsDeletable", "ParentSystem", "PreventDeleteReason"),
        MappingCase.Of<Db.ClubSeasonStats, ClubSeasonStatsViewModel>("ToViewModel", s => s.ToViewModel()),
        MappingCase.Of<Db.SiteStats, AllClubStatsViewModel>("ToViewModel", s => s.ToViewModel()),
        MappingCase.Of<Model.Competitor, CompetitorStatsViewModel>("ToStatsViewModel", s => s.ToStatsViewModel(),
            "ClubHasDefaultHandicapSystem", "ClubHasHandicapScoring", "CompetitorHasRatingForDefaultSystem",
            "HandicapSystemName"),
        MappingCase.Of<Model.Competitor, CompetitorIndexViewModel>("ToIndexViewModel", s => s.ToIndexViewModel(),
            "HighlyVisibleCustomFieldValues"),
        MappingCase.Of<Model.Fleet, FleetColumn>("ToFleetColumn", s => s.ToFleetColumn(), "RegattaIds"),
        MappingCase.Of<Model.Supporter, SupporterViewModel>("ToViewModel", s => s.ToViewModel()),
        MappingCase.Of<Model.Supporter, SupporterWithOptionsViewModel>(
            "ToWithOptionsViewModel", s => s.ToWithOptionsViewModel(),
            "ClubOptions", "LogoFile"),
        MappingCase.Of<SupporterWithOptionsViewModel, Model.Supporter>("ToModel", s => s.ToModel()),
        MappingCase.Of<Model.ClubRequest, ClubRequestViewModel>("ToViewModel", s => s.ToViewModel()),
        MappingCase.Of<Model.ClubRequest, ClubRequestWithOptionsViewModel>(
            "ToWithOptionsViewModel", s => s.ToWithOptionsViewModel(),
            "ClubOptions"),
        MappingCase.Of<ClubRequestViewModel, Model.ClubRequest>("ToModel", s => s.ToModel(), "Complete"),
        MappingCase.Of<AccountAndClubRequestViewModel, Model.ClubRequest>("ToModel", s => s.ToModel(),
            "Complete"),
        MappingCase.Of<Model.Document, DocumentWithOptions>("ToWithOptions", s => s.ToWithOptions(),
            "File", "TimeOffset"),
        MappingCase.Of<Model.HandicapSystem, HandicapSystemSummary>("ToSummary", s => s.ToSummary(),
            "ParentSystemName"),
        MappingCase.Of<ClubSummary, ClubSummaryViewModel>("ToViewModel", s => s.ToViewModel(),
            "BoatClasses", "CanEdit", "Competitors", "DefaultScoringSystem", "Fleets", "HomePageDescription",
            "IsClubAdmin", "Races", "Regattas", "ScoringSystems", "Seasons", "Series", "Url"),

        // Web: fleets, competitors, series and scoring
        MappingCase.Of<Model.Fleet, FleetSummary>("ToSummary", s => s.ToSummary(), "Series"),
        MappingCase.Of<Model.Fleet, FleetWithOptionsViewModel>(
            "ToWithOptionsViewModel", s => s.ToWithOptionsViewModel(),
            "BoatClassOptions", "CompetitorBoatClassOptions", "CompetitorOptions", "FleetFilterOptions",
            "IsShrs", "IsTeamRacing", "SuggestedFullName"),
        MappingCase.Of<FleetWithOptionsViewModel, Model.Fleet>("ToModel", s => s.ToModel(),
            "DefaultHandicapSystem", "DefaultHandicapSystemId", "Regatta", "Series"),
        MappingCase.Of<Model.Regatta, RegattaSummaryViewModel>("ToSummaryViewModel", s => s.ToSummaryViewModel(),
            "ClubInitials", "ClubLogoFileId", "ClubName"),
        MappingCase.Of<Model.Competitor, CompetitorWithOptionsViewModel>(
            "ToWithOptionsViewModel", s => s.ToWithOptionsViewModel(),
            "BoatClassOptions", "ClassHandicapRatings", "CombinedHistory", "Competitor.CustomFieldValues",
            "CustomFieldValues", "FleetOptions", "HandicapRatings", "NewNote"),
        MappingCase.Of<CompetitorViewModel, Model.Competitor>("ToModel", s => s.ToModel(),
            "AlternativeSailNumber", "BoatClass", "BoatClassId", "ChangeHistory", "ClubId", "Created",
            "CustomFieldValues", "Fleets", "Notes", "UrlId", "UrlName"),
        MappingCase.Of<Model.Series, SeriesSummary>("ToSummary", s => s.ToSummary()),
        MappingCase.Of<Model.Series, SeriesWithOptionsViewModel>(
            "ToWithOptionsViewModel", s => s.ToWithOptionsViewModel(),
            "ConfirmHeatsAsRaces", "FleetOptions", "HandicapSystemOptions", "ParentSeries",
            "ScoringSystemOptions", "SeasonOptions", "SeriesOptions", "SummarySeriesOptions",
            "TemplateOptions"),
        MappingCase.Of<Model.ScoringSystem, ScoringSystemWithOptionsViewModel>(
            "ToWithOptionsViewModel", s => s.ToWithOptionsViewModel(),
            "ParentSystem", "ParentSystemOptions", "ScoreCodeOptions"),
        MappingCase.Of<Model.ScoreCode, ScoreCodeWithOptionsViewModel>(
            "ToWithOptionsViewModel", s => s.ToWithOptionsViewModel()),
        MappingCase.Of<ScoreCodeWithOptionsViewModel, Model.ScoreCode>("ToModel", s => s.ToModel()),
        MappingCase.Of<Model.Score, ScoreViewModel>("ToViewModel", s => s.ToViewModel(), "ScoreCode"),
        MappingCase.Of<ScoreViewModel, Model.Score>("ToModel", s => s.ToModel(),
            "CodePoints", "PresetScoreValue"),
        MappingCase.Of<ScoreViewModel, ScoreDto>("ToDto", s => s.ToDto(), "CodePoints"),
        MappingCase.Of<ScoreDto, ScoreViewModel>("ToViewModel", s => s.ToViewModel(),
            "CodePointsString", "Competitor", "CorrectedTime", "HandicapValue", "Race", "ScoreCode"),
        // Core: copies onto view models that inherit a Core model
        MappingCase.Copy<Model.BoatClass, Model.BoatClass>((s, t) => s.CopyTo(t)),
        MappingCase.Copy<Model.Competitor, Model.Competitor>((s, t) => s.CopyTo(t)),
        MappingCase.Copy<Model.Document, Model.Document>((s, t) => s.CopyTo(t)),
        MappingCase.Copy<Model.Fleet, Model.Fleet>((s, t) => s.CopyTo(t)),
        MappingCase.Copy<Model.Regatta, Model.Regatta>((s, t) => s.CopyTo(t)),
        MappingCase.Copy<Model.ScoringSystem, Model.ScoringSystem>((s, t) => s.CopyTo(t), "ParentSystem"),
        MappingCase.Copy<Model.Season, Model.Season>((s, t) => s.CopyTo(t)),
        MappingCase.Copy<Model.Series, Model.Series>((s, t) => s.CopyTo(t), "ParentSeries"),

        // Web: races, regattas, clubs and admin
        MappingCase.Of<Model.Race, RaceViewModel>("ToViewModel", s => s.ToViewModel(),
            "CorrectedTimeNote", "Regatta", "ShowCorrectedTime", "ShownPhrfTotB", "Weather"),
        MappingCase.Of<RaceViewModel, RaceWithOptionsViewModel>(
            "ToWithOptionsViewModel", s => s.ToWithOptionsViewModel(),
            "ClubInitials", "CompetitorBoatClassOptions", "CompetitorOptions", "DefaultRaceDateOffset",
            "EnableAlternativeSailNumbers", "EnableHandicapScoring", "FleetOptions", "Flight", "Heat",
            "InitialOrder", "NeedsLocalDate", "PortTeamId", "PreviousRaceFleetId", "PreviousRaceId",
            "RaceViewModel.Regatta", "Regatta", "RegattaDateOptions", "ScoreCodeOptions", "SeriesOptions",
            "StageSeriesId", "StarboardTeamId", "TeamRace", "Tips", "UseAdvancedFeatures",
            "WeatherIconOptions", "ShowPhrfTotB", "DefaultPhrfTotB"),
        MappingCase.Of<RaceWithOptionsViewModel, Model.Race>("ToModel", s => s.ToModel(),
            "CompetitorIdsDiscardedInChild", "IsSeriesSummary", "SourceChildSeriesId", "Weather"),
        MappingCase.Of<RaceViewModel, RaceDto>("ToDto", s => s.ToDto(), "Weather"),
        MappingCase.Of<RaceWithOptionsViewModel, RaceDto>("ToDto", s => s.ToDto(), "Weather"),
        MappingCase.Of<Model.Race, RaceSummaryViewModel>("ToSummaryViewModel", s => s.ToSummaryViewModel(),
            "ExcludeFromCompStats", "Weather"),
        MappingCase.Of<Model.Regatta, RegattaViewModel>("ToViewModel", s => s.ToViewModel(),
            "RegattaResultsTemplate"),
        MappingCase.Of<Model.Regatta, RegattaWithOptionsViewModel>(
            "ToWithOptionsViewModel", s => s.ToWithOptionsViewModel(),
            "ConfirmHeatsAsRaces", "ScoringSystemOptions", "SeasonOptions"),
        MappingCase.Of<Model.Club, ClubSummaryViewModel>("ToSummaryViewModel", s => s.ToSummaryViewModel(),
            "CanEdit", "IsClubAdmin"),
        MappingCase.Of<Model.Club, AdminViewModel>("ToAdminViewModel", s => s.ToAdminViewModel(),
            "CanEditSeries", "HandicapSystemOptions", "HandicapSystems", "HasRaces", "IsClubAdmin", "Locale",
            "LocaleOptions", "ScoringSystemOptions", "SeasonTip", "SpeedUnitOptions",
            "TemperatureUnitOptions", "Tips", "Users"),
        MappingCase.Of<AdminViewModel, AdminEditViewModel>("ToEditViewModel", s => s.ToEditViewModel(),
            "LogoFile", "RaceCount"),
        MappingCase.Of<AdminEditViewModel, Model.Club>("ToModel", s => s.ToModel(),
            "AdvancedFeaturesEnabledDate", "BoatClasses", "CompetitorFieldDefinitions", "Competitors",
            "DefaultHandicapSystem", "DefaultRegattaSeriesResultsTemplateId", "DefaultScoringSystem",
            "DefaultSeriesResultsTemplateId", "DefaultSummarySeriesResultsTemplateId", "Features", "Fleets",
            "Locale", "Races", "Regattas", "ScoringSystems", "Seasons", "Series", "StatisticsDescription",
            "SubscriptionType", "UseAdvancedFeatures", "WeatherSettings"),
        MappingCase.Of<AdminViewModel, Model.Club>("ToModel", s => s.ToModel(),
            "AdvancedFeaturesEnabledDate", "CompetitorFieldDefinitions", "Competitors",
            "DefaultHandicapSystem", "DefaultScoringSystem", "DefaultSummarySeriesResultsTemplateId",
            "Features", "Races", "StatisticsDescription", "SubscriptionType", "UseAdvancedFeatures",
            "WeatherSettings"),
        MappingCase.Copy<RaceViewModel, RaceViewModel>((s, t) => s.CopyTo(t)),
    };

    public static TheoryData<string> CaseNames => new(Cases.Select(c => c.Name));

    private static MappingCase Case(string name) => Cases.Single(c => c.Name == name);

    [Theory]
    [MemberData(nameof(CaseNames))]
    public void Conversion_FilledSource_FillsEveryPropertyNotListed(string name)
    {
        var mappingCase = Case(name);

        var empty = MappingCase.FindEmpty(mappingCase.ConvertFilled());

        var unexpected = empty.Except(mappingCase.LeftEmpty).ToList();
        var nowFilled = mappingCase.LeftEmpty.Except(empty).ToList();
        Assert.True(unexpected.Count == 0 && nowFilled.Count == 0,
            $"{name}:\n  left empty, not listed: {string.Join(", ", unexpected)}"
            + $"\n  listed, but filled: {string.Join(", ", nowFilled)}"
            + $"\n  list now: \"{string.Join("\", \"", empty)}\"");
    }

    [Theory]
    [MemberData(nameof(CaseNames))]
    public void Conversion_NullCollections_DoesNotThrow(string name)
    {
        Assert.NotNull(Case(name).ConvertWithNullCollections());
    }

    [Fact]
    public void EveryConversionMethod_HasACase()
    {
        var missing = ConversionMethods()
            .Where(m => !Cases.Any(c => Covers(c, m)))
            .Select(Describe)
            .ToList();

        Assert.True(missing.Count == 0, "No coverage case for:\n  " + string.Join("\n  ", missing));
    }

    [Fact]
    public void EveryConversionMethod_NullSource_ReturnsNullOrEmpty()
    {
        var failures = new List<string>();
        foreach (var method in ConversionMethods())
        {
            var parameters = method.GetParameters();
            var args = new object[parameters.Length];
            if (method.Name == "CopyTo")
            {
                args[1] = Activator.CreateInstance(parameters[1].ParameterType);
            }

            try
            {
                var result = method.Invoke(null, args);
                if (result != null && !(result is IEnumerable e && !e.Cast<object>().Any()))
                {
                    failures.Add($"{Describe(method)} returned {result}");
                }
            }
            catch (TargetInvocationException ex)
            {
                failures.Add($"{Describe(method)} threw {ex.InnerException?.GetType().Name}");
            }
        }

        Assert.True(failures.Count == 0, string.Join("\n", failures));
    }

    private static IEnumerable<MethodInfo> ConversionMethods()
        => new[] { typeof(MappingHelpers).Assembly, typeof(SailScores.Web.Mapping.RaceMappings).Assembly }
            .SelectMany(a => a.GetTypes())
            .Where(t => t.IsClass && t.IsAbstract && t.IsSealed && t.IsPublic
                && t.Namespace is "SailScores.Core.Mapping" or "SailScores.Web.Mapping")
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Static))
            .Where(m => m.IsDefined(typeof(System.Runtime.CompilerServices.ExtensionAttribute), false)
                && (m.Name == "CopyTo"
                    || (m.Name.StartsWith("To", StringComparison.Ordinal) && m.ReturnType != typeof(void)))
                && !m.IsGenericMethodDefinition);

    private static bool Covers(MappingCase mappingCase, MethodInfo method)
    {
        var parameters = method.GetParameters();
        var target = method.Name == "CopyTo" ? parameters[1].ParameterType : method.ReturnType;
        return mappingCase.Method == method.Name
            && parameters[0].ParameterType.IsAssignableFrom(mappingCase.SourceType)
            && target.IsAssignableFrom(mappingCase.TargetType);
    }

    private static string Describe(MethodInfo method)
        => $"{method.DeclaringType.FullName}.{method.Name}"
            + $"({string.Join(", ", method.GetParameters().Select(p => p.ParameterType.Name))})";
}
