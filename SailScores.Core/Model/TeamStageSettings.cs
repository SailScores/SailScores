using System;
using System.Collections.Generic;

namespace SailScores.Core.Model;

// A team racing stage's settings (a series of the regatta) and its penalties.
public class TeamStageSettings
{
    public Guid SeriesId { get; set; }

    // Marked by the scorer once the stage has ended: the 80% rule applies (RRS D4.3(b)).
    public bool IsCompleted { get; set; }

    // The earlier stage whose races between this stage's teams count here too.
    public Guid? CarryForwardFromSeriesId { get; set; }

    // Where the stage shows among the regatta's stages on its results: 1 first, null after
    // those numbered.
    public int? DisplayOrder { get; set; }

    public IList<TeamPenalty> Penalties { get; set; } = new List<TeamPenalty>();
}

// Race wins deducted from a team in a stage (RRS D3.3(a)).
public class TeamPenalty
{
    public Guid Id { get; set; }
    public Guid SeriesId { get; set; }
    public Guid TeamId { get; set; }
    public decimal WinsDeducted { get; set; }
    public string Reason { get; set; }
}
