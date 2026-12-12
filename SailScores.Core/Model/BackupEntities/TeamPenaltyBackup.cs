using System;

namespace SailScores.Core.Model.BackupEntities;

/// <summary>
/// Backup entity for race wins deducted from a team in a stage (RRS D3.3(a)), kept with its team.
/// </summary>
public class TeamPenaltyBackup
{
    public Guid SeriesId { get; set; }
    public decimal WinsDeducted { get; set; }
    public string Reason { get; set; }
}
