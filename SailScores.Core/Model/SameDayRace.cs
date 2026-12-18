using System;
using System.Collections.Generic;

namespace SailScores.Core.Model
{
    // Another race of a fleet on the same day, whose boats the race form marks as likely starters
    // (#517): its number and the boats that sailed it.
    public class SameDayRace
    {
        public Guid Id { get; set; }
        public int Order { get; set; }
        public IList<Guid> CompetitorIds { get; set; } = new List<Guid>();
    }
}
