using System;
using SailScores.Api.Enumerations;

namespace SailScores.Core.Model.BackupEntities;

/// <summary>
/// Backup entity for a boat scheduled in a heat by a heat division.
/// </summary>
public class RaceEntryBackup
{
    public Guid CompetitorId { get; set; }
    public int Order { get; set; }
    public RaceEntryReason Reason { get; set; }
}
