using SailScores.Core.Model;
using SailScores.Core.Scoring;
using SailScores.Core.Scoring.Systems;
using SailScores.Core.Scoring.TeamRacing;
using SailScores.Core.Services;
using SailScores.Core.Utility;
using SailScores.Web.Models.SailScores;
using SailScores.Web.Services.Interfaces;

namespace SailScores.Web.Services;

public class TeamPageService : ITeamPageService
{
    private readonly Core.Services.IClubService _clubService;
    private readonly Core.Services.IRegattaService _regattaService;
    private readonly Core.Services.ICompetitorService _competitorService;
    private readonly IScoringService _scoringService;
    private readonly ITeamService _teamService;
    private readonly Core.Services.ISeriesService _seriesService;
    private readonly Core.Services.IFleetService _fleetService;

    public const string StageWithRaces = "Can't be deleted: it has races.";

    // A team racing regatta's fleet, as the regatta page shows it.
    private const string NotTheClubsRegatta = "The regatta isn't the club's.";
    public const string TeamFleetNickName = "Teams";

    public TeamPageService(
        Core.Services.IClubService clubService,
        Core.Services.IRegattaService regattaService,
        Core.Services.ICompetitorService competitorService,
        IScoringService scoringService,
        ITeamService teamService,
        Core.Services.ISeriesService seriesService,
        Core.Services.IFleetService fleetService)
    {
        _clubService = clubService;
        _regattaService = regattaService;
        _competitorService = competitorService;
        _scoringService = scoringService;
        _teamService = teamService;
        _seriesService = seriesService;
        _fleetService = fleetService;
    }

    public async Task<bool> IsTeamRacingAsync(Regatta regatta) =>
        await GetTeamRacingSystemAsync(regatta) != null;

    public async Task<bool> IsTeamRacingAsync(Guid regattaId) =>
        await IsTeamRacingAsync(await _regattaService.GetRegattaAsync(regattaId));

    public async Task EnsureTeamFleetAsync(Guid regattaId)
    {
        var regatta = await _regattaService.GetRegattaAsync(regattaId);
        if (regatta == null || regatta.Fleets?.Count > 0 || !await IsTeamRacingAsync(regatta))
        {
            return;
        }
        var clubFleets = (await _fleetService.GetAllFleetsForClub(regatta.ClubId) ?? []).ToList();
        var (name, shortName) = TeamFleetNames(
            $"{regatta.Season?.Name} {regatta.Name} Teams".Trim(),
            clubFleets.Select(f => f.Name),
            clubFleets.Select(f => f.ShortName));
        var fleetId = await _fleetService.SaveNew(new Fleet
        {
            ClubId = regatta.ClubId,
            Name = name,
            ShortName = shortName,
            NickName = TeamFleetNickName,
            FleetType = Api.Enumerations.FleetType.SelectedBoats,
            IsActive = true,
            Competitors = [],
            BoatClasses = []
        });
        await _regattaService.AddFleetToRegattaAsync(fleetId, regatta.Id);
    }

    // The fleet's name and short name (its address): the base name, else with " 1", " 2"...
    // added, the first that no club fleet has (fleet names and short names are unique in a
    // club). Both are cut to fit, keeping the number.
    public static (string Name, string ShortName) TeamFleetNames(string baseName,
        IEnumerable<string> takenNames, IEnumerable<string> takenShortNames)
    {
        const int maxName = 200;
        const int maxShortName = 40;
        var names = takenNames.Where(n => n != null).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var shortNames = takenShortNames.Where(n => n != null).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var baseShortName = UrlUtility.GetUrlName(baseName);
        for (var number = 0; ; number++)
        {
            var suffix = number == 0 ? "" : $" {number}";
            var shortSuffix = number == 0 ? "" : $"-{number}";
            var name = baseName.Left(maxName - suffix.Length).TrimEnd() + suffix;
            var shortName = baseShortName.Left(maxShortName - shortSuffix.Length).TrimEnd('-') + shortSuffix;
            if (!names.Contains(name) && !shortNames.Contains(shortName))
            {
                return (name, shortName);
            }
        }
    }

    public async Task<IList<Team>> GetRegattaTeamsAsync(Regatta regatta)
    {
        if (regatta == null || !await IsTeamRacingAsync(regatta))
        {
            return [];
        }
        return (await _teamService.GetTeamsAsync(regatta.Id)).OrderBy(t => t.Order).ToList();
    }

