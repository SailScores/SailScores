using System;
using System.Collections.Generic;

namespace SailScores.Core.Model.BackupEntities;

/// <summary>
/// Backup entity for a team in a team racing event (a regatta), with its boats.
/// </summary>
public class TeamBackup
{
    public Guid Id { get; set; }
    public Guid RegattaId { get; set; }
    public string Name { get; set; }
    public string ShortName { get; set; }
    public int Order { get; set; }

    /// <summary>
    /// The team's boats (competitor ids).
    /// </summary>
    public IList<Guid> MemberCompetitorIds { get; set; }

    /// <summary>
    /// Race wins deducted from the team, by stage (RRS D3.3(a)).
    /// </summary>
    public IList<TeamPenaltyBackup> Penalties { get; set; }
}
