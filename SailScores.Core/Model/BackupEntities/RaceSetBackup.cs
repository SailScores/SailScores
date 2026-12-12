using System;

namespace SailScores.Core.Model.BackupEntities;

/// <summary>
/// Backup entity for a RaceSet: the starts (races) that score as one result in a series.
/// Races refer to it by RaceBackup.RaceSetId.
/// </summary>
public class RaceSetBackup
{
    public Guid Id { get; set; }
    public Guid SeriesId { get; set; }
    public int Number { get; set; }
    public string Name { get; set; }
    /// <summary>
    /// Format values as JSON, as stored (e.g. {"PromoteCount":4}).
    /// </summary>
    public string Settings { get; set; }
    public DateTime? UpdatedDate { get; set; }
    public string UpdatedBy { get; set; }
}