    public async Task<TeamRaceToSail> GetNextRaceToSailAsync(Regatta regatta)
    {
        if (regatta == null || !await IsTeamRacingAsync(regatta))
        {
            return null;
        }
        return RacesToSail(await StagesAsync(regatta), null).FirstOrDefault();
    }

    public async Task<TeamsIndexViewModel> GetIndexAsync(string clubInitials, Guid regattaId)
    {
        var regatta = await GetClubRegattaAsync(clubInitials, regattaId);
        if (regatta == null)
        {
            return null;
        }
        var teams = await _teamService.GetTeamsAsync(regattaId);
        var boats = await RegattaBoatsAsync(regatta, teams);
        var onATeam = teams.SelectMany(t => t.MemberIds).ToHashSet();
        return new TeamsIndexViewModel
        {
            ClubInitials = clubInitials,
            RegattaId = regatta.Id,
            RegattaName = regatta.Name,
            RegattaPath = RegattaPath(clubInitials, regatta),
            HasFleet = regatta.Fleets?.Count > 0,
            BoatsPerTeam = TeamRacingAppendixD.BoatsPerTeam(await GetTeamRacingSystemAsync(regatta)),
            Stages = await StageItemsAsync(clubInitials, regatta),
            NextRace = RacesToSail(await StagesAsync(regatta), null).FirstOrDefault(),
            Teams = teams.Select(t => new TeamItemViewModel
            {
                Id = t.Id,
                Name = t.Name,
                ShortName = t.ShortName,
                Order = t.Order,
                Boats = boats.Where(b => t.MemberIds.Contains(b.Id)).Select(b => Boat(b)).ToList()
            }).ToList(),
            BoatsOnNoTeam = boats.Where(b => !onATeam.Contains(b.Id)).Select(b => Boat(b)).ToList()
        };
    }

    public async Task<TeamEditViewModel> GetEditAsync(string clubInitials, Guid regattaId, Guid? teamId)
    {
        var regatta = await GetClubRegattaAsync(clubInitials, regattaId);
        if (regatta == null)
        {
            return null;
        }
        var model = new TeamEditViewModel { RegattaId = regattaId };
        if (teamId.HasValue)
        {
            var team = await _teamService.GetTeamAsync(teamId.Value);
            if (team == null || team.RegattaId != regattaId)
            {
                return null;
            }
            model.Id = team.Id;
            model.Name = team.Name;
            model.ShortName = team.ShortName;
            model.Order = team.Order;
            model.MemberIds = team.MemberIds.ToList();
        }
        await FillEditOptionsAsync(clubInitials, regatta, model);
        return model;
    }

    public async Task FillEditOptionsAsync(string clubInitials, TeamEditViewModel model)
    {
        var regatta = await GetClubRegattaAsync(clubInitials, model.RegattaId)
            ?? throw new UnauthorizedAccessException(NotTheClubsRegatta);
        await FillEditOptionsAsync(clubInitials, regatta, model);
    }

    private async Task FillEditOptionsAsync(string clubInitials, Regatta regatta, TeamEditViewModel model)
    {
        var teams = await _teamService.GetTeamsAsync(regatta.Id);
        var otherTeamOf = teams
            .Where(t => t.Id != model.Id)
            .SelectMany(t => t.MemberIds.Select(id => (id, t.Name)))
            .GroupBy(x => x.id)
            .ToDictionary(g => g.Key, g => g.First().Name);
        var selected = (model.MemberIds ?? []).ToHashSet();
        model.ClubInitials = clubInitials;
        model.RegattaName = regatta.Name;
        model.BoatsPerTeam = TeamRacingAppendixD.BoatsPerTeam(await GetTeamRacingSystemAsync(regatta));
        model.BoatOptions = (await RegattaBoatsAsync(regatta, teams))
            .Select(b => Boat(b, otherTeamOf.GetValueOrDefault(b.Id), selected.Contains(b.Id)))
            // This team's boats first, then the free ones, then those on other teams.
            .OrderBy(BoatOrder)
            .ToList();
    }

    // This team's boats, then free boats, then boats on other teams.
    private static int BoatOrder(TeamBoatViewModel boat)
    {
        if (boat.Selected)
        {
            return 0;
        }
        return boat.OtherTeamName == null ? 1 : 2;
    }

