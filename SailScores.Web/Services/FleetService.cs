using SailScores.Core.Model;
using SailScores.Core.Utility;
using SailScores.Web.Models.SailScores;
using SailScores.Web.Services.Interfaces;

namespace SailScores.Web.Services;

public class FleetService : IFleetService
{
    private readonly Core.Services.IClubService _coreClubService;
    private readonly Core.Services.IFleetService _coreFleetService;
    private readonly Core.Services.ICompetitorService _coreCompetitorService;
    private readonly IRegattaService _regattaService;
    private readonly ITeamPageService _teamPageService;
    private readonly Core.Services.IScoringService _scoringService;
    private readonly IMapper _mapper;

    public FleetService(
        Core.Services.IClubService clubService,
        Core.Services.IFleetService coreFleetService,
        Core.Services.ICompetitorService coreCompetitorService,
        IRegattaService regattaService,
        ITeamPageService teamPageService,
        Core.Services.IScoringService scoringService,
        IMapper mapper)
    {
        _teamPageService = teamPageService;
        _scoringService = scoringService;
        _coreClubService = clubService;
        _coreFleetService = coreFleetService;
        _coreCompetitorService = coreCompetitorService;
        _regattaService = regattaService;
        _mapper = mapper;
    }

    public async Task<IList<FleetSummary>> GetAllFleetSummary(string clubInitials)
    {
        var clubId = await _coreClubService.GetClubId(clubInitials);
        var coreFleets = await _coreFleetService.GetAllFleetsForClub(clubId);

        return _mapper.Map<IList<FleetSummary>>(coreFleets);
    }

    public async Task<FleetSummary> GetFleet(string clubInitials, string fleetShortName)
    {
        var clubId = await _coreClubService.GetClubId(clubInitials);
        var allFleets = await _coreFleetService.GetAllFleetsForClub(clubId);

        var retFleet = _mapper.Map<FleetSummary>(allFleets.First(f => f.ShortName == fleetShortName));

        var series = await _coreFleetService.GetSeriesForFleet(retFleet.Id);
        retFleet.Series = series.ToList();

        return retFleet;
    }
    public async Task<Fleet> GetFleet(Guid fleetId)
    {
        var coreObject = await _coreFleetService.Get(fleetId);
        if (coreObject == null)
        {
            return null;
        }
        var regatta = await _regattaService.GetRegattaForFleet(fleetId);

        coreObject.Regatta = regatta;
        coreObject.RegattaId = regatta?.Id;

        return coreObject;
    }

    public async Task Delete(Guid fleetId)
    {
        await _coreFleetService.Delete(fleetId);
    }

    public async Task<bool> IsClubRegattaAsync(Guid clubId, Guid regattaId) =>
        (await _regattaService.GetRegattaAsync(regattaId))?.ClubId == clubId;

    public async Task SaveNew(FleetWithOptionsViewModel fleet)
    {
        if (String.IsNullOrWhiteSpace(fleet.ShortName))
        {
            fleet.ShortName = UrlUtility.GetUrlName(fleet.Name).Left(40);
        }
        var coreModel = _mapper.Map<Fleet>(fleet);
        if (fleet.FleetType == Api.Enumerations.FleetType.SelectedClasses
            && fleet.BoatClassIds != null)
        {
            coreModel.BoatClasses =
                (await _coreClubService.GetAllBoatClasses(fleet.ClubId))
                .Where(c => fleet.BoatClassIds.Contains(c.Id))
                .ToList();
        }
        else if (fleet.FleetType == Api.Enumerations.FleetType.SelectedBoats
                 && fleet.CompetitorIds != null)
        {
            coreModel.Competitors =
                (await _coreCompetitorService.GetCompetitorsAsync(fleet.ClubId, null, true))
                .Where(c => fleet.CompetitorIds.Contains(c.Id))
                .ToList();
        }
        var fleetId = await _coreFleetService.SaveNew(coreModel);
        if (fleet.RegattaId.HasValue)
        {
            await _regattaService.AddFleetToRegattaAsync(fleetId, fleet.RegattaId.Value);
        }
    }

    public async Task Update(FleetWithOptionsViewModel fleet)
    {
        if (String.IsNullOrWhiteSpace(fleet.ShortName))
        {
            fleet.ShortName = UrlUtility.GetUrlName(fleet.Name);
        }
        var coreModel = _mapper.Map<Fleet>(fleet);
        if (fleet.FleetType == Api.Enumerations.FleetType.SelectedClasses
            && fleet.BoatClassIds != null)
        {
            coreModel.BoatClasses =
                (await _coreClubService.GetAllBoatClasses(fleet.ClubId))
                .Where(c => fleet.BoatClassIds.Contains(c.Id))
                .ToList();
        }
        else if (fleet.FleetType == Api.Enumerations.FleetType.SelectedBoats
                 && fleet.CompetitorIds != null)
        {
            coreModel.Competitors =
                (await _coreCompetitorService.GetCompetitorsAsync(fleet.ClubId, null, true))
                .Where(c => fleet.CompetitorIds.Contains(c.Id))
                .ToList();
        }
        await _coreFleetService.Update(coreModel);
    }

