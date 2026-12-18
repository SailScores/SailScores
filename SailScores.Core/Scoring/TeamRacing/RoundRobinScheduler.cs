using System;
using System.Collections.Generic;
using System.Linq;

namespace SailScores.Core.Scoring.TeamRacing;

// A suggested race: its two teams, their sides, its round robin and its flight.
public sealed record ScheduledPairing(Guid PortTeamId, Guid StarboardTeamId, int RoundRobin, int Flight);

// Suggests a round-robin schedule (docs/Features-EventFormats-Teams.md, phase 4). A suggestion,
// not a rule: the scorer can ignore it and enter any race.
//
// - Each round robin has every team sail every other team once (RRS D4.1(c)), from the circle
//   method, so each round gives each team one race (or a bye, with an odd number of teams).
// - Sides are balanced: each team has port in half its races (one more or less with an even
//   number of teams). A second round robin repeats the first with the sides flipped; a third
//   repeats the first.
// - It carries on from the stage's races already scheduled or sailed (earlierRaces): the new
//   round robins are numbered after the complete ones there, and each pair takes the side it
//   has had less often against the other, so a round robin suggested on day two is the first
//   one flipped.
// - Races are packed into flights of racesPerFlight races sailed at once. A team never sails
//   twice in a flight, and a team that sailed in the flight before is left out when another race
//   of the round robin can fill the place, to space each team's races.
public static class RoundRobinScheduler
{
    // Enough for a best of nine between two teams, where each round robin is one race.
    public const int MaxRoundRobins = 9;

    // teamIds: in seed order. firstFlight: the first flight's number. earlierRaces: the stage's
    // races between teams already scheduled or sailed, as port and starboard (a race nobody
    // finished left out, as its resail takes its place).
    public static IReadOnlyList<ScheduledPairing> Suggest(
        IReadOnlyList<Guid> teamIds,
        int roundRobins,
        int racesPerFlight,
        int firstFlight = 1,
        IReadOnlyList<(Guid Port, Guid Starboard)> earlierRaces = null)
    {
        var teams = (teamIds ?? []).Distinct().ToList();
        if (teams.Count < 2 || roundRobins < 1)
        {
            return [];
        }
        roundRobins = Math.Min(roundRobins, MaxRoundRobins);
        racesPerFlight = Math.Clamp(racesPerFlight, 1, teams.Count / 2);
        firstFlight = Math.Max(1, firstFlight);

        var earlier = earlierRaces ?? [];
        var done = CompleteRoundRobins(teams, earlier);
        // How often each team has had port against each other team.
        var ports = new Dictionary<(Guid, Guid), int>();
        void CountPort(Guid port, Guid starboard) =>
            ports[(port, starboard)] = ports.GetValueOrDefault((port, starboard)) + 1;
        foreach (var (port, starboard) in earlier)
        {
            CountPort(port, starboard);
        }

        var first = FirstRoundRobin(teams);
        var queue = new List<(Guid Port, Guid Starboard, int RoundRobin)>();
        for (var number = done + 1; number <= done + roundRobins; number++)
        {
            var flip = number % 2 == 0;
            foreach (var (a, b) in first)
            {
                // The side each has had less often against the other; when even, the first round
                // robin's sides, flipped in even round robins.
                var aPorts = ports.GetValueOrDefault((a, b));
                var bPorts = ports.GetValueOrDefault((b, a));
                var aPort = aPorts != bPorts ? aPorts < bPorts : !flip;
                var (port, starboard) = aPort ? (a, b) : (b, a);
                CountPort(port, starboard);
                queue.Add((port, starboard, number));
            }
        }
        return Pack(queue, racesPerFlight, firstFlight);
    }

    // The round robins among the teams that the races complete: the fewest races between any
    // two of them, either way round.
    public static int CompleteRoundRobins(IReadOnlyList<Guid> teamIds,
        IEnumerable<(Guid Port, Guid Starboard)> races)
    {
        var teams = (teamIds ?? []).Distinct().ToList();
        if (teams.Count < 2)
        {
            return 0;
        }
        var counts = new Dictionary<(Guid, Guid), int>();
        static (Guid, Guid) Key(Guid x, Guid y) => x.CompareTo(y) < 0 ? (x, y) : (y, x);
        foreach (var (port, starboard) in races ?? [])
        {
            var key = Key(port, starboard);
            counts[key] = counts.GetValueOrDefault(key) + 1;
        }
        var fewest = int.MaxValue;
        for (var i = 0; i < teams.Count; i++)
        {
            for (var j = i + 1; j < teams.Count; j++)
            {
                fewest = Math.Min(fewest, counts.GetValueOrDefault(Key(teams[i], teams[j])));
            }
        }
        return fewest;
    }

