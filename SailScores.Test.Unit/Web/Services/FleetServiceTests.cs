using AutoMapper;
using Moq;
using SailScores.Core.Model;
using SailScores.Web.Models.SailScores;
using SailScores.Web.Services;
using SailScores.Web.Services.Interfaces;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace SailScores.Test.Unit.Web.Services;

public class FleetServiceTests
{
    private readonly Mock<SailScores.Core.Services.IClubService> _coreClubServiceMock;
    private readonly Mock<SailScores.Core.Services.IFleetService> _coreFleetServiceMock;
    private readonly Mock<SailScores.Core.Services.ICompetitorService> _coreCompetitorServiceMock;
    private readonly Mock<IRegattaService> _regattaServiceMock;
    private readonly Mock<SailScores.Core.Services.IScoringService> _scoringServiceMock = new();
    private readonly IMapper _mapper;
    private readonly FleetService _service;

    private readonly Guid _clubId = Guid.NewGuid();
    private const string ClubInitials = "TEST";

    public FleetServiceTests()
    {
        _coreClubServiceMock = new Mock<SailScores.Core.Services.IClubService>();
        _coreFleetServiceMock = new Mock<SailScores.Core.Services.IFleetService>();
        _coreCompetitorServiceMock = new Mock<SailScores.Core.Services.ICompetitorService>();
        _regattaServiceMock = new Mock<IRegattaService>();
        _mapper = Utilities.MapperBuilder.GetSailScoresMapper();

        _coreClubServiceMock.Setup(s => s.GetClubId(ClubInitials)).ReturnsAsync(_clubId);
        _coreClubServiceMock.Setup(s => s.GetMinimalForSelectedBoatsFleets(_clubId)).ReturnsAsync(new List<Fleet>());
        _coreClubServiceMock.Setup(s => s.GetAllBoatClasses(_clubId)).ReturnsAsync(new List<BoatClass>());
        _coreCompetitorServiceMock.Setup(s => s.GetCompetitorsAsync(_clubId, null, true)).ReturnsAsync(new List<Competitor>());
        _coreFleetServiceMock.Setup(s => s.GetCompetitorFleetMembership(_clubId)).ReturnsAsync(new Dictionary<Guid, IList<Guid>>());
        _coreFleetServiceMock.Setup(s => s.GetClubRegattaFleets(_clubId)).ReturnsAsync(new Dictionary<Guid, IEnumerable<Guid>>());
        _regattaServiceMock.Setup(s => s.GetAllRegattaSummaryAsync(ClubInitials)).ReturnsAsync(new List<RegattaSummaryViewModel>());

        _service = new FleetService(
            _coreClubServiceMock.Object,
            _coreFleetServiceMock.Object,
            _coreCompetitorServiceMock.Object,
            _regattaServiceMock.Object,
            new Mock<ITeamPageService>().Object,
            _scoringServiceMock.Object,
            _mapper);
    }

    [Fact]
    public async Task GetFleetManagementViewModel_Always_OnlyIncludesSelectedBoatsFleetsAsColumns()
    {
        var selectedBoatsFleet = new Fleet { Id = Guid.NewGuid(), Name = "Selected Boats Fleet", ClubId = _clubId };
        _coreClubServiceMock
            .Setup(s => s.GetMinimalForSelectedBoatsFleets(_clubId))
            .ReturnsAsync(new List<Fleet> { selectedBoatsFleet });
        _coreCompetitorServiceMock
            .Setup(s => s.GetCompetitorsAsync(_clubId, null, true))
            .ReturnsAsync(new List<Competitor>());
        _coreFleetServiceMock
            .Setup(s => s.GetCompetitorFleetMembership(_clubId))
            .ReturnsAsync(new Dictionary<Guid, IList<Guid>>());

        var result = await _service.GetFleetManagementViewModel(ClubInitials);

        var fleet = Assert.Single(result.Fleets);
        Assert.Equal(selectedBoatsFleet.Id, fleet.Id);
    }

    [Fact]
    public async Task GetFleetManagementViewModel_CompetitorInFleet_MarksFleetMembershipTrue()
    {
        var fleet = new Fleet { Id = Guid.NewGuid(), Name = "Fleet", ClubId = _clubId };
        var competitor = new Competitor { Id = Guid.NewGuid(), Name = "Comp1", ClubId = _clubId };

        _coreClubServiceMock
            .Setup(s => s.GetMinimalForSelectedBoatsFleets(_clubId))
            .ReturnsAsync(new List<Fleet> { fleet });
        _coreCompetitorServiceMock
            .Setup(s => s.GetCompetitorsAsync(_clubId, null, true))
            .ReturnsAsync(new List<Competitor> { competitor });
        _coreFleetServiceMock
            .Setup(s => s.GetCompetitorFleetMembership(_clubId))
            .ReturnsAsync(new Dictionary<Guid, IList<Guid>>
            {
                { competitor.Id, new List<Guid> { fleet.Id } }
            });

        var result = await _service.GetFleetManagementViewModel(ClubInitials);

        var row = Assert.Single(result.Competitors);
        Assert.True(row.FleetMembership[fleet.Id]);
    }

