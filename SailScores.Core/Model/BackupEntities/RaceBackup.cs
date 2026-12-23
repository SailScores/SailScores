using System;
using System.Collections.Generic;
using SailScores.Api.Enumerations;

namespace SailScores.Core.Model.BackupEntities;

/// <summary>
/// Backup entity for race.
/// </summary>
public class RaceBackup
{
    public Guid Id { get; set; }
    public string Name { get; set; }
    public DateTime? Date { get; set; }
    public RaceState? State { get; set; }
    public int Order { get; set; }
    public string Description { get; set; }
    public string TrackingUrl { get; set; }
    public DateTime? UpdatedDate { get; set; }
    public string UpdatedBy { get; set; }
    public DateTime? StartTime { get; set; }
    public bool TrackTimes { get; set; }
    public decimal? CourseDistance { get; set; }
    public decimal? PhrfTotB { get; set; }

    /// <summary>
    /// RaceSet this race is a start of, with the start's name and rank in it (1 = top).
    /// </summary>
    public Guid? RaceSetId { get; set; }
    public string StartName { get; set; }
    public int? StartRank { get; set; }

    /// <summary>
    /// The flight the race is in, numbered in its series.
    /// </summary>
    public int? Flight { get; set; }

    /// <summary>
    /// Fleet ID reference.
    /// </summary>
    public Guid? FleetId { get; set; }
    
    /// <summary>
    /// Weather data for this race.
    /// </summary>
    public WeatherBackup Weather { get; set; }
    
    /// <summary>
    /// Scores for this race.
    /// </summary>
    public IList<ScoreBackup> Scores { get; set; }

    /// <summary>
    /// The boats a confirmed heat division scheduled in this race (an HMS heat).
    /// </summary>
    public IList<RaceEntryBackup> Entries { get; set; }

    /// <summary>
    /// The two teams sailing this race and their sides (team racing).
    /// </summary>
    public IList<RaceTeamBackup> Teams { get; set; }

    /// <summary>
    /// Series IDs this race is associated with.
    /// </summary>
    public IList<Guid> SeriesIds { get; set; }
}