    public async Task SaveAsync(string clubInitials, TeamEditViewModel model)
    {
        var regatta = await GetClubRegattaAsync(clubInitials, model.RegattaId)
            ?? throw new UnauthorizedAccessException(NotTheClubsRegatta);
        if (model.Id != Guid.Empty)
        {
            var existing = await _teamService.GetTeamAsync(model.Id);
            if (existing == null || existing.RegattaId != regatta.Id)
            {
                throw new UnauthorizedAccessException("The team isn't the regatta's.");
            }
        }
        await _teamService.SaveTeamAsync(new Team
        {
            Id = model.Id,
            ClubId = regatta.ClubId,
            RegattaId = regatta.Id,
            Name = model.Name,
            ShortName = model.ShortName,
            Order = model.Order ?? 0,
            MemberIds = (model.MemberIds ?? []).ToList()
        });
    }

    public async Task<Guid> DeleteAsync(string clubInitials, Guid teamId)
    {
        var clubId = await _clubService.GetClubId(clubInitials);
        var team = await _teamService.GetTeamAsync(teamId);
        if (team == null || team.ClubId != clubId)
        {
            throw new UnauthorizedAccessException("The team isn't the club's.");
        }
        await _teamService.DeleteTeamAsync(teamId);
        return team.RegattaId;
    }

    public async Task<TeamRaceEntryViewModel> GetRaceEntryAsync(Guid clubId, Guid? regattaId, Guid? raceId,
        Guid? previousRaceId)
    {
        if (!regattaId.HasValue)
        {
            return null;
        }
        var regatta = await _regattaService.GetRegattaAsync(regattaId.Value);
        if (regatta == null || regatta.ClubId != clubId || !await IsTeamRacingAsync(regatta))
        {
            return null;
        }
        var teams = await _teamService.GetTeamsAsync(regatta.Id);
        var model = new TeamRaceEntryViewModel
        {
            RegattaId = regatta.Id,
            Teams = teams.Select(t => new TeamOptionViewModel
            {
                Id = t.Id,
                Name = t.Name,
                ShortName = t.DisplayShortName,
                MemberIds = t.MemberIds.ToList()
            }).ToList()
        };
        var stages = await StagesAsync(regatta);
        model.Stages = stages.Select(s => new TeamScheduleOption { Id = s.Id, Name = s.Name }).ToList();
        if (stages.Count > 0)
        {
            // An edited race's stage, else the race before's, else the latest stage.
            var fromRace = raceId ?? previousRaceId;
            IList<Guid> raceSeries = (fromRace.HasValue ? await _teamService.GetSeriesIdsOfRaceAsync(fromRace.Value) : null) ?? [];
            model.StageSeriesId = stages.FirstOrDefault(s => raceSeries.Contains(s.Id))?.Id ?? stages[^1].Id;
        }
        model.RacesToSail = RacesToSail(stages, raceId);
        var sides = raceId.HasValue ? await _teamService.GetRaceSidesAsync(raceId.Value) : null;
        if (sides != null)
        {
            model.PortTeamId = sides.PortTeamId;
            model.StarboardTeamId = sides.StarboardTeamId;
            model.Flight = sides.Flight;
        }
        else
        {
            // A new race carries on in the flight of the race before it, or the regatta's latest.
            var previous = previousRaceId.HasValue ? await _teamService.GetRaceSidesAsync(previousRaceId.Value) : null;
            model.Flight = previous?.Flight ?? await _teamService.GetLatestFlightAsync(regatta.Id) ?? 1;
        }
        return model;
    }

    public Task SaveRaceSidesAsync(Guid raceId, Guid? portTeamId, Guid? starboardTeamId, int? flight, string updatedBy) =>
        _teamService.SetRaceSidesAsync(raceId, portTeamId, starboardTeamId, flight, updatedBy);

    private async Task<Regatta> GetClubRegattaAsync(string clubInitials, Guid regattaId)
    {
        // No regattaId in the address (a hand-typed link): not found, rather than an error.
        if (regattaId == Guid.Empty)
        {
            return null;
        }
        var clubId = await _clubService.GetClubId(clubInitials);
        var regatta = await _regattaService.GetRegattaAsync(regattaId);
        return regatta?.ClubId == clubId ? regatta : null;
    }

    public async Task<string> GetRegattaPathAsync(string clubInitials, Guid regattaId)
    {
        var regatta = await GetClubRegattaAsync(clubInitials, regattaId);
        return regatta == null ? null : RegattaPath(clubInitials, regatta);
    }

