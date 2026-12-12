using System;
using System.Collections.Generic;
using System.Linq;

namespace SailScores.Core.Scoring.TeamRacing;

// Which round robins' races the ranking counts. A round robin that doesn't count is used only
// to break ties between teams that all sailed each other in it (D4.3(b)).
public enum RoundRobinCounting
{
    // Every race sailed: a stage in progress, before any round robin is complete.
    AllRaces,

    // Only round robins with every race sailed: a stage in progress (decided 2026-11-30).
    CompleteRoundRobins,

    // RRS D4.3(b), for a stage that has ended: round robins with at least 80% of their races.
    EightyPercent
}

public sealed class RoundRobinOptions
{
    public RoundRobinCounting Counting { get; init; } = RoundRobinCounting.AllRaces;

    // Race wins deducted from each team (D3.3(a)). Deducted wins aren't given to another team.
    public IReadOnlyDictionary<Guid, decimal> WinsDeducted { get; init; }
}

// A team's line in the ranking. Wins are after any deduction. WinPercent and AveragePoints
// are null for a team that hasn't sailed.
public sealed record RoundRobinStanding(
    Guid TeamId,
    int Rank,
    int RacesSailed,
    decimal Wins,
    decimal WinsDeducted,
    decimal? WinPercent,
    decimal TotalPoints,
    decimal? AveragePoints);

// The steps of RRS D4.4(a); NotBroken is step 5, a sail-off or a game of chance, which
// scoring can't decide.
public enum TieBreakStep
{
    WinsBetweenTiedTeams,
    PointsBetweenTiedTeams,
    LastRaceBetweenTiedTeams,
    PointsAgainstCommonOpponents,
    NotBroken
}

public sealed record TieBreakValue(Guid TeamId, decimal? Value);

// How a tie was broken. Place is the first place the tied teams share; TeamIds are in the
// order the step left them. Values are each team's value for the step (a percentage or an
// average); RaceId is the race step 3 used.
public sealed record TieBreakNote(
    int Place,
    IReadOnlyList<Guid> TeamIds,
    TieBreakStep Step,
    IReadOnlyList<TieBreakValue> Values,
    Guid? RaceId);

// A round robin of the stage: each team sailing each other team once (D4.1(c)). A race is in
// the round robin of its pairing's meeting: the second race between two teams is in round
// robin 2.
public sealed record RoundRobinProgress(int Number, int Scheduled, int Sailed, bool Counted);

// The row team's race wins and races against the column team.
public sealed record HeadToHead(decimal Wins, int Races);

public sealed class RoundRobinRanking
{
    public IReadOnlyList<RoundRobinStanding> Standings { get; init; } = [];
    public IReadOnlyList<TieBreakNote> TieBreaks { get; init; } = [];

    // D4.3(a): teams that haven't sailed equal numbers of races are ranked by the percentage
    // of races won, not by wins.
    public bool RankedByPercentage { get; init; }

    public IReadOnlyList<RoundRobinProgress> RoundRobins { get; init; } = [];

    // Each race's round robin, by race. A race nobody finished has none: it doesn't take its
    // pairing's place in a round robin, so its resail does.
    public IReadOnlyDictionary<Guid, int> RoundRobinOf { get; init; } = new Dictionary<Guid, int>();

    // The races counted, by (row team, column team).
    public IReadOnlyDictionary<(Guid Team, Guid Opponent), HeadToHead> Grid { get; init; } =
        new Dictionary<(Guid, Guid), HeadToHead>();

    // Every race sailed that counts as a match, whether or not its round robin counts.
    public IReadOnlyDictionary<(Guid Team, Guid Opponent), HeadToHead> GridAllRaces { get; init; } =
        new Dictionary<(Guid, Guid), HeadToHead>();
}

