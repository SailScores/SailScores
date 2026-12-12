using System;
using System.Collections.Generic;

namespace SailScores.Core.Model
{
    // The starts (Races) that score as one result, and one results column of their series.
    // In HMS the MYA "Race" is a SailScores RaceSet and each MYA "Heat" is a
    // SailScores Race in it. Each format's calculator registration supplies the
    // words users see. See docs/Features-EventFormats.md.
    public class RaceSet
    {
        public Guid Id { get; set; }
        public Guid ClubId { get; set; }
        public Guid SeriesId { get; set; }

        // Position in the series, from 1.
        public int Number { get; set; }
        public string Name { get; set; }

        public RaceSetSettings Settings { get; set; } = new();

        // The starts by StartRank (HMS: heat A first). Scores are loaded only by
        // IRaceSetService.GetRaceSetAsync.
        public IList<Race> Races { get; set; } = new List<Race>();

        public DateTime? UpdatedDate { get; set; }
        public string UpdatedBy { get; set; }
    }
}
