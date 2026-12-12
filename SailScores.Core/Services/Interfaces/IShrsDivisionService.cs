using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using SailScores.Core.Scoring.RaceSets;

namespace SailScores.Core.Services
{
    public enum ShrsDivisionKind
    {
        // Race 1: the seeding list dealt across the heats (SHRS 3.1(i)).
        Seeding,
        // Race 2 onward: the race before's results by the movement table (3.1(ii)).
        Movement,
        // After the Qualifying Series: the qualifying ranking cut into finals fleets (4.1, 4.2).
        Finals,
        // A qualifying race planned before the race before has results (3.2): Race 1's seeding
        // bands in every heat, mixed so boats meet evenly (ShrsRotation).
        Planned
    }

    // The scorer's choices; null or empty for the defaults.
    public sealed class ShrsDivisionChoices
    {
        // Seeding and movement: the heats; finals: the fleets.
        public int? Heats { get; init; }

        // Race 1: the fleet whose boats are seeded, and the seeded boats, strongest first.
        public Guid? FleetId { get; init; }
        public IReadOnlyList<Guid> Seeded { get; init; } = [];

        // Movement with two heats: the table or odd and even places.
        public ShrsMovementMethod? Method { get; init; }

        // Divide into finals (true) or the next qualifying race (false); null divides into
        // finals once the system's planned qualifying races are complete.
        public bool? Finals { get; init; }

        // Finals: withdrawn boats, which go to the lowest fleet (4.2).
        public IReadOnlyCollection<Guid> Withdraw { get; init; } = [];

        // Plan the race after the last qualifying race while that one has no results yet.
        public bool Ahead { get; init; }
    }

    // A boat's result in the race before: its heat, its position in the heat's order for
    // movement (places, then codes, 3.1(iii)) and its place or code.
    public sealed record ShrsBefore(string Heat, int Position, string Result);

    // The next race's division as proposed; nothing is stored.
    public sealed record ShrsDivisionPlan
    {
        public Guid SeriesId { get; init; }
        public ShrsDivisionKind Kind { get; init; }

        // The RaceSet to divide: a qualifying race with no results yet, or null for a new one.
        public Guid? TargetRaceSetId { get; init; }

        // Qualifying races after the target, planned ahead, which keep their heats ("Race 4").
        public IReadOnlyList<string> LaterPlanned { get; init; } = [];

        // "Race 3", or "Final 1".
        public string TargetTitle { get; init; }

        // The race the division is made from ("Race 2"); null when seeding. Planned: Race 1,
        // whose seeding bands the heats keep.
        public Guid? FromRaceSetId { get; init; }
        public string FromTitle { get; init; }

        // The fleet (class) the heats are in.
        public Guid? FleetId { get; init; }

        // Every boat that can be in the division, for names and sail numbers.
        public IReadOnlyList<HeatDivisionBoat> Boats { get; init; } = [];
        public IReadOnlyList<Guid> Seeded { get; init; } = [];

        // The proposal, heat (or fleet) 1 first, with each one's name ("1", "Gold").
        public IReadOnlyList<IReadOnlyList<Guid>> Heats { get; init; } = [];
        public IReadOnlyList<string> HeatNames { get; init; } = [];
        public IReadOnlyList<int> HeatCountOptions { get; init; } = [];

        public ShrsMovementMethod Method { get; init; }
        public IReadOnlyList<ShrsMovementMethod> MethodOptions { get; init; } = [];

        // Movement: each boat's result in the race before. Boats without one joined the
        // smallest heat (late entries). Planned: NewBoats are the boats not in Race 1.
        public IReadOnlyDictionary<Guid, ShrsBefore> Before { get; init; } = new Dictionary<Guid, ShrsBefore>();
        public IReadOnlyList<Guid> NewBoats { get; init; } = [];

        // Finals: the qualifying ranking, with the qualifying races it counts ("Race 1"..), the
        // scores it excludes, and whether one of them is SHRS 4.3's temporary discard.
        public ShrsRanking Ranking { get; init; }
        public IReadOnlyList<string> RankingRaces { get; init; } = [];
        public int RankingDiscards { get; init; }
        public bool TemporaryDiscard { get; init; }
        public IReadOnlyList<IReadOnlyList<Guid>> TiesAcrossFleets { get; init; } = [];

        // Finals: boats DNC in the last qualifying race, likely withdrawn; and those withdrawn.
        public IReadOnlyList<Guid> WithdrawalCandidates { get; init; } = [];
        public IReadOnlyList<Guid> Withdrawn { get; init; } = [];

        // Whether the qualifying races so far can be divided into finals, and whether the
        // system's planned qualifying races have all been sailed.
        public bool CanDivideIntoFinals { get; init; }
        public bool QualifyingComplete { get; init; }

        // Qualifying races not complete, which won't count once finals have results.
        public IReadOnlyList<string> IncompleteQualifying { get; init; } = [];

        public string Problem { get; init; }
    }

    public sealed class ShrsDivisionConfirmation
    {
        public ShrsDivisionKind Kind { get; init; }

        // Each heat's (or fleet's) boats, heat 1 (Gold) first.
        public IReadOnlyList<IReadOnlyList<Guid>> Heats { get; init; } = [];

        public ShrsMovementMethod? Method { get; init; }

        // For a new RaceSet: its fleet (class) and date.
        public Guid? FleetId { get; init; }
        public DateTime Date { get; init; }

        public string RaceSetLabel { get; init; }
        public string StartLabel { get; init; }
    }

    // SHRS heat division (docs/ScoringSystems/Shrs2026.md): propose a series' next qualifying
    // race's heats or its finals fleets, and store the confirmed division as the RaceSet's heats
    // and entries.
    public interface IShrsDivisionService
    {
        Task<ShrsDivisionPlan> ProposeAsync(Guid seriesId, ShrsDivisionChoices choices);

        // Creates the next qualifying RaceSet (after the last one when planned), or resizes the
        // one with no results yet, or creates
        // the first finals RaceSet with a heat per fleet, and replaces its entries. Refusals throw
        // RaceSetRuleException. Doesn't rescore the series. Returns the RaceSet's Id.
        Task<Guid> ConfirmAsync(Guid seriesId, ShrsDivisionConfirmation confirmation, string updatedBy);
    }
}