    // The circle method: the first team stays put and the others turn one place each round.
    private static List<(Guid Port, Guid Starboard)> FirstRoundRobin(List<Guid> teams)
    {
        var slots = teams.Select(t => (Guid?)t).ToList();
        if (slots.Count % 2 == 1)
        {
            slots.Add(null); // a bye
        }
        var n = slots.Count;
        var seed = teams.Select((t, i) => (t, i)).ToDictionary(x => x.t, x => x.i);
        var pairings = new List<(Guid, Guid)>();
        for (var round = 0; round < n - 1; round++)
        {
            for (var i = 0; i < n / 2; i++)
            {
                if (slots[i] is not Guid a || slots[n - 1 - i] is not Guid b)
                {
                    continue;
                }
                var (port, starboard) = IsPort(seed[a], seed[b], teams.Count) ? (a, b) : (b, a);
                pairings.Add((port, starboard));
            }
            // Turn every slot but the first.
            var last = slots[n - 1];
            slots.RemoveAt(n - 1);
            slots.Insert(1, last);
        }
        return pairings;
    }

    // Whether the team seeded a takes port against the team seeded b. With an odd number of
    // teams, a takes port when b is one to (count - 1) / 2 places after it, going round: each team
    // has port in exactly half its races. With an even number, the last seed is left out of that,
    // and takes port against the even seeds: each team's port and starboard races differ by one.
    private static bool IsPort(int a, int b, int count)
    {
        var odd = count % 2 == 1 ? count : count - 1;
        if (count % 2 == 0 && (a == count - 1 || b == count - 1))
        {
            var other = a == count - 1 ? b : a;
            var lastHasPort = other % 2 == 0;
            return a == count - 1 ? lastHasPort : !lastHasPort;
        }
        var gap = ((b - a) % odd + odd) % odd;
        return gap >= 1 && gap <= (odd - 1) / 2;
    }

    private static List<ScheduledPairing> Pack(
        List<(Guid Port, Guid Starboard, int RoundRobin)> queue, int racesPerFlight, int firstFlight)
    {
        var result = new List<ScheduledPairing>();
        var previous = new HashSet<Guid>();
        var flight = firstFlight;
        while (queue.Count > 0)
        {
            var (inFlight, sailing) = NextFlight(queue, racesPerFlight, previous);
            result.AddRange(inFlight.Select(p => new ScheduledPairing(p.Port, p.Starboard, p.RoundRobin, flight)));
            previous = sailing;
            flight++;
        }
        return result;
    }

    // Takes the next flight's races off the queue: up to racesPerFlight, no team twice, from the
    // current round robin only (so a round robin is finished before the next). Teams that sat out
    // the previous flight go first. Returns the races and the teams sailing them.
    private static (List<(Guid Port, Guid Starboard, int RoundRobin)> InFlight, HashSet<Guid> Sailing) NextFlight(
        List<(Guid Port, Guid Starboard, int RoundRobin)> queue, int racesPerFlight, HashSet<Guid> previous)
    {
        var roundRobin = queue[0].RoundRobin;
        var inFlight = new List<(Guid Port, Guid Starboard, int RoundRobin)>();
        var sailing = new HashSet<Guid>();

        bool Fits(Guid port, Guid starboard, bool rested) =>
            !sailing.Contains(port) && !sailing.Contains(starboard)
            && (!rested || (!previous.Contains(port) && !previous.Contains(starboard)));

        foreach (var rested in new[] { true, false })
        {
            foreach (var pairing in queue.Where(p => p.RoundRobin == roundRobin).ToList())
            {
                if (inFlight.Count >= racesPerFlight)
                {
                    break;
                }
                if (Fits(pairing.Port, pairing.Starboard, rested))
                {
                    inFlight.Add(pairing);
                    sailing.Add(pairing.Port);
                    sailing.Add(pairing.Starboard);
                    queue.Remove(pairing);
                }
            }
        }
        return (inFlight, sailing);
    }
}
