using Microsoft.AspNetCore.Mvc.ModelBinding;
using System.ComponentModel.DataAnnotations;

namespace SailScores.Web.Models.SailScores;

#pragma warning disable CA2227 // Collection properties should be read only

// A team racing regatta's Team Racing page: its teams and their boats, and the regatta's boats on no
// team yet. See docs/Features-EventFormats-Teams.md.
public class TeamsIndexViewModel
{
    public string ClubInitials { get; set; }
    public Guid RegattaId { get; set; }

    // The regatta's stages (team racing series), in the order sailed, with each one's page.
    public IList<TeamStageViewModel> Stages { get; set; } = [];

    public string RegattaName { get; set; }
    public string RegattaPath { get; set; }

    // The teams' boats come from the regatta's fleet: without one, the page asks for it first.
    public bool HasFleet { get; set; }
    // The regatta's next scheduled race to sail; null when there's none.
    public TeamRaceToSail NextRace { get; set; }
    public int BoatsPerTeam { get; set; }
    public IList<TeamItemViewModel> Teams { get; set; } = [];
    public IList<TeamBoatViewModel> BoatsOnNoTeam { get; set; } = [];
}

public class TeamItemViewModel
{
    public Guid Id { get; set; }
    public string Name { get; set; }
    public string ShortName { get; set; }
    public int Order { get; set; }
    public IList<TeamBoatViewModel> Boats { get; set; } = [];
}

// A boat (competitor) as the Team Racing pages list it.
public class TeamBoatViewModel
{
    public Guid Id { get; set; }
    public string SailNumber { get; set; }
    public string Name { get; set; }

    // The other team the boat is on, when it's on one.
    public string OtherTeamName { get; set; }
    public bool Selected { get; set; }

    public string Label
    {
        get
        {
            if (String.IsNullOrWhiteSpace(SailNumber))
            {
                return Name;
            }
            return String.IsNullOrWhiteSpace(Name) ? SailNumber : $"{SailNumber} - {Name}";
        }
    }
}

// Adding or editing one team.
public class TeamEditViewModel
{
    // Empty for a new team.
    public Guid Id { get; set; }

    [BindRequired]
    public Guid RegattaId { get; set; }

    [Required]
    [StringLength(100)]
    public string Name { get; set; }

    [Display(Name = "Short name")]
    [StringLength(20)]
    public string ShortName { get; set; }

    // The team's seed or draw; empty puts a new team last.
    [Range(1, 999)]
    public int? Order { get; set; }

    public IList<Guid> MemberIds { get; set; } = [];

    [BindNever]
    public string ClubInitials { get; set; }

    [BindNever]
    public string RegattaName { get; set; }

    [BindNever]
    public int BoatsPerTeam { get; set; }

    // The regatta's boats: on this team (Selected), on no team, or on another (OtherTeamName).
    [BindNever]
    public IList<TeamBoatViewModel> BoatOptions { get; set; } = [];
}

// The race form's team section, for a race in a team racing regatta: the regatta's teams, the
// race's two teams and its flight. Built on the server; the form posts the sides as the race's
// own PortTeamId, StarboardTeamId and Flight.
[BindNever]
public class TeamRaceEntryViewModel
{
    public Guid RegattaId { get; set; }
    public IList<TeamOptionViewModel> Teams { get; set; } = [];
    public Guid? PortTeamId { get; set; }
    public Guid? StarboardTeamId { get; set; }
    public int? Flight { get; set; }

    // The regatta's stages (its team racing series), in the order sailed. A new race chooses
    // one when there's more than one; an edited race's series are on the form's Series list.
    public IList<TeamScheduleOption> Stages { get; set; } = [];
    public Guid? StageSeriesId { get; set; }

    // The regatta's races still to sail, other than this one, in the order they're sailed: by
    // date, flight, then as the stages' race cards list them. A new race for one of these
    // pairings points to it; Save & Next opens the first.
    public IList<TeamRaceToSail> RacesToSail { get; set; } = [];
}

