using SailScores.Api.Enumerations;
using SailScores.Core.FlatModel;
using SailScores.Core.Model;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SailScores.Core.Scoring.TeamRacing;

// What the team step needs besides the boats' scored results: the teams, each race's sides and
// flight, and which boats each race's results list.
public sealed class TeamSetup
{
    // The teams of the series' regatta (or of its races' sides), each with its boats.
    public IReadOnlyList<Team> Teams { get; init; } = [];

    // Each race's sides and flight, by race. A race not listed has no sides.
    public IReadOnlyDictionary<Guid, RaceSides> Sides { get; init; } = new Dictionary<Guid, RaceSides>();

    // The boats with a result in each race, by race. The series' scoring gives every other
    // boat a score too (the default code), which isn't a boat in the race.
    public IReadOnlyDictionary<Guid, IReadOnlyCollection<Guid>> Entries { get; init; } =
        new Dictionary<Guid, IReadOnlyCollection<Guid>>();

    public int BoatsPerTeam { get; init; } = Systems.TeamRacingAppendixD.DefaultBoatsPerTeam;

    // Marked completed by the scorer: the 80% rule applies (D4.3(b)).
    public bool IsCompleted { get; init; }

    // Where the stage shows among the regatta's stages (1 first), copied to the results.
    public int? DisplayOrder { get; init; }

    // Race wins deducted from teams in the stage (D3.3(a)).
    public IReadOnlyList<FlatTeamPenalty> Penalties { get; init; } = [];

    // The earlier stage's saved races (its own and those it carried), when results carry
    // forward. Those between this stage's teams count here.
    public Guid? CarriedFromSeriesId { get; init; }
    public string CarriedFromName { get; init; }
    public IReadOnlyList<FlatTeamRace> CarriedRaces { get; init; } = [];
}

