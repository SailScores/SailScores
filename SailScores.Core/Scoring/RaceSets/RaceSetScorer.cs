using System;
using System.Collections.Generic;
using System.Linq;
using SailScores.Core.Model;

namespace SailScores.Core.Scoring.RaceSets;

// One heat of a RaceSet: its race and the results recorded in it. A heat's results are the boats
// scheduled to sail in it, including those that didn't come to the start (DNC).
public sealed class RaceSetHeat
{
    public Race Race { get; init; }

    public IReadOnlyList<Score> Scores { get; init; } = [];
}

// What the scorer needs to know about a result's code. The calculator answers from its score
// codes.
public interface IRaceSetCodes
{
    // The boat keeps its finishing place, and so do the boats behind it: a place with no code,
    // or a code such as RDG that doesn't move other boats. A code such as DNF or DSQ puts the
    // boat at the bottom of its heat instead (HMS 2.3, 3.3(b)).
    bool TakesPlace(Score score);

    // Tied with the boat finishing just ahead (the TIE code), as well as boats with the same
    // place.
    bool IsTie(Score score);

    // Counts as scheduled to sail in its heat. HMS: every result but WDN, which is withdrawn
    // from those scheduled to sail (HMS 1.3).
    bool IsScheduled(Score score);
}

// One recorded result after the RaceSet is scored.
public sealed class RaceSetScore
{
    public Score Score { get; init; }

    // 0 is the top heat (HMS heat A).
    public int HeatIndex { get; init; }

    // The boat also has a result in a higher heat of this RaceSet, so it was promoted: this
    // finish is kept for the record (shown as UP) and not scored (HMS 3.3(a)).
    public bool Promoted { get; init; }

    // The points from the boat's place in the order of finishing places, tied places averaged
    // (RRS A7, HMS 1.5(b)). Null for a promoted result and for a result that doesn't take a
    // place; those, and codes such as RDG that replace the points, are scored by the code's
    // formula.
    public decimal? PlacePoints { get; init; }

    // The place in the order of finishing places: run on, counting on from the heats above;
    // tied boats share the first of their places. Null when PlacePoints is.
    public int? Place { get; init; }

    // The counts for the code formulas (HEAT+, HEAT+ LOW, EVT+).
    public HeatCounts Counts { get; init; }
}

public enum RaceSetProblemKind
{
    // The same boat is recorded more than once in one heat.
    RecordedTwiceInHeat,

    // The heats are scored separately, but the boat is recorded in more than one of them.
    InSeveralSeparateHeats
}

public sealed record RaceSetProblem(RaceSetProblemKind Kind, Guid CompetitorId, int HeatIndex);

public sealed class RaceSetResult
{
    // Every recorded result, promoted ones included, heat by heat.
    public IReadOnlyList<RaceSetScore> All { get; init; } = [];

    // The result each boat is scored by: its result in the highest heat it sailed. One per
    // boat, even for a boat recorded in several heats scored separately (a problem).
    public IReadOnlyList<RaceSetScore> Scored => All
        .Where(s => !s.Promoted)
        .GroupBy(s => s.Score.CompetitorId)
        .Select(g => g.OrderBy(s => s.HeatIndex).First())
        .ToList();

    public IReadOnlyList<RaceSetProblem> Problems { get; init; } = [];
}

