using SailScores.Api.Enumerations;
using System;

namespace SailScores.Core.FlatModel
{
    // One start (race) of a RaceSet column (HMS: a heat), top start first.
    public class FlatRaceStart
    {
        public Guid Id { get; set; }
        public string StartName { get; set; }
        public int? StartRank { get; set; }
        public RaceState? State { get; set; }
    }
}