// Ranks a round-robin group (RRS D4.3 and D4.4): by race wins, or by the percentage won when
// teams haven't sailed equal numbers of races; ties broken with the stage's results only.
public static class RoundRobinRanker
{
    public static RoundRobinRanking Rank(
        IEnumerable<Guid> teamIds,
        IEnumerable<TeamRaceResult> races,
        RoundRobinOptions options = null)
    {
        options ??= new RoundRobinOptions();
        var teams = (teamIds ?? []).Distinct().ToList();
        var all = (races ?? [])
            .Where(r => r?.Race != null && teams.Contains(r.Race.PortTeamId) && teams.Contains(r.Race.StarboardTeamId))
            .OrderBy(r => r.Race.Sequence)
            .ToList();

        // Each race's round robin: its pairing's meeting, counting races still to sail. A race
        // nobody finished isn't a meeting.
        var meetings = new Dictionary<(Guid, Guid), int>();
        var roundRobinOf = new Dictionary<TeamRaceResult, int>();
        foreach (var result in all.Where(r => !r.NoFinisher))
        {
            var pair = Pair(result.Race.PortTeamId, result.Race.StarboardTeamId);
            meetings[pair] = meetings.GetValueOrDefault(pair) + 1;
            roundRobinOf[result] = meetings[pair];
        }

        var scheduled = teams.Count * (teams.Count - 1) / 2;
        var sailed = all.Where(r => r.Counts).ToList();
        var progress = roundRobinOf.Values.Distinct().OrderBy(n => n)
            .Select(n =>
            {
                var count = sailed.Count(r => roundRobinOf[r] == n);
                var counted = options.Counting switch
                {
                    RoundRobinCounting.CompleteRoundRobins => count >= scheduled,
                    // D4.3(b): at least 80% of its races.
                    RoundRobinCounting.EightyPercent => count * 5 >= scheduled * 4,
                    _ => true
                };
                return new RoundRobinProgress(n, scheduled, count, counted);
            })
            .ToList();
        var countedNumbers = progress.Where(p => p.Counted).Select(p => p.Number).ToHashSet();
        var counted = sailed.Where(r => countedNumbers.Contains(roundRobinOf[r])).ToList();
        var excluded = sailed.Where(r => !countedNumbers.Contains(roundRobinOf[r])).ToList();

        var stats = teams.ToDictionary(t => t, t => Stats(t, counted, options));
        var byPercentage = stats.Values.Select(s => s.Races).Distinct().Count() > 1;
        decimal Key(Guid t) => byPercentage ? stats[t].Percent ?? -1m : stats[t].Wins;

        var context = new TieContext(counted, excluded, roundRobinOf);
        var ordered = new List<List<Guid>>();
        var place = 1;
        foreach (var group in teams.GroupBy(Key).OrderByDescending(g => g.Key))
        {
            var tied = group.OrderBy(teams.IndexOf).ToList();
            var groups = tied.Count == 1 ? [tied] : context.Break(tied, place);
            ordered.AddRange(groups);
            place += tied.Count;
        }

        var standings = new List<RoundRobinStanding>();
        place = 1;
        foreach (var group in ordered)
        {
            foreach (var team in group.OrderBy(teams.IndexOf))
            {
                var s = stats[team];
                standings.Add(new RoundRobinStanding(team, place, s.Races, s.Wins, s.Deducted, s.Percent, s.Points,
                    s.Races > 0 ? s.Points / s.Races : null));
            }
            place += group.Count;
        }

        return new RoundRobinRanking
        {
            Standings = standings,
            TieBreaks = context.Notes,
            RankedByPercentage = byPercentage,
            RoundRobins = progress,
            RoundRobinOf = roundRobinOf.ToDictionary(kvp => kvp.Key.Race.RaceId, kvp => kvp.Value),
            Grid = Grid(teams, counted),
            GridAllRaces = Grid(teams, sailed)
        };
    }

    private sealed record TeamStats(int Races, decimal Wins, decimal Deducted, decimal? Percent, decimal Points);

