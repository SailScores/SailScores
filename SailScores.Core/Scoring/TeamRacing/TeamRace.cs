using System;
using System.Collections.Generic;
using System.Linq;
using SailScores.Api.Enumerations;

namespace SailScores.Core.Scoring.TeamRacing;

// One boat's result in a team race: her team's side, her finishing place (null when she didn't
// finish or is scored as retired) and her points (RRS D3.1, from the series' scoring).
public sealed record TeamRaceBoat(Guid CompetitorId, TeamSide Side, int? Place, decimal Points);

// A race between two teams, as the team step reads it. Sequence orders the races in the order
// sailed, for "the last race between them" (D4.4(a)(3)). Sailed is false for a race still to
// sail. Abandoned races aren't passed.
public sealed record TeamRace(
    Guid RaceId,
    int Sequence,
    Guid PortTeamId,
    Guid StarboardTeamId,
    bool Sailed,
    IReadOnlyList<TeamRaceBoat> Boats)
{
    public Guid TeamOn(TeamSide side) => side == TeamSide.Port ? PortTeamId : StarboardTeamId;

    public bool Includes(Guid teamId) => PortTeamId == teamId || StarboardTeamId == teamId;

    public bool IsBetween(Guid teamA, Guid teamB) =>
        (PortTeamId == teamA && StarboardTeamId == teamB) || (PortTeamId == teamB && StarboardTeamId == teamA);

    public IEnumerable<TeamRaceBoat> BoatsOn(TeamSide side) => (Boats ?? []).Where(b => b != null && b.Side == side);
}

// A team race's result (RRS D3.4).
public sealed record TeamRaceResult
{
    public required TeamRace Race { get; init; }
    public decimal PortPoints { get; init; }
    public decimal StarboardPoints { get; init; }

    // Null when the race isn't sailed, or no boat finished it.
    public TeamSide? Winner { get; init; }

    // Sailed, but no boat finished: not a match. It doesn't count, and needs resailing or its
    // results correcting.
    public bool NoFinisher { get; init; }

    // A match that counts in the standings: sailed, with a finisher.
    public bool Counts => Race.Sailed && !NoFinisher;

    // The totals were equal, and the team without first place won.
    public bool WonWithoutFirstPlace { get; init; }

    public Guid? WinnerTeamId => Winner is TeamSide side ? Race.TeamOn(side) : null;

    public Guid? LoserTeamId => Winner is TeamSide side ? Race.TeamOn(Opposite(side)) : null;

    public decimal PointsFor(Guid teamId)
    {
        if (Race.PortTeamId == teamId)
        {
            return PortPoints;
        }
        return Race.StarboardTeamId == teamId ? StarboardPoints : 0m;
    }

    private static TeamSide Opposite(TeamSide side) =>
        side == TeamSide.Port ? TeamSide.Starboard : TeamSide.Port;
}