    public async Task<TeamScheduleViewModel> GetScheduleAsync(string clubInitials, TeamScheduleViewModel input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var regatta = await GetClubRegattaAsync(clubInitials, input.RegattaId);
        if (regatta == null)
        {
            return null;
        }
        var teams = await _teamService.GetTeamsAsync(regatta.Id);
        var stages = await StagesAsync(regatta);
        var model = input;
        model.ClubInitials = clubInitials;
        model.RegattaName = regatta.Name;
        model.RegattaPath = RegattaPath(clubInitials, regatta);

        // By default a stage with no races yet, as a new stage is usually what's being drawn up.
        var stage = stages.FirstOrDefault(s => s.Id == model.SeriesId)
            ?? stages.FirstOrDefault(s => !(s.FlatResults?.Teams?.Races?.Any() ?? false))
            ?? stages.FirstOrDefault();
        model.SeriesId = stage?.Id;
        model.SeriesOptions = stages
            .Select(s => new TeamScheduleOption { Id = s.Id, Name = s.Name, Selected = s.Id == model.SeriesId })
            .ToList();

        var fleets = regatta.Fleets ?? [];
        if (!fleets.Any(f => f.Id == model.FleetId))
        {
            model.FleetId = fleets.FirstOrDefault(f => f.Id == stage?.FleetId)?.Id ?? fleets.FirstOrDefault()?.Id;
        }
        model.FleetOptions = fleets
            .Select(f => new TeamScheduleOption { Id = f.Id, Name = f.Name, Selected = f.Id == model.FleetId })
            .ToList();

        // Seed from another stage's standings: by default the one sailed most recently.
        var seedable = stages
            .Where(s => s.Id != stage?.Id && s.FlatResults?.Teams?.Standings?.Count > 0
                && s.FlatResults.Teams.Races.Any(r => r.Sailed))
            .OrderByDescending(s => s.FlatResults.Teams.Races.Where(r => r.Sailed).Max(r => r.Date) ?? DateTime.MinValue)
            .ThenByDescending(s => s.FlatResults.Teams.Races.Where(r => r.Sailed).Max(r => r.Flight) ?? 0)
            .ToList();
        var seed = model.SeedSeriesId == Guid.Empty
            ? null
            : seedable.FirstOrDefault(s => s.Id == model.SeedSeriesId) ?? seedable.FirstOrDefault();
        model.SeedSeriesId = seed?.Id ?? Guid.Empty;
        model.SeedOptions = seedable
            .Select(s => new TeamScheduleOption { Id = s.Id, Name = s.Name, Selected = s.Id == seed?.Id })
            .ToList();
        var ranks = (seed?.FlatResults.Teams.Standings ?? [])
            .GroupBy(s => s.TeamId)
            .ToDictionary(g => g.Key, g => g.Min(s => s.Rank));
        if (seed != null)
        {
            model.SeedStageName = seed.Name;
            model.SeedStagePath = SeriesPath(clubInitials, regatta, seed);
            model.SeedResults = seed.FlatResults;
        }
        // Teams the seeding stage didn't rank follow, in the regatta's order.
        var seeded = teams
            .Select((t, i) => (Team: t, Index: i))
            .OrderBy(x => ranks.TryGetValue(x.Team.Id, out var rank) ? rank : int.MaxValue)
            .ThenBy(x => x.Index)
            .Select(x => x.Team)
            .ToList();

        var chosen = (model.TeamIds ?? []).Where(id => teams.Any(t => t.Id == id)).ToHashSet();
        if (chosen.Count == 0)
        {
            chosen = teams.Select(t => t.Id).ToHashSet();
        }
        model.TeamIds = seeded.Where(t => chosen.Contains(t.Id)).Select(t => t.Id).ToList();
        model.TeamOptions = seeded
            .Select(t => new TeamScheduleOption
            {
                Id = t.Id,
                Name = t.Name,
                Selected = chosen.Contains(t.Id),
                Rank = ranks.TryGetValue(t.Id, out var rank) ? rank : null
            })
            .ToList();

        model.RoundRobins ??= 1;
        // As many races at once as the teams allow: every team sails in every flight.
        model.RacesAtOnce ??= Math.Max(1, model.TeamIds.Count / 2);
        model.FirstFlight ??= (await _teamService.GetLatestFlightAsync(regatta.Id) ?? 0) + 1;
        model.Date ??= RegattaRaceDate.For(DateTime.Today, regatta.StartDate, regatta.EndDate,
            await _regattaService.GetLastRaceDateAsync(regatta.Id)) ?? DateTime.Today;
        model.ExistingRaceCount = stage == null ? 0 : await _teamService.GetRaceCountWithSidesAsync(stage.Id);
        // Carry on from the stage's races: number after its complete round robins, sides flipped.
        var earlier = stage == null ? [] : await _teamService.GetStageRacesWithSidesAsync(stage.Id);
        model.EarlierRoundRobins = RoundRobinScheduler.CompleteRoundRobins(model.TeamIds.ToList(), earlier);

        var suggestion = RoundRobinScheduler.Suggest(model.TeamIds.ToList(), model.RoundRobins.Value,
            model.RacesAtOnce.Value, model.FirstFlight.Value, earlier);
        string Name(Guid id) => teams.FirstOrDefault(t => t.Id == id)?.Name ?? "";
        model.Flights = suggestion
            .GroupBy(r => r.Flight)
            .OrderBy(g => g.Key)
            .Select(g => new TeamScheduleFlight
            {
                Number = g.Key,
                Races = g.Select(r => new TeamScheduleRace
                {
                    Port = Name(r.PortTeamId),
                    Starboard = Name(r.StarboardTeamId),
                    RoundRobin = r.RoundRobin
                }).ToList()
            })
            .ToList();
        model.Summaries = model.TeamIds
            .Select(id =>
            {
                var flights = suggestion.Where(r => r.PortTeamId == id || r.StarboardTeamId == id)
                    .Select(r => r.Flight)
                    .OrderBy(f => f)
                    .ToList();
                return new TeamScheduleSummary
                {
                    Name = Name(id),
                    Port = suggestion.Count(r => r.PortTeamId == id),
                    Starboard = suggestion.Count(r => r.StarboardTeamId == id),
                    BackToBack = flights.Zip(flights.Skip(1)).Count(p => p.Second == p.First + 1)
                };
            })
            .ToList();
        return model;
    }

