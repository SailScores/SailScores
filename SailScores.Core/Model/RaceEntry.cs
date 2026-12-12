using System;
using SailScores.Api.Enumerations;

namespace SailScores.Core.Model
{
    // A boat scheduled to sail in a race (an HMS heat) by a confirmed heat division. Results are
    // still scores; entries are who should sail the heat.
    public class RaceEntry
    {
        public Guid RaceId { get; set; }
        public Guid CompetitorId { get; set; }

        // The boat's position in the heat's division, from 1.
        public int Order { get; set; }
        public RaceEntryReason Reason { get; set; }
    }
}