// The team step: decides each race from the boats' scores (D3.4) and ranks the stage (D4.3,
// D4.4), with any races carried forward from an earlier stage and any wins deducted, as saved
// results.
public static class TeamResultsBuilder
{
    public static FlatTeamResults Build(FlatResults results, TeamSetup setup)
    {
        ArgumentNullException.ThrowIfNull(results);
        ArgumentNullException.ThrowIfNull(setup);

        var teamOf = new Dictionary<Guid, Guid>();
        foreach (var team in setup.Teams)
        {
            foreach (var member in team.MemberIds ?? [])
            {
                teamOf.TryAdd(member, team.Id);
            }
        }
        var flat = new FlatTeamResults
        {
            BoatsPerTeam = setup.BoatsPerTeam,
            IsCompleted = setup.IsCompleted,
            DisplayOrder = setup.DisplayOrder
        };

        var races = (results.Races ?? [])
            .Where(r => r != null && r.State != RaceState.Abandoned)
            .OrderBy(r => r.Date)
            .ThenBy(r => r.Order)
            .ToList();

        var scored = new List<(FlatTeamRace Card, TeamRaceResult Result)>();
        var sequence = 0;
        var inFlight = new Dictionary<int, int>();
        foreach (var race in races)
        {
            sequence++;
            setup.Sides.TryGetValue(race.Id, out var sides);
            if (sides?.PortTeamId is not Guid port || sides.StarboardTeamId is not Guid starboard)
            {
                flat.RacesWithoutTeams.Add(race.Id);
                continue;
            }

            var sailed = race.State is null or RaceState.Raced or RaceState.Preliminary;
            var entries = setup.Entries.TryGetValue(race.Id, out var e) ? e : [];
            var boats = entries
                .Select(id => Boat(results, race.Id, id, teamOf, port, starboard))
                .OrderBy(b => b.Place ?? int.MaxValue)
                .ThenBy(b => b.Points ?? decimal.MaxValue)
                .ToList();
            LeaveOutBoatsOnNeitherTeam(boats);

            var teamRace = new TeamRace(race.Id, sequence, port, starboard, sailed,
                boats.Where(b => b.Side.HasValue)
                    .Select(b => new TeamRaceBoat(b.CompetitorId, b.Side.Value, b.Place, b.Points ?? 0m))
                    .ToList());
            var result = TeamRaceScorer.Score(teamRace, setup.BoatsPerTeam);

            string label;
            if (sides.Flight is int flight)
            {
                inFlight[flight] = inFlight.GetValueOrDefault(flight) + 1;
                label = $"{flight}.{inFlight[flight]}";
            }
            else
            {
                label = sequence.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }

            var card = new FlatTeamRace
            {
                RaceId = race.Id,
                Label = label,
                Flight = sides.Flight,
                Date = race.Date,
                PortTeamId = port,
                StarboardTeamId = starboard,
                Sailed = sailed,
                NoFinisher = result.NoFinisher,
                PortPoints = result.PortPoints,
                StarboardPoints = result.StarboardPoints,
                WinnerTeamId = result.WinnerTeamId,
                WonWithoutFirstPlace = result.WonWithoutFirstPlace,
                Boats = boats
            };
            scored.Add((card, result));
        }

        // The stage's teams: those sailing, or to sail, its races, in the event's order.
        var stageTeamIds = scored.SelectMany(s => new[] { s.Card.PortTeamId, s.Card.StarboardTeamId }).ToHashSet();
        var teams = setup.Teams
            .Where(t => stageTeamIds.Contains(t.Id))
            .OrderBy(t => t.Order)
            .ThenBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        // A team from another regatta (sides set before a team was moved) is listed by its id.
        foreach (var missing in stageTeamIds.Where(id => teams.All(t => t.Id != id)))
        {
            teams.Add(new Team { Id = missing, Name = "Unknown team" });
        }
        flat.Teams = teams.Select(t => new FlatTeam
        {
            Id = t.Id,
            Name = t.Name,
            ShortName = t.ShortName,
            Order = t.Order
        }).ToList();

        // Races carried forward: the earlier stage's sailed races between two of this stage's
        // teams, ranked as if sailed before this stage's own races (D4.3).
        var carried = (setup.CarriedRaces ?? [])
            .Where(r => r != null && r.Sailed && !r.NoFinisher
                && stageTeamIds.Contains(r.PortTeamId) && stageTeamIds.Contains(r.StarboardTeamId))
            .ToList();
        var inputs = new List<(FlatTeamRace Card, TeamRaceResult Result)>();
        foreach (var race in carried)
        {
            race.CarriedFrom ??= setup.CarriedFromName;
            var winner = race.WinnerTeamId == race.PortTeamId ? TeamSide.Port
                : race.WinnerTeamId == race.StarboardTeamId ? TeamSide.Starboard
                : (TeamSide?)null;
            inputs.Add((race, new TeamRaceResult
            {
                Race = new TeamRace(race.RaceId, inputs.Count + 1, race.PortTeamId, race.StarboardTeamId, true, []),
                PortPoints = race.PortPoints,
                StarboardPoints = race.StarboardPoints,
                Winner = winner,
                WonWithoutFirstPlace = race.WonWithoutFirstPlace
            }));
        }
        var offset = inputs.Count;
        inputs.AddRange(scored.Select(s =>
            (s.Card, s.Result with { Race = s.Result.Race with { Sequence = s.Result.Race.Sequence + offset } })));
        if (setup.CarriedFromSeriesId.HasValue)
        {
            flat.CarriedFromSeriesId = setup.CarriedFromSeriesId;
            flat.CarriedFromName = setup.CarriedFromName;
        }

        var penalties = (setup.Penalties ?? []).Where(p => stageTeamIds.Contains(p.TeamId)).ToList();
        flat.Penalties = penalties;
        var deducted = penalties.GroupBy(p => p.TeamId).ToDictionary(g => g.Key, g => g.Sum(p => p.WinsDeducted));

        // A stage in progress is ranked on its complete round robins (decided 2026-11-30); a
        // completed one on the round robins with 80% of their races sailed (D4.3(b)). Until one
        // counts, on every race sailed.
        var teamIds = teams.Select(t => t.Id).ToList();
        var basis = setup.IsCompleted ? RoundRobinCounting.EightyPercent : RoundRobinCounting.CompleteRoundRobins;
        var ranking = RoundRobinRanker.Rank(teamIds, inputs.Select(s => s.Result),
            new RoundRobinOptions { Counting = basis, WinsDeducted = deducted });
        if (!ranking.RoundRobins.Any(r => r.Counted))
        {
            basis = RoundRobinCounting.AllRaces;
            ranking = RoundRobinRanker.Rank(teamIds, inputs.Select(s => s.Result),
                new RoundRobinOptions { Counting = basis, WinsDeducted = deducted });
        }
        flat.RankingBasis = basis.ToString();
        foreach (var (card, _) in inputs)
        {
            card.RoundRobin = ranking.RoundRobinOf.GetValueOrDefault(card.RaceId);
            flat.Races.Add(card);
        }

        var unbroken = ranking.TieBreaks
            .Where(t => t.Step == TieBreakStep.NotBroken)
            .SelectMany(t => t.TeamIds)
            .ToHashSet();
        flat.Standings = ranking.Standings.Select(s => new FlatTeamStanding
        {
            TeamId = s.TeamId,
            Rank = s.Rank,
            RacesSailed = s.RacesSailed,
            Wins = s.Wins,
            WinsDeducted = s.WinsDeducted,
            WinPercent = s.WinPercent,
            TotalPoints = s.TotalPoints,
            AveragePoints = s.AveragePoints,
            Tied = unbroken.Contains(s.TeamId)
                && ranking.Standings.Any(o => o.TeamId != s.TeamId && o.Rank == s.Rank)
        }).ToList();
        flat.RankedByPercentage = ranking.RankedByPercentage;
        flat.TieBreaks = ranking.TieBreaks.Select(t => new FlatTieBreak
        {
            Place = t.Place,
            TeamIds = t.TeamIds.ToList(),
            Step = t.Step.ToString(),
            Values = t.Values.Select(v => new FlatTieBreakValue { TeamId = v.TeamId, Value = v.Value }).ToList(),
            RaceId = t.RaceId
        }).ToList();
        flat.RoundRobins = ranking.RoundRobins
            .Select(r => new FlatRoundRobin
            {
                Number = r.Number,
                Scheduled = r.Scheduled,
                Sailed = r.Sailed,
                Counted = basis != RoundRobinCounting.AllRaces && r.Counted
            })
            .ToList();
        flat.Grid = FlatGrid(ranking.Grid);
        flat.GridAllRaces = FlatGrid(ranking.GridAllRaces);
        return flat;
    }