    public async Task<(int Count, string SeriesPath)> CreateScheduleAsync(string clubInitials,
        TeamScheduleViewModel input, string updatedBy)
    {
        // The suggestion fills in a stage and fleet that aren't the regatta's; creating races
        // needs the ones posted.
        var postedSeriesId = input?.SeriesId;
        var postedFleetId = input?.FleetId;
        var model = await GetScheduleAsync(clubInitials, input)
            ?? throw new UnauthorizedAccessException(NotTheClubsRegatta);
        if (postedSeriesId is not Guid seriesId || model.SeriesId != seriesId)
        {
            throw new TeamRuleException("Choose the stage (series) for the races.");
        }
        if (postedFleetId is not Guid fleetId || model.FleetId != fleetId)
        {
            throw new TeamRuleException("Choose the fleet for the races.");
        }
        if (model.TeamIds.Count < 2)
        {
            throw new TeamRuleException("Choose two teams or more.");
        }
        var earlier = await _teamService.GetStageRacesWithSidesAsync(seriesId);
        var suggestion = RoundRobinScheduler.Suggest(model.TeamIds.ToList(), model.RoundRobins.Value,
            model.RacesAtOnce.Value, model.FirstFlight.Value, earlier);
        var count = await _teamService.CreateScheduledRacesAsync(seriesId, fleetId, model.Date.Value, suggestion,
            updatedBy);
        var regatta = await _regattaService.GetRegattaAsync(model.RegattaId);
        var series = regatta?.Series?.FirstOrDefault(s => s.Id == seriesId);
        var path = series == null
            ? model.RegattaPath
            : $"/{Uri.EscapeDataString(clubInitials)}/{series.Season?.UrlName ?? regatta.Season?.UrlName}/{series.UrlName}";
        return (count, path);
    }

    // The regatta's series scored by a system that scores matches: its stages, in the order
    // sailed (by first race), then those with no races yet.
    // Races scheduled and not yet sailed, from the stages' saved results, leaving out the race
    // being edited. A carried-forward race is listed by the stage it's sailed in.
    public static List<TeamRaceToSail> RacesToSail(IList<Series> stages, Guid? exceptRaceId) =>
        stages
            .SelectMany((stage, s) => (stage.FlatResults?.Teams?.Races ?? [])
                .Select((race, r) => (Race: race, Stage: s, Index: r, StageId: stage.Id)))
            .Where(x => !x.Race.Sailed && x.Race.CarriedFrom == null && x.Race.RaceId != exceptRaceId)
            .OrderBy(x => x.Race.Date ?? DateTime.MaxValue)
            .ThenBy(x => x.Race.Flight ?? int.MaxValue)
            .ThenBy(x => x.Stage)
            .ThenBy(x => x.Index)
            .DistinctBy(x => x.Race.RaceId)
            .Select(x => new TeamRaceToSail
            {
                RaceId = x.Race.RaceId,
                Label = x.Race.Label,
                PortTeamId = x.Race.PortTeamId,
                StarboardTeamId = x.Race.StarboardTeamId,
                StageSeriesId = x.StageId
            })
            .ToList();

