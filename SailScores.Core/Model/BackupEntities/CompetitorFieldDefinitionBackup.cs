using System;

namespace SailScores.Core.Model.BackupEntities;

/// <summary>
/// Backup entity for a club's custom competitor field.
/// </summary>
public class CompetitorFieldDefinitionBackup
{
    public Guid Id { get; set; }
    public string Name { get; set; }
    public string DisplayHeader { get; set; }
    public Database.Entities.CustomFieldDataType DataType { get; set; }
    public int DisplayOrder { get; set; }
    public bool IsActive { get; set; }
    public bool? HighlyVisible { get; set; }
}
