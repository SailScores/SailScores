using System;

namespace SailScores.Core.Model.BackupEntities;

/// <summary>
/// Backup entity for a boat class's handicap in a handicap system.
/// </summary>
public class ClassHandicapBackup
{
    public Guid Id { get; set; }
    public Guid BoatClassId { get; set; }
    public Guid HandicapSystemId { get; set; }
    public decimal Value { get; set; }
    public DateTime? EffectiveFrom { get; set; }
    public DateTime? EffectiveTo { get; set; }
    public string Notes { get; set; }
}