    private static List<FlatHeadToHead> FlatGrid(IReadOnlyDictionary<(Guid Team, Guid Opponent), HeadToHead> grid) =>
        grid.Select(kvp => new FlatHeadToHead
            {
                TeamId = kvp.Key.Team,
                OpponentId = kvp.Key.Opponent,
                Wins = kvp.Value.Wins,
                Races = kvp.Value.Races
            })
            .ToList();

    // A boat on neither team doesn't count (decided 2026-11-30): the team boats behind it move
    // up a place, and score a point less for each such boat ahead of them. Its own points are
    // dropped. A team boat without a place (DNF, RET) scores the boats entitled to race either way.
    private static void LeaveOutBoatsOnNeitherTeam(List<FlatTeamRaceBoat> boats)
    {
        var offTeamPlaces = boats.Where(b => b.Side == null && b.Place > 0).Select(b => b.Place.Value).ToList();
        foreach (var boat in boats)
        {
            if (boat.Side == null)
            {
                boat.Points = null;
                continue;
            }
            if (boat.Place is int place)
            {
                var ahead = offTeamPlaces.Count(p => p < place);
                boat.Place = place - ahead;
                boat.Points -= ahead;
            }
        }
    }

    private static FlatTeamRaceBoat Boat(FlatResults results, Guid raceId, Guid competitorId,
        Dictionary<Guid, Guid> teamOf, Guid port, Guid starboard)
    {
        var score = results.GetScore(competitorId, raceId);
        Guid? team = teamOf.TryGetValue(competitorId, out var t) ? t : null;
        TeamSide? side = team == port ? TeamSide.Port : team == starboard ? TeamSide.Starboard : null;
        return new FlatTeamRaceBoat
        {
            CompetitorId = competitorId,
            TeamId = team,
            Side = side,
            // Scoring clears the place of a code that doesn't keep it (DNF, RET, DSQ), so a
            // boat with a place finished: with no code, or one that keeps it (OCS, NSC, PEN).
            Place = score?.Place > 0 ? score.Place : null,
            Code = score?.Code,
            Points = score?.ScoreValue
        };
    }
}