// Views/Shared/_TeamNextRace: a new race goes in the regatta, or in the stage (SeriesId).
public class TeamNextRaceViewModel
{
    public Guid? RegattaId { get; set; }
    public Guid? SeriesId { get; set; }
    public TeamRaceToSail NextRace { get; set; }
    public string ReturnUrl { get; set; }
    public string ButtonClass { get; set; } = "btn-outline-primary";
}

// A stage's page links back to its regatta and offers the stage's next race.
public class TeamStageLinksViewModel
{
    public Guid RegattaId { get; set; }
    // A stage with races can't be deleted.
    public int RaceCount { get; set; }
    public TeamRaceToSail NextRace { get; set; }
}

public class TeamRaceToSail
{
    public Guid RaceId { get; set; }
    public string Label { get; set; }
    public Guid PortTeamId { get; set; }
    public Guid StarboardTeamId { get; set; }
    // The stage it's sailed in.
    public Guid StageSeriesId { get; set; }
}

public class TeamOptionViewModel
{
    public Guid Id { get; set; }
    public string Name { get; set; }
    public string ShortName { get; set; }
    public IList<Guid> MemberIds { get; set; } = [];
}

#pragma warning restore CA2227 // Collection properties should be read only

// A team racing stage's results, from its saved results (FlatResults.Teams): standings, the
// team-against-team grid and each race's card. See docs/Features-EventFormats-Teams.md.
public class TeamResultsViewModel
{
    public Core.FlatModel.FlatResults Results { get; set; }
    public bool CanEdit { get; set; }
    public bool PreferAlternativeSailNumbers { get; set; }

    // The regatta page heads each stage with its name, so leaves out "Standings".
    public bool ShowStandingsHeading { get; set; } = true;

    // The team-against-team grids and the race cards are in collapsible sections: open on the
    // stage's own page, closed on the regatta page, where the standings come first.
    public bool DetailsOpen { get; set; } = true;

    // Only the standings and their notes, without the grids and race cards: for seeding on the
    // round robin page.
    public bool StandingsOnly { get; set; }

    // Buttons in the races section show one team's races. A link to the stage's page with
    // "?team=HPT" (the team's short name) opens it showing that team's races.
    public bool ShowTeamFilter { get; set; }

    // The stage's page, when these results are shown elsewhere (the regatta page): the buttons
    // link there, the page's "?team=" is ignored, and choosing a team leaves the address alone.
    // Null on the stage's own page.
    public string StagePath { get; set; }

    // The query parameter that picks the team.
    public const string TeamFilterParameter = "team";

    public Core.FlatModel.FlatTeamResults Teams => Results?.Teams;

    // The team a "?team=" value names: its short name (or its name, when it has no short name),
    // then its name, then its id, ignoring case. Null for a blank value or no such team.
    public static Core.FlatModel.FlatTeam FindTeam(IEnumerable<Core.FlatModel.FlatTeam> teams, string key)
    {
        if (String.IsNullOrWhiteSpace(key) || teams == null)
        {
            return null;
        }
        key = key.Trim();
        var list = teams.ToList();
        return list.FirstOrDefault(t => String.Equals(t.DisplayShortName?.Trim(), key, StringComparison.OrdinalIgnoreCase))
            ?? list.FirstOrDefault(t => String.Equals(t.Name?.Trim(), key, StringComparison.OrdinalIgnoreCase))
            ?? list.FirstOrDefault(t => Guid.TryParse(key, out var id) && t.Id == id);
    }

    // Whether the race is one the team sailed; every race when there's no team.
    public static bool RaceIsFor(Core.FlatModel.FlatTeamRace race, Guid? teamId) =>
        teamId == null || race?.PortTeamId == teamId || race?.StarboardTeamId == teamId;

