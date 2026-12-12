using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using SailScores.Core.Model;

namespace SailScores.Core.Services
{
    // RaceSets and which races are their starts. See docs/Features-EventFormats.md.
    // A start to create: its name ("B", "2", "Gold") and rank (1 the top).
    public sealed record RaceSetStart(string Name, int Rank);

    public interface IRaceSetService
    {
        // The series' RaceSets by Number, each with its races and their scores.
        Task<IList<RaceSet>> GetRaceSetsAsync(Guid seriesId);

        // One RaceSet with its races and their scores; null when there is none.
        Task<RaceSet> GetRaceSetAsync(Guid raceSetId);

        // Creates the RaceSet when Id is empty, as the series' next Number; otherwise saves its
        // Name and Settings. A new RaceSet without HeatScoring gets the format's default (the
        // first Separately, later ones RunOn); saving one without it keeps the stored value.
        // Returns the saved RaceSet's Id.
        Task<Guid> SaveAsync(RaceSet raceSet);

        // Deletes the RaceSet. Its races stay in the series as ordinary races, and later
        // RaceSets move up a Number.
        Task DeleteAsync(Guid raceSetId);

        // Makes the race a start of the RaceSet, or with a null raceSetId an ordinary race again.
        // The race must be in the RaceSet's series, and the start name and rank unused in it.
        Task SetRaceStartAsync(Guid raceId, Guid? raceSetId, string startName, int? startRank);

        // Creates the series' next RaceSet with startCount scheduled starts (A, B, ...; rank 1
        // first) in the fleet on the date, each in the series and named from the labels
        // ("Race 3 Heat B"). The lowest start is ordered first, as it sails first when heats run
        // on. Doesn't rescore the series. Returns the new RaceSet's Id.
        Task<Guid> CreateWithStartsAsync(Guid seriesId, int startCount, Guid fleetId, DateTime date,
            string raceSetLabel, string startLabel, string updatedBy);

        // As above, with the starts named and ranked as given (SHRS: 1, 2, 3; or a finals race's
        // fleets, Gold 1) and the new RaceSet's settings (SHRS: its stage). A finals RaceSet's
        // races are named "Final 2 Gold", 2 counting the series' finals RaceSets.
        Task<Guid> CreateWithStartsAsync(Guid seriesId, IReadOnlyList<RaceSetStart> starts, Guid fleetId,
            DateTime date, RaceSetSettings settings, string raceSetLabel, string startLabel, string updatedBy);

        // Adds a scheduled start below the RaceSet's lowest (the next letter or number, and rank),
        // in the fleet and on the date of its other starts. Refused for a finals RaceSet. Returns
        // the new race's Id.
        Task<Guid> AddStartAsync(Guid raceSetId, string raceSetLabel, string startLabel, string updatedBy);

        // Deletes the RaceSet and its starts. Refused (InvalidOperationException) when a start
        // has results. Later RaceSets move up a Number.
        // Refusals throw RaceSetRuleException, with a message for the scorer.
        Task DeleteWithStartsAsync(Guid raceSetId);

        // Gives the RaceSet startCount starts: removes its lowest starts, or adds starts below
        // them, as AddStartAsync does. Refused (RaceSetRuleException) when a start has results.
        Task ResizeStartsAsync(Guid raceSetId, int startCount, string raceSetLabel, string startLabel,
            string updatedBy);

        // The heat division's entries for these races, by race, each in Order.
        Task<IDictionary<Guid, IList<RaceEntry>>> GetEntriesAsync(IEnumerable<Guid> raceIds);

        // Replaces the entries of the RaceSet's starts with these (RaceId must be one of them).
        Task SetEntriesAsync(Guid raceSetId, IEnumerable<RaceEntry> entries);

        // Makes the RaceSet's Preliminary starts Raced; other states stay. Doesn't rescore the
        // series. Returns how many changed.
        Task<int> MakeFinalAsync(Guid raceSetId, string updatedBy);
    }
}
