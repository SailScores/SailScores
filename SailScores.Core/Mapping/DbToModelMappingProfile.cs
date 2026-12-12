using AutoMapper;
using System;
using System.Collections.Generic;
using System.Linq;
using Db = SailScores.Database.Entities;

namespace SailScores.Core.Mapping
{
    public class DbToModelMappingProfile : Profile
    {
        public DbToModelMappingProfile()
        {
            CreateMap<Db.Club, Model.Club>()
                .ReverseMap();
            CreateMap<Db.Club, Model.Summary.ClubSummary>();
            CreateMap<Db.WeatherSettings, Model.WeatherSettings>()
                .ReverseMap()
                .ForMember(d => d.Id, o => o.Ignore());

            CreateMap<Db.Competitor, Model.Competitor>()
                .ForMember(d => d.Fleets, o => o.MapFrom(s => s.CompetitorFleets.Select(f => f.Fleet)))
                .ForMember(d => d.IsActive, o => o.MapFrom(s => s.IsActive ?? true))
                .ReverseMap();
            CreateMap<Db.CompetitorChange, Model.CompetitorChange>();

            CreateMap<KeyValuePair<String, Db.Competitor>, KeyValuePair<string, Model.Competitor>>();



            CreateMap<Db.BoatClass, Model.BoatClass>()
                .ForMember(d => d.Club, o => o.Ignore())
                .ReverseMap();
            CreateMap<Db.Series, Model.Series>()
                .ForMember(d => d.Races, o => o.MapFrom(s => s.RaceSeries.Select(rs => rs.Race)))
                .ForMember(d => d.Results, o => o.Ignore())
                .ForMember(d => d.FlatResults, o => o.Ignore())
                .ForMember(d => d.Competitors, o => o.Ignore())
                .ForMember(d => d.ExcludeFromCompetitorStats, o => o.MapFrom(s => (s.ExcludeFromCompetitorStats ?? false)))
                .ForMember(d => d.HideDncDiscards, o => o.MapFrom(s => (s.HideDncDiscards ?? false)))
                .ForMember(d => d.ChildrenSeriesIds, o => o.MapFrom(s => s.ChildLinks.Select(cs => cs.ChildSeriesId).ToList()))
                .ForMember(d => d.ParentSeriesIds, o => o.MapFrom(s => s.ParentLinks.Select(ps => ps.ParentSeriesId).ToList()))
                .ForMember(d => d.RaceSets, o => o.Ignore())
                .ReverseMap()
                .ForMember(d => d.RaceSeries, o => o.Ignore())
                .ForMember(d => d.RaceSets, o => o.Ignore());
            CreateMap<Db.Fleet, Model.Fleet>()
                .ForMember(d => d.Competitors, o => o.MapFrom(s => s.CompetitorFleets.Select(cf => cf.Competitor)))
                .ForMember(d => d.BoatClasses, o => o.MapFrom(s => s.FleetBoatClasses.Select(fbc => fbc.BoatClass)))
                .ForMember(d => d.IsActive, o => o.MapFrom(s => s.IsActive ?? true))
                .ReverseMap();
            CreateMap<Db.Race, Model.Race>()
                .ForMember(d => d.Series, o => o.MapFrom(s => s.SeriesRaces.Select(f => f.Series)))
                .ForMember(d => d.Season, o => o.Ignore())
                .ForMember(d => d.SourceChildSeriesId, o => o.Ignore())
                .ForMember(d => d.CompetitorIdsDiscardedInChild, o => o.Ignore())
                .ReverseMap()
                .ForMember(d => d.SeriesRaces, o => o.Ignore());
            CreateMap<Db.Score, Model.Score>()
                .ForMember(d => d.Competitor, o => o.Ignore())
                .ForMember(d => d.PresetScoreValue, o => o.Ignore())
                .ReverseMap()
                // Written by SeriesService when the RaceSet's series is scored.
                .ForMember(d => d.RaceSetPlace, o => o.Ignore())
                .ForSourceMember(s => s.PresetScoreValue, opt => opt.DoNotValidate())
                // CorrectedTime and HandicapValue are computed at scoring time; not persisted.
                .ForSourceMember(s => s.CorrectedTime, opt => opt.DoNotValidate())
                .ForSourceMember(s => s.HandicapValue, opt => opt.DoNotValidate());

            CreateMap<Db.Regatta, Model.Regatta>()
                .ForMember(d => d.Series, o => o.MapFrom(s => s.RegattaSeries.Select(rs => rs.Series).ToList()))
                .ForMember(d => d.Fleets, o => o.MapFrom(s => s.RegattaFleet.Select(rs => rs.Fleet).ToList()))
                .ForMember(d => d.PreferAlternateSailNumbers, o => o.MapFrom(s => s.PreferAlternateSailNumbers ?? false))
                .ForMember(d => d.HideFromFrontPage, o => o.MapFrom(s => s.HideFromFrontPage ?? false))
                .ForMember(d => d.Documents, o => o.Ignore())
                .ReverseMap();
            CreateMap<Db.Announcement, Model.Announcement>()
                .ReverseMap();
            CreateMap<Db.SystemAlert, Model.SystemAlert>()
                .ReverseMap();
            CreateMap<Db.Supporter, Model.Supporter>()
                .ReverseMap();
            CreateMap<Db.Document, Model.Document>()
                .ReverseMap();

            CreateMap<Db.Season, Model.Season>()
                .ReverseMap();

            CreateMap<Db.ScoringSystem, Model.ScoringSystem>()
                .ForMember(d => d.InheritedScoreCodes, o => o.Ignore())
                // Settings JSON and inherited values are converted by ScoringService, not AutoMapper.
                .ForMember(d => d.Settings, o => o.Ignore())
                .ForMember(d => d.EffectiveSettings, o => o.Ignore())
                .ForMember(d => d.EffectiveDiscardMethod, o => o.Ignore())
                .ReverseMap()
                // Model value is resolved from the root system; only migrations/scripts set the column.
                .ForMember(d => d.CalculatorType, o => o.Ignore())
                .ForMember(d => d.Settings, o => o.Ignore());
            CreateMap<Db.ScoreCodeGroup, Model.ScoreCodeGroup>()
                .ConstructUsing(s => new Model.ScoreCodeGroup(s))
                .ReverseMap()
                .ConstructUsing(s => s.ToDbObject());
            CreateMap<Db.ScoreCode, Model.ScoreCode>()
                .ForMember(d => d.ClubId, o => o.Ignore())
                .ForMember(d => d.FormulaValue, o => o.MapFrom(s =>
                    s.FormulaValueDecimal ?? (s.FormulaValue.HasValue
                        ? Convert.ToDecimal(s.FormulaValue.Value)
                        : (decimal?)null)))
                .ReverseMap()
                .ForMember(d => d.FormulaValueDecimal, o => o.MapFrom(s => s.FormulaValue))
                .ForMember(d => d.FormulaValue, o => o.Ignore());
            CreateMap<Db.HandicapSystem, Model.HandicapSystem>()
                .ReverseMap();
            CreateMap<Db.CompetitorHandicap, Model.CompetitorHandicap>()
                .ForMember(d => d.Competitor, o => o.Ignore())
                .ReverseMap();
            CreateMap<Db.ClassHandicap, Model.ClassHandicap>()
                .ForMember(d => d.BoatClass, o => o.Ignore())
                .ReverseMap();

            CreateMap<Db.ClubRequest, Model.ClubRequest>()
                .ReverseMap();
            CreateMap<Db.Weather, Model.Weather>()
                .ReverseMap();

            CreateMap<Db.CompetitorRankStats, Model.PlaceCount>();

            CreateMap<Db.CompetitorStatsSummary, Model.CompetitorSeasonStats>();

            CreateMap<Db.SeriesResultsTemplate, Model.SeriesResultsTemplate>()
                .ForMember(d => d.ScoreCodes, o => o.MapFrom(
                    s => SeriesResultsTemplateScoreCodeConversions.ToModels(s.ScoreCodes)))
                .ReverseMap()
                .ForMember(d => d.ScoreCodes, o => o.Ignore());

            CreateMap<Db.CompetitorFieldDefinition, Model.CompetitorFieldDefinition>()
                .ReverseMap();
            CreateMap<Db.CompetitorFieldValue, Model.CompetitorFieldValue>()
                .ReverseMap();
            CreateMap<Db.SeriesResultsTemplateCustomField, Model.SeriesResultsTemplateCustomField>()
                .ReverseMap();
        }
    }
}