    // A regatta's stages in the order its results page shows them: those numbered on their
    // settings (1 first), then the rest, the one sailed most recently first (by its latest
    // race's date and flight), then by name.
    public static IList<T> OrderStages<T>(IEnumerable<T> stages, Func<T, Core.FlatModel.FlatTeamResults> teams,
        Func<T, string> name)
    {
        ArgumentNullException.ThrowIfNull(stages);
        return stages
            .Select(s => (Stage: s, Latest: (teams(s)?.Races ?? [])
                .Where(r => r.Sailed && r.CarriedFrom == null)
                .OrderByDescending(r => r.Date)
                .ThenByDescending(r => r.Flight)
                .FirstOrDefault()))
            .OrderBy(x => teams(x.Stage)?.DisplayOrder ?? int.MaxValue)
            .ThenByDescending(x => x.Latest?.Date ?? DateTime.MinValue)
            .ThenByDescending(x => x.Latest?.Flight ?? 0)
            .ThenBy(x => name(x.Stage), StringComparer.CurrentCultureIgnoreCase)
            .Select(x => x.Stage)
            .ToList();
    }

    // Whether two team-against-team grids hold the same wins and races for every pair: then the
    // results show one.
    public static bool SameGrid(IEnumerable<Core.FlatModel.FlatHeadToHead> a, IEnumerable<Core.FlatModel.FlatHeadToHead> b)
    {
        static HashSet<(Guid, Guid, decimal, int)> Cells(IEnumerable<Core.FlatModel.FlatHeadToHead> grid) =>
            (grid ?? []).Where(c => c.Races > 0).Select(c => (c.TeamId, c.OpponentId, c.Wins, c.Races)).ToHashSet();
        return Cells(a).SetEquals(Cells(b));
    }

    // A stage's name on the regatta's page: its series' name without the season and regatta
    // ("2026 Fall Team Race Final" is "Final").
    public static string StageLabel(string seriesName, string regattaName, string seasonName)
    {
        var label = seriesName ?? "";
        foreach (var prefix in new[] { $"{seasonName} {regattaName} ", $"{regattaName} " })
        {
            if (!String.IsNullOrWhiteSpace(regattaName)
                && label.StartsWith(prefix, StringComparison.CurrentCultureIgnoreCase)
                && label.Length > prefix.Length)
            {
                return label[prefix.Length..];
            }
        }
        return label;
    }

    public string TeamName(Guid? teamId) =>
        Teams?.Teams.FirstOrDefault(t => t.Id == teamId)?.Name ?? "";

    public string TeamShortName(Guid? teamId) =>
        Teams?.Teams.FirstOrDefault(t => t.Id == teamId)?.DisplayShortName ?? "";

    // "1554" with the crew's name, as the race card lists a boat.
    public (string Sail, string Name) Boat(Guid competitorId)
    {
        var comp = Results?.Competitors?.FirstOrDefault(c => c.Id == competitorId);
        if (comp == null)
        {
            return ("", "");
        }
        var sail = PreferAlternativeSailNumbers && !string.IsNullOrWhiteSpace(comp.AlternativeSailNumber)
            ? comp.AlternativeSailNumber
            : comp.SailNumber;
        return (sail ?? "", comp.Name ?? comp.BoatName ?? "");
    }

    // The line under the standings: whether the stage is completed, which races count, and,
    // only when it applies, that teams are ranked by percentage (RRS D4.3). Composed from the
    // saved results; tie-breaks have their own notes.
    public static string RankingNote(Core.FlatModel.FlatTeamResults teams, int sailedRaces)
    {
        ArgumentNullException.ThrowIfNull(teams);
        if (sailedRaces == 0)
        {
            return "No races sailed yet.";
        }
        var counts = teams.RankingBasis switch
        {
            "EightyPercent" => "Completed. Round robins 80% sailed count.",
            "CompleteRoundRobins" => "Complete round robins count.",
            // A completed stage with no round robin 80% sailed, or results saved before
            // 2026-11-30, which have no basis.
            _ => teams.IsCompleted ? "Completed. Every race counts." : "Every race counts."
        };
        return teams.RankedByPercentage
            ? counts + " Ranked by percent wins."
            : counts;
    }