    private static TeamStats Stats(Guid team, List<TeamRaceResult> counted, RoundRobinOptions options)
    {
        var races = counted.Where(r => r.Race.Includes(team)).ToList();
        var deducted = options.WinsDeducted?.GetValueOrDefault(team) ?? 0m;
        var wins = races.Count(r => r.WinnerTeamId == team) - deducted;
        return new TeamStats(
            races.Count,
            wins,
            deducted,
            races.Count > 0 ? wins / races.Count : null,
            races.Sum(r => r.PointsFor(team)));
    }

    private static Dictionary<(Guid, Guid), HeadToHead> Grid(List<Guid> teams, List<TeamRaceResult> counted)
    {
        var grid = new Dictionary<(Guid, Guid), HeadToHead>();
        foreach (var team in teams)
        {
            foreach (var opponent in teams.Where(o => o != team))
            {
                var between = counted.Where(r => r.Race.IsBetween(team, opponent)).ToList();
                if (between.Count > 0)
                {
                    grid[(team, opponent)] = new HeadToHead(between.Count(r => r.WinnerTeamId == team), between.Count);
                }
            }
        }
        return grid;
    }

    private static (Guid, Guid) Pair(Guid a, Guid b) => a.CompareTo(b) <= 0 ? (a, b) : (b, a);

    // RRS D4.4, using the stage's results only.
    private sealed class TieContext
    {
        private readonly List<TeamRaceResult> _counted;
        private readonly List<TeamRaceResult> _excluded;
        private readonly Dictionary<TeamRaceResult, int> _roundRobinOf;

        public List<TieBreakNote> Notes { get; } = [];

        public TieContext(List<TeamRaceResult> counted, List<TeamRaceResult> excluded,
            Dictionary<TeamRaceResult, int> roundRobinOf)
        {
            _counted = counted;
            _excluded = excluded;
            _roundRobinOf = roundRobinOf;
        }

        // The tied teams in order, as groups; a group of more than one is a tie that remains.
        public List<List<Guid>> Break(List<Guid> tied, int place)
        {
            var races = RacesFor(tied);
            if (AllSailedEachOther(tied, races))
            {
                // (a)(1) Percentage of races won between the tied teams, highest first.
                var split = Split(tied, t => PercentWonBetween(t, tied, races), highestFirst: true,
                    TieBreakStep.WinsBetweenTiedTeams, place);
                if (split != null)
                {
                    return Continue(split, place);
                }
                // (a)(2) Average points per race between the tied teams, lowest first.
                split = Split(tied, t => AveragePointsBetween(t, tied, races), highestFirst: false,
                    TieBreakStep.PointsBetweenTiedTeams, place);
                if (split != null)
                {
                    return Continue(split, place);
                }
                // (a)(3) Two teams: the winner of the last race between them.
                if (tied.Count == 2)
                {
                    var last = races.Where(r => r.Race.IsBetween(tied[0], tied[1]))
                        .OrderBy(r => r.Race.Sequence)
                        .LastOrDefault();
                    if (last?.WinnerTeamId is Guid winner)
                    {
                        var order = new List<Guid> { winner, tied.Single(t => t != winner) };
                        Notes.Add(new TieBreakNote(place, order, TieBreakStep.LastRaceBetweenTiedTeams, [],
                            last.Race.RaceId));
                        return [[order[0]], [order[1]]];
                    }
                }
            }

            // (a)(4), or (b): average points per race against common opponents, lowest first.
            var common = CommonOpponents(tied, races);
            if (common.Count > 0)
            {
                var split = Split(tied, t => AveragePointsAgainst(t, common, races), highestFirst: false,
                    TieBreakStep.PointsAgainstCommonOpponents, place);
                if (split != null)
                {
                    return Continue(split, place);
                }
            }

            // (a)(5): a sail-off or a game of chance, which scoring can't decide.
            Notes.Add(new TieBreakNote(place, tied, TieBreakStep.NotBroken, [], null));
            return [tied];
        }

