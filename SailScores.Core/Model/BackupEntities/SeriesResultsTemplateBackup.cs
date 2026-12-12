using System;
using System.Collections.Generic;
using SailScores.Api.Enumerations;

namespace SailScores.Core.Model.BackupEntities;

/// <summary>
/// Backup entity for a club's series results template, with its custom field columns and
/// score code display.
/// </summary>
public class SeriesResultsTemplateBackup
{
    public Guid Id { get; set; }
    public string Name { get; set; }
    public ColumnVisibility SailNumberVisibility { get; set; }
    public string SailNumberHeader { get; set; }
    public ColumnVisibility AlternativeSailNumberVisibility { get; set; }
    public string AlternativeSailNumberHeader { get; set; }
    public ColumnVisibility CompetitorNameVisibility { get; set; }
    public string CompetitorNameHeader { get; set; }
    public ColumnVisibility BoatNameVisibility { get; set; }
    public string BoatNameHeader { get; set; }
    public ColumnVisibility CompetitorClubVisibility { get; set; }
    public string CompetitorClubHeader { get; set; }
    public string TotalHeader { get; set; }
    public bool ShowPreDiscardTotal { get; set; }
    public bool ShowClubLogo { get; set; }
    public ColumnVisibility PreDiscardTotalVisibility { get; set; }
    public ColumnVisibility ParticipationVisibility { get; set; }
    public bool HighlightTopThree { get; set; }
    public ResultsColumnSeparator ColumnSeparators { get; set; }
    public ColumnVisibility RaceColumnsVisibility { get; set; }
    public bool TotalsSeparator { get; set; }
    public bool ShowWeather { get; set; }
    public bool DiscardStrikethrough { get; set; }
    public bool DiscardFaded { get; set; }
    public IList<SeriesResultsTemplateCustomFieldBackup> CustomFields { get; set; }
    public IList<SeriesResultsTemplateScoreCodeBackup> ScoreCodes { get; set; }
}

public class SeriesResultsTemplateCustomFieldBackup
{
    public Guid Id { get; set; }
    public Guid FieldDefinitionId { get; set; }
    public ColumnVisibility Visibility { get; set; }
    public int DisplayOrder { get; set; }
}

public class SeriesResultsTemplateScoreCodeBackup
{
    public Guid Id { get; set; }
    public string Code { get; set; }
    public ScoreCodeDisplay Display { get; set; }
    public bool Faded { get; set; }
}