    [Fact]
    public async Task GetFleetManagementViewModel_CompetitorNotInFleet_MarksFleetMembershipFalse()
    {
        var fleet = new Fleet { Id = Guid.NewGuid(), Name = "Fleet", ClubId = _clubId };
        var competitor = new Competitor { Id = Guid.NewGuid(), Name = "Comp1", ClubId = _clubId };

        _coreClubServiceMock
            .Setup(s => s.GetMinimalForSelectedBoatsFleets(_clubId))
            .ReturnsAsync(new List<Fleet> { fleet });
        _coreCompetitorServiceMock
            .Setup(s => s.GetCompetitorsAsync(_clubId, null, true))
            .ReturnsAsync(new List<Competitor> { competitor });
        _coreFleetServiceMock
            .Setup(s => s.GetCompetitorFleetMembership(_clubId))
            .ReturnsAsync(new Dictionary<Guid, IList<Guid>>());

        var result = await _service.GetFleetManagementViewModel(ClubInitials);

        var row = Assert.Single(result.Competitors);
        Assert.False(row.FleetMembership[fleet.Id]);
    }

    [Fact]
    public async Task GetFleetManagementViewModel_Always_IncludesBoatClassesOrderedByName()
    {
        _coreClubServiceMock
            .Setup(s => s.GetAllBoatClasses(_clubId))
            .ReturnsAsync(new List<BoatClass>
            {
                new() { Id = Guid.NewGuid(), Name = "Zulu" },
                new() { Id = Guid.NewGuid(), Name = "Alpha" }
            });

        var result = await _service.GetFleetManagementViewModel(ClubInitials);

        Assert.Equal(2, result.BoatClasses.Count);
        Assert.Equal("Alpha", result.BoatClasses[0].Name);
        Assert.Equal("Zulu", result.BoatClasses[1].Name);
    }

    [Fact]
    public async Task GetFleetManagementViewModel_Always_IncludesRegattasFromRegattaService()
    {
        var regatta = new RegattaSummaryViewModel { Id = Guid.NewGuid(), Name = "Fall Regatta" };
        _regattaServiceMock
            .Setup(s => s.GetAllRegattaSummaryAsync(ClubInitials))
            .ReturnsAsync(new List<RegattaSummaryViewModel> { regatta });

        var result = await _service.GetFleetManagementViewModel(ClubInitials);

        var returned = Assert.Single(result.Regattas);
        Assert.Equal(regatta.Id, returned.Id);
    }

    [Fact]
    public async Task GetFleetManagementViewModel_FleetInRegatta_PopulatesFleetColumnRegattaIds()
    {
        var fleet = new Fleet { Id = Guid.NewGuid(), Name = "Fleet", ClubId = _clubId };
        var regattaId = Guid.NewGuid();
        _coreClubServiceMock
            .Setup(s => s.GetMinimalForSelectedBoatsFleets(_clubId))
            .ReturnsAsync(new List<Fleet> { fleet });
        _coreFleetServiceMock
            .Setup(s => s.GetClubRegattaFleets(_clubId))
            .ReturnsAsync(new Dictionary<Guid, IEnumerable<Guid>>
            {
                { fleet.Id, new List<Guid> { regattaId } }
            });

        var result = await _service.GetFleetManagementViewModel(ClubInitials);

        var column = Assert.Single(result.Fleets);
        Assert.Contains(regattaId, column.RegattaIds);
    }

    [Fact]
    public async Task GetFleetManagementViewModel_FleetActive_PopulatesFleetColumnIsActive()
    {
        var fleet = new Fleet { Id = Guid.NewGuid(), Name = "Fleet", ClubId = _clubId, IsActive = true };
        _coreClubServiceMock
            .Setup(s => s.GetMinimalForSelectedBoatsFleets(_clubId))
            .ReturnsAsync(new List<Fleet> { fleet });

        var result = await _service.GetFleetManagementViewModel(ClubInitials);

        var column = Assert.Single(result.Fleets);
        Assert.True(column.IsActive);
    }