        // D4.4(c): a tie partly broken starts again for the teams still tied.
        private List<List<Guid>> Continue(List<List<Guid>> split, int place)
        {
            var result = new List<List<Guid>>();
            foreach (var group in split)
            {
                result.AddRange(group.Count == 1 ? [group] : Break(group, place));
                place += group.Count;
            }
            return result;
        }

        // Groups by the value, best first, noting the step; null when it doesn't separate them.
        private List<List<Guid>> Split(List<Guid> tied, Func<Guid, decimal?> value, bool highestFirst,
            TieBreakStep step, int place)
        {
            var values = tied.Select(t => new TieBreakValue(t, value(t))).ToList();
            if (values.Select(v => v.Value).Distinct().Count() < 2)
            {
                return null;
            }
            // A team without a value goes last.
            decimal Sort(TieBreakValue v) => v.Value ?? (highestFirst ? decimal.MinValue : decimal.MaxValue);
            var groups = (highestFirst
                    ? values.GroupBy(Sort).OrderByDescending(g => g.Key)
                    : values.GroupBy(Sort).OrderBy(g => g.Key))
                .Select(g => g.Select(v => v.TeamId).ToList())
                .ToList();
            var order = groups.SelectMany(g => g).ToList();
            Notes.Add(new TieBreakNote(place, order, step,
                order.Select(t => values.Single(v => v.TeamId == t)).ToList(), null));
            return groups;
        }

        // The counted races, and the races of any round robin that didn't count (D4.3(b)) in
        // which all the tied teams sailed each other.
        private List<TeamRaceResult> RacesFor(List<Guid> tied)
        {
            var races = new List<TeamRaceResult>(_counted);
            foreach (var group in _excluded.GroupBy(r => _roundRobinOf[r]))
            {
                if (AllSailedEachOther(tied, group.ToList()))
                {
                    races.AddRange(group);
                }
            }
            return races;
        }

        private static bool AllSailedEachOther(List<Guid> tied, List<TeamRaceResult> races) =>
            tied.SelectMany((a, i) => tied.Skip(i + 1).Select(b => (a, b)))
                .All(p => races.Any(r => r.Race.IsBetween(p.a, p.b)));

        private static decimal? PercentWonBetween(Guid team, List<Guid> tied, List<TeamRaceResult> races)
        {
            var between = Between(team, tied, races);
            return between.Count == 0 ? null : (decimal)between.Count(r => r.WinnerTeamId == team) / between.Count;
        }

        private static decimal? AveragePointsBetween(Guid team, List<Guid> tied, List<TeamRaceResult> races)
        {
            var between = Between(team, tied, races);
            return between.Count == 0 ? null : between.Sum(r => r.PointsFor(team)) / between.Count;
        }

        private static List<TeamRaceResult> Between(Guid team, List<Guid> tied, List<TeamRaceResult> races) =>
            races.Where(r => tied.Any(o => o != team && r.Race.IsBetween(team, o))).ToList();

        // Teams other than the tied ones that every tied team has sailed against.
        private static List<Guid> CommonOpponents(List<Guid> tied, List<TeamRaceResult> races)
        {
            var sets = tied.Select(t => races
                    .Where(r => r.Race.Includes(t))
                    .Select(r => r.Race.PortTeamId == t ? r.Race.StarboardTeamId : r.Race.PortTeamId)
                    .Where(o => !tied.Contains(o))
                    .ToHashSet())
                .ToList();
            return sets.Count == 0 ? [] : sets.Skip(1).Aggregate(sets[0], (a, b) => { a.IntersectWith(b); return a; }).ToList();
        }

        private static decimal? AveragePointsAgainst(Guid team, List<Guid> opponents, List<TeamRaceResult> races)
        {
            var against = races.Where(r => opponents.Any(o => r.Race.IsBetween(team, o))).ToList();
            return against.Count == 0 ? null : against.Sum(r => r.PointsFor(team)) / against.Count;
        }
    }
}