    private async Task<IList<Series>> StagesAsync(Regatta regatta)
    {
        var stages = new List<Series>();
        foreach (var series in regatta.Series ?? [])
        {
            if (IsMatches(await _scoringService.GetScoringSystemFromCacheAsync(series)))
            {
                stages.Add(series);
            }
        }
        return stages
            .OrderBy(s => s.FlatResults?.Races?.Where(r => r.Date.HasValue).Select(r => r.Date).Min() ?? DateTime.MaxValue)
            .ThenBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    public async Task<TeamStageSettingsViewModel> GetNewStageAsync(string clubInitials, Guid regattaId)
    {
        var regatta = await GetClubRegattaAsync(clubInitials, regattaId);
        if (regatta == null)
        {
            return null;
        }
        return new TeamStageSettingsViewModel
        {
            ClubInitials = clubInitials,
            RegattaId = regatta.Id,
            RegattaName = regatta.Name,
            RegattaPath = RegattaPath(clubInitials, regatta),
            CarryOptions = (await StagesAsync(regatta))
                .Select(s => new TeamScheduleOption
                {
                    Id = s.Id,
                    Name = TeamResultsViewModel.StageLabel(s.Name, regatta.Name, regatta.Season?.Name)
                })
                .ToList()
        };
    }

    public async Task<Guid> CreateStageAsync(string clubInitials, TeamStageSettingsViewModel model, string updatedBy)
    {
        ArgumentNullException.ThrowIfNull(model);
        var regatta = await GetClubRegattaAsync(clubInitials, model.RegattaId)
            ?? throw new UnauthorizedAccessException(NotTheClubsRegatta);
        // Checked before the stage is created, so a refused setting doesn't leave a stage behind.
        // (Nothing carries from a new stage, so its carry-forward can't make a loop.)
        var stages = await StagesAsync(regatta);
        if (model.CarryForwardFromSeriesId is Guid sourceId && !stages.Any(s => s.Id == sourceId))
        {
            throw new TeamRuleException("Results carry forward from another stage of the same regatta.");
        }
        Core.Services.TeamService.CheckDisplayOrder(model.DisplayOrder);
        // The first stage is the regatta's first series when it has no races yet; later ones
        // copy the first stage's settings.
        var first = stages.FirstOrDefault();
        var seriesId = first == null
            ? await _teamService.CreateFirstStageAsync(regatta.Id, model.Name, updatedBy)
            : await _teamService.CreateStageAsync(first.Id, model.Name, updatedBy);
        if (model.CarryForwardFromSeriesId.HasValue || model.DisplayOrder.HasValue)
        {
            await _teamService.SaveStageSettingsAsync(seriesId, false, model.CarryForwardFromSeriesId,
                model.DisplayOrder, updatedBy);
        }
        return seriesId;
    }

    private async Task<List<TeamStageViewModel>> StageItemsAsync(string clubInitials, Regatta regatta)
    {
        var stages = await StagesAsync(regatta);
        var items = new List<TeamStageViewModel>();
        foreach (var stage in stages)
        {
            var settings = await _teamService.GetStageSettingsAsync(stage.Id);
            items.Add(new TeamStageViewModel
            {
                Id = stage.Id,
                Name = TeamResultsViewModel.StageLabel(stage.Name, regatta.Name, regatta.Season?.Name),
                Path = SeriesPath(clubInitials, regatta, stage),
                RaceCount = stage.FlatResults?.Races?.Count() ?? 0,
                IsCompleted = settings?.IsCompleted ?? false,
                CarriedFromName = TeamResultsViewModel.StageLabel(
                    stages.FirstOrDefault(s => s.Id == settings?.CarryForwardFromSeriesId)?.Name,
                    regatta.Name, regatta.Season?.Name) is { Length: > 0 } carried ? carried : null,
                PenaltyCount = settings?.Penalties?.Count ?? 0,
                DisplayOrder = settings?.DisplayOrder
            });
        }
        return items;
    }

    public async Task<TeamStageSettingsViewModel> GetStageSettingsAsync(string clubInitials, Guid regattaId,
        Guid seriesId)
    {
        var regatta = await GetClubRegattaAsync(clubInitials, regattaId);
        if (regatta == null)
        {
            return null;
        }
        var stages = await StagesAsync(regatta);
        var stage = stages.FirstOrDefault(s => s.Id == seriesId);
        if (stage == null)
        {
            return null;
        }
        var settings = await _teamService.GetStageSettingsAsync(seriesId);
        var teams = await _teamService.GetTeamsAsync(regattaId);
        // Not a stage carrying results forward from this one: that would be a loop.
        var carryFrom = new List<Series>();
        foreach (var other in stages.Where(s => s.Id != seriesId))
        {
            if (!await _teamService.CarriesFromAsync(other.Id, seriesId))
            {
                carryFrom.Add(other);
            }
        }
        return new TeamStageSettingsViewModel
        {
            ClubInitials = clubInitials,
            RegattaId = regatta.Id,
            RegattaName = regatta.Name,
            RegattaPath = RegattaPath(clubInitials, regatta),
            SeriesId = stage.Id,
            StageName = stage.Name,
            Name = TeamResultsViewModel.StageLabel(stage.Name, regatta.Name, regatta.Season?.Name),
            StagePath = SeriesPath(clubInitials, regatta, stage),
            IsCompleted = settings.IsCompleted,
            CarryForwardFromSeriesId = settings.CarryForwardFromSeriesId,
            DisplayOrder = settings.DisplayOrder,
            CarryOptions = carryFrom
                .Select(s => new TeamScheduleOption
                {
                    Id = s.Id,
                    Name = TeamResultsViewModel.StageLabel(s.Name, regatta.Name, regatta.Season?.Name),
                    Selected = s.Id == settings.CarryForwardFromSeriesId
                })
                .ToList(),
            Teams = teams.Select(t => new TeamScheduleOption { Id = t.Id, Name = t.Name }).ToList(),
            Penalties = settings.Penalties
                .Select(p => new TeamPenaltyViewModel
                {
                    Id = p.Id,
                    TeamName = teams.FirstOrDefault(t => t.Id == p.TeamId)?.Name ?? "Unknown team",
                    WinsDeducted = p.WinsDeducted,
                    Reason = p.Reason
                })
                .OrderBy(p => p.TeamName, StringComparer.CurrentCultureIgnoreCase)
                .ToList()
        };
    }

    // Throws UnauthorizedAccessException when the series isn't a stage of the club's regatta.
    private async Task CheckStageAsync(string clubInitials, Guid regattaId, Guid seriesId)
    {
        var regatta = await GetClubRegattaAsync(clubInitials, regattaId)
            ?? throw new UnauthorizedAccessException(NotTheClubsRegatta);
        if (!(await StagesAsync(regatta)).Any(s => s.Id == seriesId))
        {
            throw new UnauthorizedAccessException("The series isn't a stage of the regatta.");
        }
    }

    public async Task SaveStageSettingsAsync(string clubInitials, TeamStageSettingsViewModel model, string updatedBy)
    {
        ArgumentNullException.ThrowIfNull(model);
        await CheckStageAsync(clubInitials, model.RegattaId, model.SeriesId);
        await _teamService.SaveStageAsync(model.SeriesId, model.Name, model.IsCompleted,
            model.CarryForwardFromSeriesId, model.DisplayOrder, updatedBy);
    }

    public async Task AddPenaltyAsync(string clubInitials, TeamStageSettingsViewModel model, string updatedBy)
    {
        ArgumentNullException.ThrowIfNull(model);
        await CheckStageAsync(clubInitials, model.RegattaId, model.SeriesId);
        if (model.NewPenaltyTeamId is not Guid teamId)
        {
            throw new TeamRuleException("Choose the team the race wins are deducted from.");
        }
        await _teamService.AddPenaltyAsync(model.SeriesId, teamId, model.NewPenaltyWins ?? 0m,
            model.NewPenaltyReason, updatedBy);
    }

    public async Task DeletePenaltyAsync(string clubInitials, Guid regattaId, Guid seriesId, Guid penaltyId,
        string updatedBy)
    {
        await CheckStageAsync(clubInitials, regattaId, seriesId);
        var settings = await _teamService.GetStageSettingsAsync(seriesId);
        if (!settings.Penalties.Any(p => p.Id == penaltyId))
        {
            throw new UnauthorizedAccessException("The penalty isn't the stage's.");
        }
        await _teamService.DeletePenaltyAsync(penaltyId, updatedBy);
    }

    public async Task DeleteStageAsync(string clubInitials, Guid regattaId, Guid seriesId)
    {
        await CheckStageAsync(clubInitials, regattaId, seriesId);
        if (await _teamService.GetRaceCountAsync(seriesId) > 0)
        {
            throw new TeamRuleException(StageWithRaces);
        }
        await _seriesService.Delete(seriesId);
    }

    public async Task<bool> IsStageWithRacesAsync(Guid clubId, Guid seriesId) =>
        await GetTeamRegattaIdAsync(clubId, seriesId) != null
        && await _teamService.GetRaceCountAsync(seriesId) > 0;

    public async Task<Guid?> GetTeamRegattaIdAsync(Guid clubId, Guid seriesId)
    {
        var regatta = await _regattaService.GetRegattaForSeriesAsync(seriesId);
        if (regatta == null || regatta.ClubId != clubId)
        {
            return null;
        }
        var full = await _regattaService.GetRegattaAsync(regatta.Id);
        return (await StagesAsync(full)).Any(s => s.Id == seriesId) ? full.Id : null;
    }

    public async Task<TeamStageLinksViewModel> GetStageLinksAsync(Guid clubId, string clubInitials, Series series)
    {
        // The series' own system first, so other series pages don't load their regatta.
        if (series == null || series.Type != SeriesType.Regatta
            || !IsMatches(await _scoringService.GetScoringSystemFromCacheAsync(series)))
        {
            return null;
        }
        var regatta = await _regattaService.GetRegattaForSeriesAsync(series.Id);
        if (regatta == null || regatta.ClubId != clubId)
        {
            return null;
        }
        var full = await _regattaService.GetRegattaAsync(regatta.Id);
        var stage = full?.Series?.FirstOrDefault(s => s.Id == series.Id);
        if (stage == null)
        {
            return null;
        }
        return new TeamStageLinksViewModel
        {
            RegattaId = full.Id,
            RaceCount = await _teamService.GetRaceCountAsync(stage.Id),
            NextRace = RacesToSail([stage], null).FirstOrDefault()
        };
    }

    private static string SeriesPath(string clubInitials, Regatta regatta, Series series) =>
        $"/{Uri.EscapeDataString(clubInitials)}/{series.Season?.UrlName ?? regatta.Season?.UrlName}/{series.UrlName}";

    // Today during the regatta, else its first day.

    // The system that scores the regatta's matches: a series' (the stages), else the regatta's
    // own or, with "Use Default", the season's or club's default. Null when none scores matches.
    private async Task<ScoringSystem> GetTeamRacingSystemAsync(Regatta regatta)
    {
        if (regatta == null)
        {
            return null;
        }
        foreach (var series in regatta.Series ?? [])
        {
            var system = await _scoringService.GetScoringSystemFromCacheAsync(series);
            if (IsMatches(system))
            {
                return system;
            }
        }
        var systemId = regatta.ScoringSystemId is Guid id && id != Guid.Empty
            ? id
            : await _scoringService.GetDefaultScoringSystemIdAsync(regatta.ClubId, regatta.Season?.Id);
        var regattaSystem = systemId.HasValue ? await _scoringService.GetScoringSystemAsync(systemId.Value) : null;
        return IsMatches(regattaSystem) ? regattaSystem : null;
    }

    private static bool IsMatches(ScoringSystem system) =>
        system != null && ScoringCalculatorRegistry.Get(system.CalculatorType)?.RaceStructure == RaceStructure.Matches;

    // The regatta's boats: its fleets' active competitors, and any boat already on a team.
    private async Task<IList<Competitor>> RegattaBoatsAsync(Regatta regatta, IList<Team> teams)
    {
        var boats = new Dictionary<Guid, Competitor>();
        foreach (var fleet in regatta.Fleets ?? [])
        {
            foreach (var competitor in await _competitorService.GetCompetitorsAsync(regatta.ClubId, fleet.Id, false) ?? [])
            {
                boats.TryAdd(competitor.Id, competitor);
            }
        }
        var members = teams.SelectMany(t => t.MemberIds).Where(id => !boats.ContainsKey(id)).ToHashSet();
        if (members.Count > 0)
        {
            foreach (var competitor in (await _competitorService.GetCompetitorsAsync(regatta.ClubId, null, true) ?? [])
                .Where(c => members.Contains(c.Id)))
            {
                boats.TryAdd(competitor.Id, competitor);
            }
        }
        // Numbered boats in number order, then the rest by name.
        return boats.Values
            .OrderBy(c => int.TryParse(c.SailNumber, out var n) ? n : int.MaxValue)
            .ThenBy(c => c.SailNumber ?? c.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    private static TeamBoatViewModel Boat(Competitor c, string otherTeamName = null, bool selected = false) => new()
    {
        Id = c.Id,
        SailNumber = c.SailNumber,
        Name = c.Name,
        OtherTeamName = otherTeamName,
        Selected = selected
    };

    private static string RegattaPath(string clubInitials, Regatta regatta) =>
        $"/{Uri.EscapeDataString(clubInitials)}/Regatta/{regatta.Season?.UrlName}/{regatta.UrlName}";
}
