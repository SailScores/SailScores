using System;
using System.Collections.Generic;
using System.Linq;
using SailScores.Core.Model;

namespace SailScores.Core.Scoring.RaceSets;

// One RaceSet as a column of the series' results: a Race made for the scoring run, not stored.
// Its scores are each boat's result in the RaceSet, from the highest heat the boat sailed, with
// the place it has in the RaceSet's order of finishing places. Made by RaceSetCombining.
public sealed class RaceSetColumn : Race
{
    private readonly IReadOnlyDictionary<Guid, RaceSetScore> _scored;

    public RaceSetColumn(IReadOnlyDictionary<Guid, RaceSetScore> scored)
    {
        _scored = scored ?? new Dictionary<Guid, RaceSetScore>();
    }

    // Null when the series' RaceSets weren't loaded with its races.
    public RaceSet RaceSet { get; init; }

    // The RaceSet's position in the series, from 1.
    public int Number { get; init; }

    public HeatScoring HeatScoring { get; init; }

    // The heats that count (raced or preliminary), top heat first.
    public IReadOnlyList<Race> Heats { get; init; } = [];

    // Every heat of the RaceSet in the series, sailed or not, top heat first.
    public IReadOnlyList<Race> AllHeats { get; init; } = [];

    public RaceSetResult Result { get; init; }

    // The counts for a boat with no result in the RaceSet: as a DNC in its lowest heat.
    public HeatCounts LowestHeatCounts { get; init; }

    // A RaceSet whose heats were scored separately in more than one heat (HMS Race 1). HMS
    // leaves it out of ties and redress averages once there are other races (1.5(c), 1.8(c)).
    public bool IsSeparateHeats => HeatScoring == HeatScoring.Separately && Heats.Count > 1;

    // The boat's scored result: in the highest heat it sailed. Null when it has none.
    public RaceSetScore ScoredResult(Guid competitorId) =>
        _scored.TryGetValue(competitorId, out var score) ? score : null;

    // The counts the boat's code formula reads.
    public HeatCounts CountsFor(Guid competitorId) =>
        ScoredResult(competitorId)?.Counts ?? LowestHeatCounts;

    // The start the boat is scored in ("B"), or null.
    public string StartNameFor(Guid competitorId) =>
        ScoredResult(competitorId) is { } score && score.HeatIndex < Heats.Count
            ? Heats[score.HeatIndex].StartName
            : null;

    // HMS 1.5(c), 1.8(c): true when this race is a RaceSet scored in separate heats and the
    // boat has races that aren't, so it is left out of ties and redress averages.
    public static bool IsLeftOut(Race race, IEnumerable<Race> boatsRaces) =>
        IsSeparate(race) && boatsRaces.Any(r => !IsSeparate(r));

    private static bool IsSeparate(Race race) => race is RaceSetColumn { IsSeparateHeats: true };
}
