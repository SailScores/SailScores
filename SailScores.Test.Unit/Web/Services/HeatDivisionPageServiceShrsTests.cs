using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Moq;
using SailScores.Api.Enumerations;
using SailScores.Core.Model;
using SailScores.Core.Scoring.RaceSets;
using SailScores.Core.Services;
using SailScores.Web.Models.SailScores;
using SailScores.Web.Services;
using Xunit;

namespace SailScores.Test.Unit.Web.Services;

// The Divide page for an SHRS series: the model from IShrsDivisionService's plan, and confirming.
public class HeatDivisionPageServiceShrsTests
{
    private const string ClubInitials = "LHYC";
    private readonly Guid _clubId = Guid.NewGuid();
    private readonly Guid _fleetId = Guid.NewGuid();
    private readonly Mock<IClubService> _clubService = new();
    private readonly Mock<ISeriesService> _seriesService = new();
    private readonly Mock<IScoringService> _scoringService = new();
    private readonly Mock<ICompetitorService> _competitorService = new();
    private readonly Mock<IRaceSetService> _raceSetService = new();
    private readonly Mock<IShrsDivisionService> _shrsService = new();
    private readonly Mock<IRegattaService> _regattaService = new();
    private readonly Series _series;
    private readonly HeatDivisionPageService _service;
    private readonly List<HeatDivisionBoat> _boats;

    public HeatDivisionPageServiceShrsTests()
    {
        _series = new Series { Id = Guid.NewGuid(), ClubId = _clubId, Name = "Nationals", FleetId = _fleetId };
        _clubService.Setup(c => c.GetClubId(ClubInitials)).ReturnsAsync(_clubId);
        _clubService.Setup(c => c.GetAllFleets(_clubId)).ReturnsAsync(new List<Fleet>
        {
            new() { Id = _fleetId, Name = "Lasers", IsActive = true }
        });
        _seriesService.Setup(s => s.GetOneSeriesAsync(_series.Id)).ReturnsAsync(_series);
        _scoringService.Setup(s => s.GetScoringSystemFromCacheAsync(It.IsAny<Series>()))
            .ReturnsAsync(new ScoringSystem { CalculatorType = ScoringCalculatorType.Shrs2026 });
        _raceSetService.Setup(s => s.GetRaceSetsAsync(_series.Id)).ReturnsAsync(new List<RaceSet>());
        _boats = new[] { "11", "12", "21", "22" }
            .Select(n => new HeatDivisionBoat { Id = Guid.NewGuid(), SailNumber = n, Name = n })
            .ToList();
        _competitorService.Setup(c => c.GetCompetitorsAsync(_clubId, _fleetId, false))
            .ReturnsAsync(new List<Competitor>());
        _service = new HeatDivisionPageService(_clubService.Object, _seriesService.Object, _scoringService.Object,
            _competitorService.Object, _raceSetService.Object, new Mock<IHeatDivisionService>().Object,
            _regattaService.Object, _shrsService.Object);
    }

    private Guid Id(string sail) => _boats.Single(b => b.SailNumber == sail).Id;

    private void Propose(ShrsDivisionPlan plan) =>
        _shrsService.Setup(s => s.ProposeAsync(_series.Id, It.IsAny<ShrsDivisionChoices>())).ReturnsAsync(plan);

    private ShrsDivisionPlan Movement() => new()
    {
        SeriesId = _series.Id,
        Kind = ShrsDivisionKind.Movement,
        TargetTitle = "Race 2",
        FromTitle = "Race 1",
        FleetId = _fleetId,
        Boats = _boats,
        Heats = [[Id("11"), Id("22")], [Id("12"), Id("21")]],
        HeatNames = ["1", "2"],
        HeatCountOptions = [2],
        Method = ShrsMovementMethod.Table,
        MethodOptions = [ShrsMovementMethod.Table, ShrsMovementMethod.OddEven],
        Before = new Dictionary<Guid, ShrsBefore>
        {
            [Id("11")] = new("1", 1, "1"),
            [Id("12")] = new("1", 2, "DNF")
        },
        CanDivideIntoFinals = true
    };

    // Re-dividing a qualifying race opens on its heats as confirmed, with its movement method.
    [Fact]
    public async Task GetAsync_RedivideFirstOpen_ShowsTheConfirmedHeats()
    {
        var raceSetId = Guid.NewGuid();
        var starts = new List<Race>
        {
            new() { Id = Guid.NewGuid(), StartRank = 1, StartName = "1" },
            new() { Id = Guid.NewGuid(), StartRank = 2, StartName = "2" }
        };
        _raceSetService.Setup(s => s.GetRaceSetAsync(raceSetId)).ReturnsAsync(new RaceSet
        {
            Id = raceSetId,
            Races = starts,
            Settings = new RaceSetSettings { Movement = ShrsMovementMethod.OddEven }
        });
        RaceEntry Entry(int start, string sail, int order) => new()
        {
            RaceId = starts[start].Id, CompetitorId = Id(sail), Order = order, Reason = RaceEntryReason.Divided
        };
        _raceSetService.Setup(s => s.GetEntriesAsync(It.IsAny<IEnumerable<Guid>>()))
            .ReturnsAsync(new Dictionary<Guid, IList<RaceEntry>>
            {
                [starts[0].Id] = [Entry(0, "21", 2), Entry(0, "12", 1)],
                [starts[1].Id] = [Entry(1, "11", 1), Entry(1, "22", 2)]
            });
        var choices = new List<ShrsDivisionChoices>();
        _shrsService.Setup(s => s.ProposeAsync(_series.Id, Capture.In(choices)))
            .ReturnsAsync(Movement() with { TargetRaceSetId = raceSetId });

        var model = await _service.GetAsync(ClubInitials, _series.Id, new HeatDivisionQuery());

        Assert.True(model.ShowsSaved);
        Assert.Equal("Re-divide the fleet for Race 2", model.Title);
        Assert.Equal(new[] { Id("12"), Id("21") }, model.Heats[0].Boats.Select(b => b.Id));
        Assert.Equal(new[] { Id("11"), Id("22") }, model.Heats[1].Boats.Select(b => b.Id));
        Assert.Equal(ShrsMovementMethod.OddEven, choices[^1].Method);
        Assert.Equal(2, choices[^1].Heats);
    }

