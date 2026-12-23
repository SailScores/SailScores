using Db = SailScores.Database.Entities;

namespace SailScores.Core.Mapping;

public static class SeriesResultsTemplateMappings
{
    public static Model.SeriesResultsTemplate ToModel(this Db.SeriesResultsTemplate source)
    {
        if (source == null)
        {
            return null;
        }

        return new Model.SeriesResultsTemplate
        {
            Id = source.Id,
            ClubId = source.ClubId,
            Name = source.Name,
            SailNumberVisibility = source.SailNumberVisibility,
            SailNumberHeader = source.SailNumberHeader,
            AlternativeSailNumberVisibility = source.AlternativeSailNumberVisibility,
            AlternativeSailNumberHeader = source.AlternativeSailNumberHeader,
            CompetitorNameVisibility = source.CompetitorNameVisibility,
            CompetitorNameHeader = source.CompetitorNameHeader,
            BoatNameVisibility = source.BoatNameVisibility,
            BoatNameHeader = source.BoatNameHeader,
            CompetitorClubVisibility = source.CompetitorClubVisibility,
            CompetitorClubHeader = source.CompetitorClubHeader,
            TotalHeader = source.TotalHeader,
            PreDiscardTotalVisibility = source.PreDiscardTotalVisibility,
            ParticipationVisibility = source.ParticipationVisibility,
            ShowClubLogo = source.ShowClubLogo,
            HighlightTopThree = source.HighlightTopThree,
            ColumnSeparators = source.ColumnSeparators,
            RaceColumnsVisibility = source.RaceColumnsVisibility,
            TotalsSeparator = source.TotalsSeparator,
            ShowWeather = source.ShowWeather,
            DiscardStrikethrough = source.DiscardStrikethrough,
            DiscardFaded = source.DiscardFaded,
            CustomFields = source.CustomFields.MapList(f => f.ToModel()),
            ScoreCodes = SeriesResultsTemplateScoreCodeConversions.ToModels(source.ScoreCodes)
        };
    }

    public static Model.SeriesResultsTemplateCustomField ToModel(this Db.SeriesResultsTemplateCustomField source)
    {
        if (source == null)
        {
            return null;
        }

        return new Model.SeriesResultsTemplateCustomField
        {
            Id = source.Id,
            SeriesResultsTemplateId = source.SeriesResultsTemplateId,
            FieldDefinitionId = source.FieldDefinitionId,
            Visibility = source.Visibility,
            DisplayOrder = source.DisplayOrder
        };
    }
}
