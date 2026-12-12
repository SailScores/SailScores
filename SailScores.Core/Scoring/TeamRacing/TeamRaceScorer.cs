using System;
using System.Linq;
using SailScores.Api.Enumerations;

namespace SailScores.Core.Scoring.TeamRacing;

// Decides a team race (RRS D3.4): the team with the lower total points wins; on equal totals,
// the team that does not have first place wins. Each boat's points come from the series'
// scoring (D3.1, the TR+ formula). A race no boat finished isn't a match (decided 2026-11-27):
// it has no winner and doesn't count, and the scorer is asked to have it resailed or to
// correct its results.
public static class TeamRaceScorer
{
    // boatsPerTeam: boats on each team (3 in a 3v3). A team with fewer boats recorded scores
    // each missing boat as a boat that didn't finish: the number of boats entitled to race
    // (D3.1(a)).
    public static TeamRaceResult Score(TeamRace race, int boatsPerTeam)
    {
        ArgumentNullException.ThrowIfNull(race);
        if (!race.Sailed)
        {
            return new TeamRaceResult { Race = race };
        }

        var port = SidePoints(race, TeamSide.Port, boatsPerTeam);
        var starboard = SidePoints(race, TeamSide.Starboard, boatsPerTeam);
        var first = (race.Boats ?? [])
            .Where(b => b?.Place > 0)
            .OrderBy(b => b.Place)
            .FirstOrDefault();
        if (first == null)
        {
            return new TeamRaceResult
            {
                Race = race,
                PortPoints = port,
                StarboardPoints = starboard,
                NoFinisher = true
            };
        }

        if (port != starboard)
        {
            return new TeamRaceResult
            {
                Race = race,
                PortPoints = port,
                StarboardPoints = starboard,
                Winner = port < starboard ? TeamSide.Port : TeamSide.Starboard
            };
        }

        // Equal totals: the team without first place wins.
        return new TeamRaceResult
        {
            Race = race,
            PortPoints = port,
            StarboardPoints = starboard,
            Winner = first.Side == TeamSide.Port ? TeamSide.Starboard : TeamSide.Port,
            WonWithoutFirstPlace = true
        };
    }

    private static decimal SidePoints(TeamRace race, TeamSide side, int boatsPerTeam)
    {
        var boats = race.BoatsOn(side).ToList();
        var missing = Math.Max(0, boatsPerTeam - boats.Count);
        return boats.Sum(b => b.Points) + missing * 2m * boatsPerTeam;
    }
}
