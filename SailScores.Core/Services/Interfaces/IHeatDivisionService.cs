using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using SailScores.Core.Scoring.RaceSets;

namespace SailScores.Core.Services
{
    // What the next race's division is made from.
    public enum HeatDivisionKind
    {
        // Race 1: seeded (HMS 2.1).
        Seeding,
        // Race 2: from Race 1's heats, scored separately, by schedule A4 or A6 (3.1).
        AfterSeeded,
        // Race 3 and later: from the race before, by schedule B4 or B6 (3.5).
        AfterRunOn
    }

    public sealed class HeatDivisionBoat
    {
        public Guid Id { get; init; }
        public string SailNumber { get; init; }
        public string AlternativeSailNumber { get; init; }
        public string Name { get; init; }
    }

    // The scorer's choices; null or empty for the defaults.
    public sealed class HeatDivisionChoices
    {
        public HmsSchedule? Schedule { get; init; }
        public int? Heats { get; init; }

        // Race 1: the fleet whose boats are seeded, and the seeded boats, strongest first.
        public Guid? FleetId { get; init; }
        public IReadOnlyList<Guid> Seeded { get; init; } = [];

        // Null: withdraw as HMS 1.3(b) requires.
        public IReadOnlyCollection<Guid> Withdraw { get; init; }
        public IReadOnlyList<Guid> Returning { get; init; } = [];
    }

    // The next race's division as proposed; nothing is stored.
    public sealed class HeatDivisionPlan
    {
        public Guid SeriesId { get; init; }

        // The RaceSet to divide: one with no results yet, or null for a new one.
        public Guid? TargetRaceSetId { get; init; }
        public int TargetNumber { get; init; }

        // The race the division is made from (null when seeding).
        public Guid? FromRaceSetId { get; init; }
        public int? FromNumber { get; init; }

        public HeatDivisionKind Kind { get; init; }
        public HmsSchedule? Schedule { get; init; }
        public IReadOnlyList<HmsSchedule> ScheduleOptions { get; init; } = [];

        // The fleet the heats are in.
        public Guid? FleetId { get; init; }

        // Every boat that can be in the division, for names and sail numbers.
        public IReadOnlyList<HeatDivisionBoat> Boats { get; init; } = [];

        public IReadOnlyList<Guid> Seeded { get; init; } = [];

        // DNC in the lowest heat of the race before (HMS 1.3(a)), not withdrawn yet.
        public IReadOnlyList<Guid> WithdrawalCandidates { get; init; } = [];

        // Withdrawn before this division; they stay withdrawn unless returning.
        public IReadOnlyList<Guid> Withdrawn { get; init; } = [];

        public IReadOnlyList<Guid> Returning { get; init; } = [];

        public DivisionProposal Proposal { get; init; } = new();

        // Why the fleet can't be divided now (Proposal is empty).
        public string Problem { get; init; }
    }

    // A division to store, as the scorer confirmed it.
    public sealed class HeatDivisionConfirmation
    {
        // The schedule used, for the promote count; null when seeding.
        public HmsSchedule? Schedule { get; init; }

        // Each heat's boats, top heat first.
        public IReadOnlyList<IReadOnlyList<Guid>> Heats { get; init; } = [];

        // Withdrawn boats (new and still withdrawn), entered in the lowest heat as withdrawn.
        public IReadOnlyList<Guid> Withdrawn { get; init; } = [];

        // Returning boats among the heats' boats.
        public IReadOnlyList<Guid> Returned { get; init; } = [];

        // For a new RaceSet: its fleet (Race 1) and date.
        public Guid? FleetId { get; init; }
        public DateTime Date { get; init; }

        public string RaceSetLabel { get; init; }
        public string StartLabel { get; init; }
    }

    // HMS heat division for a series' next race: propose it from the race before, and store the
    // confirmed division as the next RaceSet's heats and entries. See docs/ScoringSystems/Hms2022.md.
    public interface IHeatDivisionService
    {
        Task<HeatDivisionPlan> ProposeAsync(Guid seriesId, HeatDivisionChoices choices);

        // Creates the next RaceSet, or resizes the one with no results yet, and replaces its
        // entries. Refusals throw RaceSetRuleException. Doesn't rescore the series. Returns the
        // RaceSet's Id.
        Task<Guid> ConfirmAsync(Guid seriesId, HeatDivisionConfirmation confirmation, string updatedBy);
    }
}