    [Fact]
    public async Task GetAsync_Movement_HeatTitlesAndEachBoatsResultBefore()
    {
        Propose(Movement());

        var model = await _service.GetAsync(ClubInitials, _series.Id, new HeatDivisionQuery());

        Assert.True(model.IsShrs);
        Assert.Equal("Divide the fleet for Race 2", model.Title);
        Assert.Equal(new[] { "Heat 1", "Heat 2" }, model.Heats.Select(h => h.Title));
        Assert.Equal("1st in heat 1", model.Heats[0].Boats[0].Detail);
        Assert.Equal("DNF in heat 1, 2nd for movement", model.Heats[1].Boats[0].Detail);
        Assert.Equal(2, model.MethodOptions.Count);
        Assert.True(model.CanDivideIntoFinals);
        Assert.Empty(model.WithdrawnBoats);
    }

    [Fact]
    public async Task GetAsync_Finals_FleetNamesAndRankingRows()
    {
        Propose(new ShrsDivisionPlan
        {
            SeriesId = _series.Id,
            Kind = ShrsDivisionKind.Finals,
            TargetTitle = "Final 1",
            Boats = _boats,
            Heats = [[Id("11"), Id("21")], [Id("12"), Id("22")]],
            HeatNames = ["Gold", "Silver"],
            HeatCountOptions = [1, 2],
            Ranking = new ShrsRanking
            {
                Boats = [Id("11"), Id("21"), Id("12"), Id("22")],
                Totals = new Dictionary<Guid, decimal> { [Id("11")] = 2, [Id("21")] = 3, [Id("12")] = 5, [Id("22")] = 6 },
                Excluded = new Dictionary<Guid, IReadOnlySet<int>> { [Id("12")] = new HashSet<int> { 2 } }
            },
            RankingRaces = ["Race 1", "Race 2"],
            RankingDiscards = 1,
            TemporaryDiscard = true,
            TiesAcrossFleets = [[Id("21"), Id("12")]]
        });

        var model = await _service.GetAsync(ClubInitials, _series.Id, new HeatDivisionQuery { Finals = true });

        Assert.Equal("Divide into finals fleets", model.Title);
        Assert.Equal(new[] { "Gold", "Silver" }, model.Heats.Select(h => h.Title));
        Assert.Equal(new[] { "Gold", "Gold", "Silver", "Silver" }, model.Ranking.Select(r => r.Fleet));
        Assert.Equal(new[] { "Race 2" }, model.Ranking[2].Excluded);
        Assert.True(model.TemporaryDiscard);
        Assert.Contains(model.Notes, n => n.StartsWith("21 and 12 are tied in the qualifying ranking"));
    }

    [Fact]
    public async Task ConfirmAsync_Movement_PostedHeatsTheMethodAndRescores()
    {
        Propose(Movement());
        var raceSetId = Guid.NewGuid();
        _shrsService.Setup(s => s.ConfirmAsync(_series.Id, It.IsAny<ShrsDivisionConfirmation>(), "pat"))
            .ReturnsAsync(raceSetId);
        _raceSetService.Setup(s => s.GetRaceSetAsync(raceSetId)).ReturnsAsync(new RaceSet { Id = raceSetId, Number = 2 });

        var number = await _service.ConfirmAsync(ClubInitials, _series.Id, new HeatDivisionForm
        {
            Placement = [$"0:{Id("22")}", $"0:{Id("11")}", $"1:{Id("12")}", $"1:{Id("21")}"],
            Date = new DateTime(2026, 6, 6)
        }, "pat");

        Assert.Equal(2, number);
        _shrsService.Verify(s => s.ConfirmAsync(_series.Id, It.Is<ShrsDivisionConfirmation>(c =>
            c.Kind == ShrsDivisionKind.Movement
            && c.Method == ShrsMovementMethod.Table
            && c.Heats[0][0] == Id("22")
            && c.Heats[1].Count == 2
            && c.StartLabel == "Heat"), "pat"));
        _seriesService.Verify(s => s.UpdateSeriesResults(_series.Id, "pat", true));
    }

    [Fact]
    public async Task ConfirmAsync_FinalsStarted_RefusedWithTheProblem()
    {
        Propose(new ShrsDivisionPlan { SeriesId = _series.Id, Kind = ShrsDivisionKind.Finals, Problem = "The finals have started." });

        var ex = await Assert.ThrowsAsync<RaceSetRuleException>(() =>
            _service.ConfirmAsync(ClubInitials, _series.Id, new HeatDivisionForm(), "pat"));

        Assert.Equal("The finals have started.", ex.Message);
    }
}
