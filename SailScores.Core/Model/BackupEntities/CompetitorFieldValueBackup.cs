using System;

namespace SailScores.Core.Model.BackupEntities;

/// <summary>
/// Backup entity for a competitor's value of a custom competitor field.
/// </summary>
public class CompetitorFieldValueBackup
{
    public Guid Id { get; set; }
    public Guid CompetitorId { get; set; }
    public Guid FieldDefinitionId { get; set; }
    public string Value { get; set; }
    public DateTime? EffectiveFrom { get; set; }
    public DateTime? EffectiveTo { get; set; }
    public string Notes { get; set; }
}