    // A round robin partly sailed, and whether it counts.
    public static string RoundRobinNote(Core.FlatModel.FlatRoundRobin roundRobin, string rankingBasis)
    {
        ArgumentNullException.ThrowIfNull(roundRobin);
        var sailed = $"Round robin {roundRobin.Number}: {roundRobin.Sailed} of {roundRobin.Scheduled} sailed";
        return rankingBasis switch
        {
            "EightyPercent" => sailed + (roundRobin.Counted ? ", counts." : ", only breaks ties."),
            "CompleteRoundRobins" => sailed + ", counts once complete.",
            _ => sailed + "."
        };
    }

    public static string Ordinal(int n)
    {
        var suffix = (n % 100) is 11 or 12 or 13 ? "th" : (n % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" };
        return $"{n}{suffix}";
    }

    // The D4.4(a) step, as a tie-break note names it ("Tie for 1st, on races won between them").
    public static string TieBreakStep(string step) => step switch
    {
        "WinsBetweenTiedTeams" => "races won between them",
        "PointsBetweenTiedTeams" => "average points between them",
        "LastRaceBetweenTiedTeams" => "the last race between them",
        "PointsAgainstCommonOpponents" => "average points against common opponents",
        _ => step
    };

    // The rule for a D4.4(a) step, shown on hover over its note.
    public static string TieBreakRule(string step) => step switch
    {
        "WinsBetweenTiedTeams" => "RRS D4.4(a)(1): percentage of races won between the tied teams",
        "PointsBetweenTiedTeams" => "RRS D4.4(a)(2): average points per race between the tied teams",
        "LastRaceBetweenTiedTeams" => "RRS D4.4(a)(3): the last race between the tied teams",
        "PointsAgainstCommonOpponents" => "RRS D4.4(a)(4): average points per race against common opponents",
        "NotBroken" => "RRS D4.4(a)(5): a sail-off, or a game of chance",
        _ => "RRS D4.4"
    };

    public static bool IsPercentStep(string step) => step == "WinsBetweenTiedTeams";
}

// A suggested round-robin schedule for a team racing stage (phase 4): the choices, and the
// suggestion they give. Posting it creates the races, scheduled, in the stage.
public class TeamScheduleViewModel
{
    public string ClubInitials { get; set; }
    [BindRequired]
    public Guid RegattaId { get; set; }
    public string RegattaName { get; set; }
    public string RegattaPath { get; set; }

    [Display(Name = "Stage (series)")]
    public Guid? SeriesId { get; set; }
    public IList<TeamScheduleOption> SeriesOptions { get; set; } = [];

    [Display(Name = "Fleet")]
    public Guid? FleetId { get; set; }
    public IList<TeamScheduleOption> FleetOptions { get; set; } = [];

    // The earlier stage whose standings seed the teams: their order, with each team's place,
    // and its results shown to choose from. Null on first load: the stage sailed most recently.
    // Guid.Empty: none, the teams in the regatta's order.
    public Guid? SeedSeriesId { get; set; }
    public IList<TeamScheduleOption> SeedOptions { get; set; } = [];
    public string SeedStageName { get; set; }
    public string SeedStagePath { get; set; }
    public Core.FlatModel.FlatResults SeedResults { get; set; }

    // The teams to schedule, in seed order. Empty on first load means all of them.
    public IList<Guid> TeamIds { get; set; } = [];
    public IList<TeamScheduleOption> TeamOptions { get; set; } = [];

    [Display(Name = "Round robins")]
    [Range(1, Core.Scoring.TeamRacing.RoundRobinScheduler.MaxRoundRobins)]
    public int? RoundRobins { get; set; }

    [Display(Name = "Races at once")]
    [Range(1, 50)]
    public int? RacesAtOnce { get; set; }

    [Display(Name = "First flight")]
    [Range(1, 999)]
    public int? FirstFlight { get; set; }

    [DataType(DataType.Date)]
    public DateTime? Date { get; set; }

    // Races of the chosen stage that already have teams.
    [BindNever]
    public int ExistingRaceCount { get; set; }