// Scores one RaceSet's heats: which results are promoted, each boat's place in the order of
// finishing places, and the counts its code formula needs. Implements HMS 2.3, 2.4 and 3.3;
// code points (3.4) come from the code formulas reading the counts. See
// docs/ScoringSystems/Hms2022.md.
//
// Promotion comes from the results, not a promote count: a boat is promoted from a heat when it
// also has a result in a higher heat of the RaceSet. So any number can be promoted from a heat,
// including a boat promoted by redress, which has a result only in the heat above.
//
// Run on, each heat's places continue from the heat above's last possible score, so boats in a
// lower heat score as if every boat scheduled in the heats above had finished correctly (the
// Advice Notes' 16 boat example).
public static class RaceSetScorer
{
    // heats: top heat first. eventBoats: the boats competing in the event. unrecordedBoats: the
    // event's boats with no result in any heat. They weren't withdrawn, so they count as
    // scheduled in the lowest heat, where they score DNC.
    public static RaceSetResult Score(
        IReadOnlyList<RaceSetHeat> heats,
        HeatScoring scoring,
        int eventBoats,
        IRaceSetCodes codes,
        int unrecordedBoats = 0)
    {
        ArgumentNullException.ThrowIfNull(heats);
        ArgumentNullException.ThrowIfNull(codes);

        var problems = new List<RaceSetProblem>();
        var heatResults = heats.Select((h, i) => UniqueResults(h, i, problems)).ToList();

        var topHeat = TopHeats(heatResults, scoring, problems);

        // Promotion only happens when heats are run on.
        bool IsPromoted(Score score, int heatIndex) =>
            scoring == HeatScoring.RunOn && topHeat[score.CompetitorId] < heatIndex;

        var scheduled = heatResults
            .Select((results, i) => results.Count(s => !IsPromoted(s, i) && codes.IsScheduled(s)))
            .ToList();
        int lowestHeat = AddUnrecorded(scheduled, unrecordedBoats);
        int largestHeat = scheduled.DefaultIfEmpty(0).Max();

        var all = new List<RaceSetScore>();
        int offset = 0;
        for (int i = 0; i < heatResults.Count; i++)
        {
            int heatOffset = scoring == HeatScoring.RunOn ? offset : 0;
            var counts = new HeatCounts(
                scoring,
                HeatLast: heatOffset + scheduled[i],
                LargestHeat: largestHeat,
                IsLowestHeat: i == lowestHeat,
                EventBoats: eventBoats);

            var scoredHere = heatResults[i].Where(s => !IsPromoted(s, i)).ToList();
            var places = Places(scoredHere, codes, heatOffset);

            foreach (var score in heatResults[i])
            {
                bool promoted = IsPromoted(score, i);
                var place = promoted ? default : places.GetValueOrDefault(score);
                all.Add(new RaceSetScore
                {
                    Score = score,
                    HeatIndex = i,
                    Promoted = promoted,
                    PlacePoints = place.Points,
                    Place = place.Place,
                    Counts = counts
                });
            }

            offset += scheduled[i];
        }

        return new RaceSetResult { All = all, Problems = problems };
    }

    // The highest heat each boat has a result in. Heats scored separately: a boat in more than
    // one of them is a problem.
    private static Dictionary<Guid, int> TopHeats(
        List<List<Score>> heatResults, HeatScoring scoring, List<RaceSetProblem> problems)
    {
        var topHeat = new Dictionary<Guid, int>();
        for (int i = 0; i < heatResults.Count; i++)
        {
            foreach (var score in heatResults[i])
            {
                if (topHeat.TryAdd(score.CompetitorId, i))
                {
                    continue;
                }
                if (scoring == HeatScoring.Separately)
                {
                    problems.Add(new RaceSetProblem(
                        RaceSetProblemKind.InSeveralSeparateHeats, score.CompetitorId, i));
                }
            }
        }
        return topHeat;
    }

    // Counts the unrecorded boats as scheduled in the lowest heat with scheduled boats (the last
    // heat when none has any), and returns that heat's index: -1 when there are none.
    private static int AddUnrecorded(List<int> scheduled, int unrecordedBoats)
    {
        int lowestHeat = scheduled.FindLastIndex(n => n > 0);
        if (unrecordedBoats > 0 && scheduled.Count > 0)
        {
            if (lowestHeat < 0)
            {
                lowestHeat = scheduled.Count - 1;
            }
            scheduled[lowestHeat] += unrecordedBoats;
        }
        return lowestHeat;
    }

    // The heat's results, one per boat; a boat recorded again in the heat is a problem and only
    // its first result is used.
    private static List<Score> UniqueResults(RaceSetHeat heat, int heatIndex, List<RaceSetProblem> problems)
    {
        var seen = new HashSet<Guid>();
        var results = new List<Score>();
        foreach (var score in heat?.Scores ?? [])
        {
            if (score == null)
            {
                continue;
            }
            if (!seen.Add(score.CompetitorId))
            {
                problems.Add(new RaceSetProblem(
                    RaceSetProblemKind.RecordedTwiceInHeat, score.CompetitorId, heatIndex));
                continue;
            }
            results.Add(score);
        }
        return results;
    }

    // Places and points for the results that take a place: offset plus the place among them,
    // tied places sharing the first place and the average of the places they cover (RRS A7).
    private static Dictionary<Score, (decimal? Points, int? Place)> Places(
        IReadOnlyList<Score> results, IRaceSetCodes codes, int offset)
    {
        var placed = results
            .Where(codes.TakesPlace)
            .OrderBy(s => s.Place)
            .ToList();

        // Groups of tied results, in finishing order.
        var groups = new List<List<Score>>();
        foreach (var score in placed)
        {
            var last = groups.LastOrDefault();
            bool tied = last != null
                && (last[0].Place == score.Place || codes.IsTie(score));
            if (tied)
            {
                last.Add(score);
            }
            else
            {
                groups.Add([score]);
            }
        }

        var points = new Dictionary<Score, (decimal? Points, int? Place)>();
        int place = 1;
        foreach (var group in groups)
        {
            // Places place .. place + count - 1, averaged.
            decimal shared = place + (group.Count - 1) / 2m;
            foreach (var score in group)
            {
                points[score] = (offset + shared, offset + place);
            }
            place += group.Count;
        }
        return points;
    }
}
