using SailScores.Api.Enumerations;
using System;
using System.Collections.Generic;

namespace SailScores.Core.FlatModel;

// A team racing stage's results (RRS Appendix D), saved with the series' results
// (FlatResults.Teams). Built by Scoring/TeamRacing/TeamResultsBuilder after the boats are
// scored. See docs/Features-EventFormats-Teams.md.
public class FlatTeamResults
{
    // The teams in the stage: each team that sails, or is to sail, one of its races.
    public IList<FlatTeam> Teams { get; set; } = new List<FlatTeam>();

    // Ranked on the complete round robins' races; before one is complete, on every race sailed
    // (RankingBasis).
    public IList<FlatTeamStanding> Standings { get; set; } = new List<FlatTeamStanding>();

    // "CompleteRoundRobins", "EightyPercent" (a completed stage) or "AllRaces"
    // (RoundRobinCounting).
    public string RankingBasis { get; set; }

    // Marked completed by the scorer: ranked on the round robins with at least 80% of their
    // races sailed (D4.3(b)).
    public bool IsCompleted { get; set; }

    // Where the stage shows among the regatta's stages on its results page: 1 first. Null
    // shows after those numbered, the stage sailed most recently first.
    public int? DisplayOrder { get; set; }

    // The stage whose races between this stage's teams count here too (D4.3).
    public Guid? CarriedFromSeriesId { get; set; }
    public string CarriedFromName { get; set; }

    // Race wins deducted (D3.3(a)), already taken off the standings' wins.
    public IList<FlatTeamPenalty> Penalties { get; set; } = new List<FlatTeamPenalty>();

    // D4.3(a): teams that haven't sailed equal numbers of races are ranked by the percentage
    // of races won.
    public bool RankedByPercentage { get; set; }

    public IList<FlatTieBreak> TieBreaks { get; set; } = new List<FlatTieBreak>();

    public IList<FlatRoundRobin> RoundRobins { get; set; } = new List<FlatRoundRobin>();

    // The team-against-team grid of the races ranked on: the row team's wins and races against
    // the column team.
    public IList<FlatHeadToHead> Grid { get; set; } = new List<FlatHeadToHead>();

    // The same, for every race sailed, including round robins not yet complete.
    public IList<FlatHeadToHead> GridAllRaces { get; set; } = new List<FlatHeadToHead>();

    // Each race between two teams, in the order sailed: races carried forward first.
    public IList<FlatTeamRace> Races { get; set; } = new List<FlatTeamRace>();

    // Races of the stage with no teams: they don't count, and are flagged to the scorer.
    public IList<Guid> RacesWithoutTeams { get; set; } = new List<Guid>();

    public int BoatsPerTeam { get; set; }
}

public class FlatTeam
{
    public Guid Id { get; set; }
    public string Name { get; set; }
    public string ShortName { get; set; }
    public int Order { get; set; }

    public string DisplayShortName => string.IsNullOrWhiteSpace(ShortName) ? Name : ShortName;
}

public class FlatTeamStanding
{
    public Guid TeamId { get; set; }
    public int Rank { get; set; }
    public int RacesSailed { get; set; }
    // After any deduction (D3.3(a)).
    public decimal Wins { get; set; }
    public decimal WinsDeducted { get; set; }
    // A fraction (0.75), null for a team that hasn't sailed.
    public decimal? WinPercent { get; set; }
    public decimal TotalPoints { get; set; }
    public decimal? AveragePoints { get; set; }
    // Shares its rank with another team after every tie-break scoring can apply (D4.4(a)(5)).
    public bool Tied { get; set; }
}

// How a tie was broken (D4.4). Step is the D4.4(a) step; TeamIds are in the order it left them.
public class FlatTieBreak
{
    public int Place { get; set; }
    public IList<Guid> TeamIds { get; set; } = new List<Guid>();
    public string Step { get; set; }
    public IList<FlatTieBreakValue> Values { get; set; } = new List<FlatTieBreakValue>();
    // Step 3: the last race between the two teams.
    public Guid? RaceId { get; set; }
}

public class FlatTieBreakValue
{
    public Guid TeamId { get; set; }
    public decimal? Value { get; set; }
}

// A round robin of the stage (D4.1(c)): the second race between two teams is in round robin 2.
public class FlatRoundRobin
{
    public int Number { get; set; }
    public int Scheduled { get; set; }
    public int Sailed { get; set; }
    // Its races are in the ranking.
    public bool Counted { get; set; }
}

public class FlatHeadToHead
{
    public Guid TeamId { get; set; }
    public Guid OpponentId { get; set; }
    public decimal Wins { get; set; }
    public int Races { get; set; }
}

public class FlatTeamPenalty
{
    public Guid TeamId { get; set; }
    public decimal WinsDeducted { get; set; }
    public string Reason { get; set; }
}

// A race between two teams: its card.
public class FlatTeamRace
{
    public Guid RaceId { get; set; }
    // The name of the earlier stage the race was sailed in, for a race carried forward; null
    // for the stage's own races.
    public string CarriedFrom { get; set; }
    // "1.2" for the second race of flight 1, else the race's number in the stage.
    public string Label { get; set; }
    public int? Flight { get; set; }
    public DateTime? Date { get; set; }
    public Guid PortTeamId { get; set; }
    public Guid StarboardTeamId { get; set; }
    // 0 for a race nobody finished, which isn't in a round robin.
    public int RoundRobin { get; set; }
    public bool Sailed { get; set; }
    // Sailed, but no boat finished: not counted (decided 2026-11-27).
    public bool NoFinisher { get; set; }
    public decimal PortPoints { get; set; }
    public decimal StarboardPoints { get; set; }
    public Guid? WinnerTeamId { get; set; }
    // The totals were equal, and the team without first place won (D3.4).
    public bool WonWithoutFirstPlace { get; set; }
    // Boats with a score in the race, in finishing order, then those that didn't finish.
    public IList<FlatTeamRaceBoat> Boats { get; set; } = new List<FlatTeamRaceBoat>();
}

public class FlatTeamRaceBoat
{
    public Guid CompetitorId { get; set; }
    // The boat's team when it was scored. Null, or a team not sailing the race: its finish
    // counts for neither side.
    public Guid? TeamId { get; set; }
    public TeamSide? Side { get; set; }
    public int? Place { get; set; }
    public string Code { get; set; }
    public decimal? Points { get; set; }
}