    [Fact]
    public void GetFleetFilterOptions_FleetTypes_ListBoatsByMembershipOrClassAndSkipWholeClub()
    {
        var mc = new BoatClass { Id = Guid.NewGuid(), Name = "MC" };
        var m15 = new BoatClass { Id = Guid.NewGuid(), Name = "M15" };
        var mcBoat = new Competitor { Id = Guid.NewGuid(), BoatClassId = mc.Id };
        var m15Boat = new Competitor { Id = Guid.NewGuid(), BoatClassId = m15.Id };
        var fleets = new List<Fleet>
        {
            new() { Id = Guid.NewGuid(), Name = "Wednesday", IsActive = true,
                FleetType = SailScores.Api.Enumerations.FleetType.SelectedBoats,
                Competitors = new List<Competitor> { m15Boat } },
            new() { Id = Guid.NewGuid(), Name = "MC Scows", IsActive = true,
                FleetType = SailScores.Api.Enumerations.FleetType.SelectedClasses,
                BoatClasses = new List<BoatClass> { mc } },
            new() { Id = Guid.NewGuid(), Name = "Everyone", IsActive = true,
                FleetType = SailScores.Api.Enumerations.FleetType.AllBoatsInClub }
        };

        var options = FleetService.GetFleetFilterOptions(fleets, new[] { mcBoat, m15Boat });

        Assert.Equal(new[] { "MC Scows", "Wednesday" }, options.Select(o => o.Name));
        Assert.Equal(new[] { mcBoat.Id }, options[0].CompetitorIds);
        Assert.Equal(new[] { m15Boat.Id }, options[1].CompetitorIds);
    }

    [Fact]
    public void GetFleetFilterOptions_InactiveFleet_ListedAfterActiveFleets()
    {
        var fleets = new List<Fleet>
        {
            new() { Id = Guid.NewGuid(), Name = "A 2019 fleet", IsActive = false,
                FleetType = SailScores.Api.Enumerations.FleetType.SelectedBoats },
            new() { Id = Guid.NewGuid(), Name = "Z current fleet", IsActive = true,
                FleetType = SailScores.Api.Enumerations.FleetType.SelectedBoats }
        };

        var options = FleetService.GetFleetFilterOptions(fleets, new List<Competitor>());

        Assert.Equal(new[] { "Z current fleet", "A 2019 fleet" }, options.Select(o => o.Name));
        Assert.All(options, o => Assert.Empty(o.CompetitorIds));
    }

    [Fact]
    public async Task GetBlankFleetWithOptionsAsync_ClubFleets_FillsFleetFilterOptions()
    {
        var boat = new Competitor { Id = Guid.NewGuid() };
        _coreCompetitorServiceMock
            .Setup(s => s.GetCompetitorsAsync(_clubId, null, true))
            .ReturnsAsync(new List<Competitor> { boat });
        _coreClubServiceMock
            .Setup(s => s.GetAllFleets(_clubId))
            .ReturnsAsync(new List<Fleet>
            {
                new() { Id = Guid.NewGuid(), Name = "Wednesday", IsActive = true,
                    FleetType = SailScores.Api.Enumerations.FleetType.SelectedBoats,
                    Competitors = new List<Competitor> { boat } }
            });

        var vm = await _service.GetBlankFleetWithOptionsAsync(ClubInitials, null);

        var option = Assert.Single(vm.FleetFilterOptions);
        Assert.Equal(new[] { boat.Id }, option.CompetitorIds);
    }

    [Theory]
    [InlineData(SailScores.Api.Enumerations.ScoringCalculatorType.Shrs2026, true)]
    [InlineData(SailScores.Api.Enumerations.ScoringCalculatorType.AppendixA, false)]
    public async Task GetBlankFleetWithOptionsAsync_RegattaScoringSystem_ShrsTipOnlyForShrs(
        SailScores.Api.Enumerations.ScoringCalculatorType type, bool isShrs)
    {
        var systemId = Guid.NewGuid();
        var regatta = new Regatta
        {
            Id = Guid.NewGuid(),
            ClubId = _clubId,
            Name = "Spring Heats",
            ScoringSystemId = systemId,
            Season = new Season { Id = Guid.NewGuid(), Name = "2026" }
        };
        _regattaServiceMock.Setup(s => s.GetRegattaAsync(regatta.Id)).ReturnsAsync(regatta);
        _coreClubServiceMock.Setup(s => s.GetAllFleets(_clubId)).ReturnsAsync(new List<Fleet>());
        _scoringServiceMock.Setup(s => s.GetScoringSystemAsync(systemId))
            .ReturnsAsync(new ScoringSystem { Id = systemId, CalculatorType = type });

        var vm = await _service.GetBlankFleetWithOptionsAsync(ClubInitials, regatta.Id);

        Assert.Equal(isShrs, vm.IsShrs);
    }
}
