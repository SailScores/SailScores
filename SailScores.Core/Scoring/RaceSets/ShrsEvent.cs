using System;
using System.Collections.Generic;
using System.Linq;
using SailScores.Api.Enumerations;
using SailScores.Core.Model;

namespace SailScores.Core.Scoring.RaceSets;

// A finals fleet as the series' finals RaceSets record it: the name and rank of its heats, and
// the finals races it has sailed or has scheduled.
public sealed record ShrsFleetInfo(string Name, int Rank, int Races);

// A boat's heat for the next qualifying race, from its place in this one (SHRS 3.1 ii).
public sealed record ShrsNextHeat(Guid CompetitorId, string SailNumber, int Position, string Place, int Heat);

// What the SHRS scorer pages read from a series' RaceSets (docs/ScoringSystems/Shrs2026.md).
// Scoring has its own view in ShrsCalculator; this is for showing and checking.
public static class ShrsEvent
{
    public static bool IsFinal(RaceSet raceSet) => raceSet?.Settings?.IsFinal ?? false;

    // "Race 3" for the third qualifying RaceSet, "Final 2" for the second finals RaceSet.
    public static string Title(IEnumerable<RaceSet> raceSets, RaceSet raceSet, string raceSetLabel)
    {
        var final = IsFinal(raceSet);
        var number = (raceSets ?? [])
            .Where(rs => IsFinal(rs) == final && rs.Number <= raceSet.Number)
            .Select(rs => rs.Id)
            .Distinct()
            .Count();
        return final ? $"Final {Math.Max(number, 1)}" : $"{raceSetLabel} {Math.Max(number, 1)}";
    }

    // The finals fleets, Gold first, each with the finals RaceSets it has a heat in that wasn't
    // abandoned. Empty before any finals race exists.
    public static IReadOnlyList<ShrsFleetInfo> Fleets(IEnumerable<RaceSet> raceSets)
    {
        var heats = (raceSets ?? [])
            .Where(IsFinal)
            .SelectMany(rs => (rs.Races ?? []).Select(r => (RaceSet: rs, Heat: r)))
            .Where(x => !String.IsNullOrWhiteSpace(x.Heat.StartName))
            .ToList();
        return heats
            .GroupBy(x => x.Heat.StartName.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(g => new ShrsFleetInfo(
                g.First().Heat.StartName.Trim(),
                g.Min(x => x.Heat.StartRank ?? int.MaxValue),
                g.Where(x => x.Heat.State != RaceState.Abandoned).Select(x => x.RaceSet.Id).Distinct().Count()))
            .OrderBy(f => f.Rank)
            .ThenBy(f => f.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    // The movement method the last qualifying race was divided by (the table when none was
    // chosen): the next race moves the same way.
    public static ShrsMovementMethod Movement(IEnumerable<RaceSet> raceSets) =>
        (raceSets ?? []).Where(rs => !IsFinal(rs)).OrderBy(rs => rs.Number)
            .Select(rs => rs.Settings?.Movement).LastOrDefault(m => m != null) ?? ShrsMovementMethod.Table;

    // The heats a qualifying race needs: as many as the race before had, or for Race 1 enough
    // for the boats at 20 a heat (2.1).
    public static int QualifyingHeatCount(IEnumerable<RaceSet> raceSets, int boats)
    {
        var last = (raceSets ?? []).Where(rs => !IsFinal(rs)).OrderBy(rs => rs.Number).LastOrDefault();
        var count = last?.Races?.Count ?? 0;
        return count > 0 ? count : Math.Max(1, ShrsMovement.HeatCount(Math.Max(boats, 1)));
    }

    // Each boat of a scored qualifying heat with the heat it sails in the next race: its position
    // in the heat (places, then codes in SHRS order, 3.1 iii and iv) and the movement table for
    // the next race's heat count. Heat numbers are the heats' ranks (heat 1 the top).
    public static IReadOnlyList<ShrsNextHeat> NextHeats(Race heat, int nextHeatCount, Func<Guid, string> sailNumber,
        ShrsMovementMethod method = ShrsMovementMethod.Table)
    {
        if (heat?.StartRank is not int heatNumber || nextHeatCount < 1 || !(heat.Scores?.Count > 0))
        {
            return [];
        }
        var ordered = ShrsMovement.HeatOrder(heat.Scores.Select(s => new ShrsHeatResult(
            s.CompetitorId,
            s.Place,
            s.Code,
            sailNumber(s.CompetitorId))));
        return ordered
            .Select((r, i) => new ShrsNextHeat(
                r.CompetitorId,
                r.SailNumber,
                i + 1,
                String.IsNullOrWhiteSpace(r.Code) ? r.Place?.ToString(System.Globalization.CultureInfo.InvariantCulture) : r.Code,
                ShrsMovement.NextHeat(Math.Min(heatNumber, nextHeatCount), i + 1, nextHeatCount, method)))
            .ToList();
    }
}
