using System;

namespace SailScores.Core.Model.BackupEntities;

/// <summary>
/// Backup entity for a team racing stage's settings (a series of a regatta).
/// </summary>
public class TeamStageBackup
{
    public Guid SeriesId { get; set; }
    public bool IsCompleted { get; set; }
    public Guid? CarryForwardFromSeriesId { get; set; }
    public int? DisplayOrder { get; set; }
}
