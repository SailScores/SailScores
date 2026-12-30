using System;
using System.Collections.Generic;
using System.Linq;
using SailScores.Api.Enumerations;
using SailScores.Core.FlatModel;
using SailScores.Core.Model;
using SailScores.Core.Scoring.Tiebreaks;

namespace SailScores.Core.Scoring.RaceSets;

// The boats that move up from a heat run on, worked out from its results.
public sealed class PromotionResult
{
    public static readonly PromotionResult None = new();

    // Move up: the first finishers, ties at the boundary broken by the tie-break.
    public IReadOnlyList<Guid> MovingUp { get; init; } = [];

    // Tied for the last places moving up, and the tie-break doesn't separate them: the race
    // officer decides which move up (a coin toss, HMS 1.5(a)). TiedPlaces of them move up.
    public IReadOnlyList<Guid> Tied { get; init; } = [];
    public int TiedPlaces { get; init; }

    // Tied boats the tie-break put ahead of others in their dead heat: moving up on it.
    public IReadOnlyList<Guid> UpOnTieBreak { get; init; } = [];

    public bool IsDecided => Tied.Count == 0;

    public bool MayMoveUp(Guid competitorId) =>
        MovingUp.Contains(competitorId) || Tied.Contains(competitorId);
}

// HMS 3.2 and 3.6: the first finishers of a heat move up, as many as the promote count. A
// finisher has a place and no code, or the TIE code (tied with the boat ahead). Boats tied at the
// finishing line, by the same place or the TIE code, share the places they cover (RRS A7); when
// the promote count splits them, HMS 1.5(a) decides: the most first places in the event so far,
// then second places and so on, then the better score in the last race in which they differ
// (Race 1 left out when it had heats, 1.5(c)). A tie it can't break is the race officer's (a coin
// toss; scorer instructions 6.2, 6.7). See docs/ScoringSystems/Hms2022.md.
public static class HmsPromotion
{
    public const string TieCode = "TIE";

    // scores: the heat's results. isTieCode: whether a code ties its boat with the boat ahead
    // (null: the code named TIE). tieBreak: HMS 1.5(a) between two boats, 0 when still tied (null:
    // every tie is still tied).
    public static PromotionResult MovingUp(
        IEnumerable<Score> scores,
        int promoteCount,
        Func<string, bool> isTieCode = null,
        Comparison<Guid> tieBreak = null)
    {
        if (promoteCount < 1)
        {
            return PromotionResult.None;
        }
        isTieCode ??= IsTieCodeName;
        tieBreak ??= (_, _) => 0;

        var up = new List<Guid>();
        foreach (var group in DeadHeats(scores, isTieCode))
        {
            int left = promoteCount - up.Count;
            if (left <= 0)
            {
                break;
            }
            if (group.Count <= left)
            {
                up.AddRange(group);
                continue;
            }

            // The promote count splits this dead heat. LINQ's sort is stable, so boats the
            // tie-break can't separate stay in finishing order.
            var ordered = group.OrderBy(id => id, Comparer<Guid>.Create(tieBreak)).ToList();
            var last = ordered[left - 1];
            if (tieBreak(last, ordered[left]) != 0)
            {
                var decided = ordered.Take(left).ToList();
                up.AddRange(decided);
                return new PromotionResult { MovingUp = up, UpOnTieBreak = decided };
            }
            int start = ordered.FindIndex(id => tieBreak(id, last) == 0);
            int end = ordered.FindLastIndex(id => tieBreak(id, last) == 0);
            var ahead = ordered.Take(start).ToList();
            up.AddRange(ahead);
            return new PromotionResult
            {
                MovingUp = up,
                UpOnTieBreak = ahead,
                Tied = ordered.GetRange(start, end - start + 1),
                TiedPlaces = left - start
            };
        }
        return new PromotionResult { MovingUp = up };
    }

    // Whether the promote count splits a dead heat, so MovingUp needs the tie-break. Lets a
    // caller load the event's records only when they're needed.
    public static bool SplitsADeadHeat(IEnumerable<Score> scores, int promoteCount,
        Func<string, bool> isTieCode = null)
    {
        int count = 0;
        foreach (var group in DeadHeats(scores, isTieCode ?? IsTieCodeName))
        {
            if (count >= promoteCount)
            {
                return false;
            }
            if (count + group.Count > promoteCount)
            {
                return true;
            }
            count += group.Count;
        }
        return false;
    }