    // The round robins among the chosen teams that the stage's races already complete (its own
    // and those carried forward): the suggestion carries on after them, with the sides flipped.
    [BindNever]
    public int EarlierRoundRobins { get; set; }

    public IList<TeamScheduleFlight> Flights { get; set; } = [];
    public IList<TeamScheduleSummary> Summaries { get; set; } = [];

    public int RaceCount => Flights.Sum(f => f.Races.Count);
}

public class TeamScheduleOption
{
    public Guid Id { get; set; }
    public string Name { get; set; }
    public bool Selected { get; set; }
    // A team's place in the seeding stage's standings.
    public int? Rank { get; set; }
}

public class TeamScheduleFlight
{
    public int Number { get; set; }
    public IList<TeamScheduleRace> Races { get; set; } = [];
}

public class TeamScheduleRace
{
    public string Port { get; set; }
    public string Starboard { get; set; }
    public int RoundRobin { get; set; }
}

// A team's share of the suggestion: races on each side, and flights sailed straight after one
// it sailed in.
public class TeamScheduleSummary
{
    public string Name { get; set; }
    public int Port { get; set; }
    public int Starboard { get; set; }
    public int BackToBack { get; set; }
}

// One team-against-team grid: the teams in standings order, and the cells to show.
public class TeamGridViewModel
{
    public IList<Core.FlatModel.FlatTeam> Teams { get; set; } = [];
    public IList<Core.FlatModel.FlatHeadToHead> Cells { get; set; } = [];
}

// A stage of a team racing regatta: one of its series.
public class TeamStageViewModel
{
    public Guid Id { get; set; }
    public string Name { get; set; }
    public string Path { get; set; }
    public int RaceCount { get; set; }
    public bool IsCompleted { get; set; }
    public string CarriedFromName { get; set; }
    public int PenaltyCount { get; set; }
    public int? DisplayOrder { get; set; }
}

// A stage's settings page: completed (the 80% rule), carrying results forward, and race wins
// deducted (D3.3(a)).
public class TeamStageSettingsViewModel
{
    public string ClubInitials { get; set; }
    [BindRequired]
    public Guid RegattaId { get; set; }
    public string RegattaName { get; set; }
    public string RegattaPath { get; set; }

    // Empty for a stage not added yet.
    public Guid SeriesId { get; set; }
    public bool IsNew => SeriesId == Guid.Empty;
    public string StageName { get; set; }
    public string StagePath { get; set; }

    // The stage's own part of its series' name ("Round robin"), without the season and
    // regatta. Not required here: the penalty forms post this model without it.
    [Display(Name = "Stage name")]
    [StringLength(Core.Services.TeamService.MaxStageNameLength)]
    public string Name { get; set; }

    [Display(Name = "The stage is completed")]
    public bool IsCompleted { get; set; }

    [Display(Name = "Carry forward results from")]
    public Guid? CarryForwardFromSeriesId { get; set; }

    [Display(Name = "Order on the results page")]
    [Range(1, Core.Services.TeamService.MaxDisplayOrder)]
    public int? DisplayOrder { get; set; }

    // The regatta's other stages.
    public IList<TeamScheduleOption> CarryOptions { get; set; } = [];

    public IList<TeamScheduleOption> Teams { get; set; } = [];
    public IList<TeamPenaltyViewModel> Penalties { get; set; } = [];

    [Display(Name = "Team")]
    public Guid? NewPenaltyTeamId { get; set; }

    [Display(Name = "Race wins deducted")]
    [Range(0.01, (double)Core.Services.TeamService.MaxWinsDeducted)]
    public decimal? NewPenaltyWins { get; set; }

    [Display(Name = "Race and reason")]
    [StringLength(Core.Services.TeamService.MaxPenaltyReasonLength)]
    public string NewPenaltyReason { get; set; }
}

public class TeamPenaltyViewModel
{
    public Guid Id { get; set; }
    public string TeamName { get; set; }
    public decimal WinsDeducted { get; set; }
    public string Reason { get; set; }
}
