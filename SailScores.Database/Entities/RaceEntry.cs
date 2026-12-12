using SailScores.Api.Enumerations;

namespace SailScores.Database.Entities;

// A boat scheduled to sail in a race (an HMS heat) by a confirmed heat division. Results are
// still Scores: a heat's entries are who should be there, its scores who was.
// See docs/Features-EventFormats.md.
public class RaceEntry
{
    public Guid Id { get; set; }

    public Guid RaceId { get; set; }
    public Race Race { get; set; }

    public Guid CompetitorId { get; set; }
    public Competitor Competitor { get; set; }

    // The boat's position in the heat's division, from 1.
    public int Order { get; set; }

    [StringLength(20)]
    public RaceEntryReason Reason { get; set; }
}
