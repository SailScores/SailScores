using System;
using SailScores.Api.Enumerations;

namespace SailScores.Core.Model.BackupEntities;

/// <summary>
/// Backup entity for one of the two teams sailing a team race, and its side.
/// </summary>
public class RaceTeamBackup
{
    public Guid TeamId { get; set; }
    public TeamSide Side { get; set; }
}
