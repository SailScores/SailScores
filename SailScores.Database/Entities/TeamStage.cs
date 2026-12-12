namespace SailScores.Database.Entities;

// A team racing stage's settings. A stage is a series of the regatta; a series without a row
// is a stage in progress that carries nothing forward. See docs/Features-EventFormats-Teams.md.
public class TeamStage
{
    public Guid SeriesId { get; set; }
    public Series Series { get; set; }

    // Marked by the scorer when the stage has ended: its ranking then counts the round robins
    // with at least 80% of their races sailed (RRS D4.3(b)).
    public bool IsCompleted { get; set; }

    // The stage whose races between this stage's teams also count here (D4.3, when the
    // notice of race or sailing instructions say so). Not a foreign key: a deleted stage
    // carries nothing.
    public Guid? CarryForwardFromSeriesId { get; set; }

    // Where the stage shows among the regatta's stages on its results: 1 first. Null puts it
    // after those numbered, the stage sailed most recently first.
    public int? DisplayOrder { get; set; }
}