    public async Task<FleetWithOptionsViewModel> GetBlankFleetWithOptionsAsync(
        string clubInitials,
        Guid? regattaId)
    {
        var clubId = await _coreClubService.GetClubId(clubInitials);
        var vm = new FleetWithOptionsViewModel();
        vm.ClubId = clubId;
        vm.BoatClassOptions = await _coreClubService.GetAllBoatClasses(clubId);
        vm.CompetitorBoatClassOptions = vm.BoatClassOptions.OrderBy(c => c.Name);
        vm.CompetitorOptions =
            await _coreCompetitorService.GetCompetitorsAsync(clubId, null, true);
        vm.FleetFilterOptions = GetFleetFilterOptions(
            await _coreClubService.GetAllFleets(clubId),
            vm.CompetitorOptions);

        vm.RegattaId = regattaId;
        vm.IsActive = true;

        if (regattaId.HasValue)
        {
            var regatta = await _regattaService.GetRegattaAsync(regattaId.Value);
            vm.Regatta = _mapper.Map<RegattaSummaryViewModel>(regatta);
            vm.IsTeamRacing = await _teamPageService.IsTeamRacingAsync(regattaId.Value);
            // A team event is one fleet of every team's boats, not a fleet per class.
            vm.SuggestedFullName = vm.IsTeamRacing
                ? $"{regatta.Season.Name} {regatta.Name} Teams"
                : $"{regatta.Season.Name} {regatta.Name} <Class Name>";
            if (vm.IsTeamRacing)
            {
                vm.FleetType = Api.Enumerations.FleetType.SelectedBoats;
                vm.NickName = TeamPageService.TeamFleetNickName;
            }
            vm.IsShrs = await IsShrsAsync(regatta);
        }
        return vm;
    }

    // Whether the regatta is scored by SHRS: its own scoring system, else the club's or season's
    // default.
    private async Task<bool> IsShrsAsync(Regatta regatta)
    {
        var systemId = regatta.ScoringSystemId is Guid id && id != Guid.Empty
            ? id
            : await _scoringService.GetDefaultScoringSystemIdAsync(regatta.ClubId, regatta.Season?.Id);
        var system = systemId.HasValue ? await _scoringService.GetScoringSystemAsync(systemId.Value) : null;
        return system != null
            && (Core.Scoring.ScoringCalculatorRegistry.Get(system.CalculatorType)?.ShrsHeatDivision ?? false);
    }

    // Fleets that name their boats, directly or by class, with the competitors in each. A
    // whole-club fleet would match everyone, so it isn't offered. Active fleets come first.
    public static IList<FleetFilterOption> GetFleetFilterOptions(
        IEnumerable<Fleet> fleets,
        IEnumerable<Competitor> competitors)
    {
        var competitorList = competitors?.ToList() ?? new List<Competitor>();
        var options = new List<FleetFilterOption>();
        foreach (var fleet in fleets ?? Enumerable.Empty<Fleet>())
        {
            IEnumerable<Guid> ids;
            if (fleet.FleetType == Api.Enumerations.FleetType.SelectedBoats)
            {
                ids = (fleet.Competitors ?? new List<Competitor>()).Select(c => c.Id);
            }
            else if (fleet.FleetType == Api.Enumerations.FleetType.SelectedClasses)
            {
                var classIds = (fleet.BoatClasses ?? new List<BoatClass>()).Select(c => c.Id).ToHashSet();
                ids = competitorList.Where(c => classIds.Contains(c.BoatClassId)).Select(c => c.Id);
            }
            else
            {
                continue;
            }
            options.Add(new FleetFilterOption
            {
                Id = fleet.Id,
                Name = fleet.Name,
                IsActive = fleet.IsActive,
                CompetitorIds = ids.Distinct().ToList()
            });
        }
        return options
            .OrderByDescending(o => o.IsActive)
            .ThenBy(o => o.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    public async Task<FleetManagementViewModel> GetFleetManagementViewModel(string clubInitials)
    {
        var clubId = await _coreClubService.GetClubId(clubInitials);

        var fleets = (await _coreClubService.GetMinimalForSelectedBoatsFleets(clubId))
            .OrderBy(f => f.Name)
            .ToList();

        var competitors = (await _coreCompetitorService.GetCompetitorsAsync(clubId, null, true))
            .ToList();

        var membership = await _coreFleetService.GetCompetitorFleetMembership(clubId);
        var regattaFleets = await _coreFleetService.GetClubRegattaFleets(clubId);
        var boatClasses = (await _coreClubService.GetAllBoatClasses(clubId))
            .OrderBy(c => c.Name)
            .ToList();
        var regattas = (await _regattaService.GetAllRegattaSummaryAsync(clubInitials)).ToList();

        var fleetColumns = _mapper.Map<IList<FleetColumn>>(fleets);
        foreach (var column in fleetColumns)
        {
            column.RegattaIds = regattaFleets.TryGetValue(column.Id, out var regattaIds)
                ? regattaIds.ToList()
                : new List<Guid>();
        }

        return new FleetManagementViewModel
        {
            ClubInitials = clubInitials,
            Fleets = fleetColumns,
            BoatClasses = boatClasses,
            Regattas = regattas,
            Competitors = competitors.Select(c => new CompetitorRow
            {
                Id = c.Id,
                Name = c.Name,
                SailNumber = c.SailNumber,
                BoatClassId = c.BoatClassId,
                IsActive = c.IsActive,
                FleetMembership = fleets.ToDictionary(
                    f => f.Id,
                    f => membership.TryGetValue(c.Id, out var ids) && ids.Contains(f.Id))
            }).ToList()
        };
    }
}