    // The heat's finishers in finishing order, grouped by dead heat: the same place, or the TIE
    // code (with the boat ahead), as RaceSetScorer groups them.
    private static List<List<Guid>> DeadHeats(IEnumerable<Score> scores, Func<string, bool> isTieCode)
    {
        bool IsTie(Score s) => !String.IsNullOrWhiteSpace(s.Code) && isTieCode(s.Code.Trim());
        var finishers = (scores ?? [])
            .Where(s => s != null && s.Place > 0 && (String.IsNullOrWhiteSpace(s.Code) || IsTie(s)))
            .OrderBy(s => s.Place)
            .ToList();

        var groups = new List<List<Guid>>();
        int? groupPlace = null;
        var seen = new HashSet<Guid>();
        foreach (var score in finishers)
        {
            if (!seen.Add(score.CompetitorId))
            {
                continue;
            }
            if (groups.Count > 0 && (groupPlace == score.Place || IsTie(score)))
            {
                groups[^1].Add(score.CompetitorId);
            }
            else
            {
                groups.Add([score.CompetitorId]);
                groupPlace = score.Place;
            }
        }
        return groups;
    }

    private static bool IsTieCodeName(string code) =>
        String.Equals(code, TieCode, StringComparison.OrdinalIgnoreCase);

    // For the tie-break (HmsDivision.EventTieBreak): each boat's races before RaceSet
    // beforeNumber, in order, with its place and its points. A code counts as the place its whole
    // points stand for (HmsMostPlaces.PlaceOfPoints); TIE keeps the boat's place.
    // Race 1 is left out when it had more than one heat (HMS 1.5(c)). results: the series' saved
    // results.
    public static Dictionary<Guid, IReadOnlyList<(int? Place, decimal? Points)>> Records(
        FlatResults results, IEnumerable<RaceSet> raceSets, int beforeNumber)
    {
        var counted = (raceSets ?? [])
            .Where(rs => rs.Number < beforeNumber
                && (rs.Races ?? []).Any(r => (r.Scores?.Count ?? 0) > 0))
            .Where(rs => !((rs.Settings?.HeatScoring ?? RaceSetSettings.DefaultHeatScoring(rs.Number))
                    == HeatScoring.Separately
                && (rs.Races ?? []).Count(r => r.State != RaceState.Abandoned) > 1))
            .OrderBy(rs => rs.Number)
            .Select(rs => rs.Id)
            .ToList();
        return (results?.CalculatedScores ?? [])
            .GroupBy(cs => cs.CompetitorId)
            .ToDictionary(
                g => g.Key,
                g => (IReadOnlyList<(int? Place, decimal? Points)>)counted.Select(id =>
                {
                    var score = g.First().Scores?.FirstOrDefault(s => s.RaceId == id);
                    return (PlaceFor(score), score?.ScoreValue);
                }).ToList());
    }

    private static int? PlaceFor(FlatCalculatedScore score)
    {
        if (score == null)
        {
            return null;
        }
        return String.IsNullOrWhiteSpace(score.Code) || IsTieCodeName(score.Code.Trim())
            ? score.Place
            : HmsMostPlaces.PlaceOfPoints(score.ScoreValue);
    }

    // Each boat's rank by the tie-break, 0 the best; boats it can't separate share a rank.
    public static Dictionary<Guid, int> Ranks(IEnumerable<Guid> boats, Comparison<Guid> tieBreak)
    {
        var ordered = (boats ?? []).Distinct().OrderBy(id => id, Comparer<Guid>.Create(tieBreak)).ToList();
        var ranks = new Dictionary<Guid, int>();
        for (int i = 0; i < ordered.Count; i++)
        {
            ranks[ordered[i]] = i > 0 && tieBreak(ordered[i - 1], ordered[i]) == 0
                ? ranks[ordered[i - 1]]
                : i;
        }
        return ranks;
    }
}
