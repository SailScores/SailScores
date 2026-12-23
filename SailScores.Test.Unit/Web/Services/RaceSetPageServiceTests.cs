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

public class RaceSetPageServiceTests
{
    private const string ClubInitials = "LHYC";
    private readonly Guid _clubId = Guid.NewGuid();
    private readonly Mock<IClubService> _clubService = new();
    private readonly Mock<ISeriesService> _seriesService = new();
    private readonly Mock<IRaceSetService> _raceSetService = new();
    private readonly Mock<IScoringService> _scoringService = new();
    private readonly Mock<ICompetitorService> _competitorService = new();
    private readonly Mock<IRegattaService> _regattaService = new();
    private readonly Series _series;
    private readonly RaceSetPageService _service;

    public RaceSetPageServiceTests()
    {
        _series = new Series
        {
            Id = Guid.NewGuid(), ClubId = _clubId, Name = "Nationals", UrlName = "nationals",
            Season = new Season { UrlName = "2026" }, Type = SeriesType.Regatta
        };
        _clubService.Setup(c => c.GetClubId(ClubInitials)).ReturnsAsync(_clubId);
        _clubService.Setup(c => c.GetAllFleets(_clubId)).ReturnsAsync(new List<Fleet>());
        _seriesService.Setup(s => s.GetOneSeriesAsync(_series.Id)).ReturnsAsync(_series);
        UseSystem(ScoringCalculatorType.Hms2022, promoteCount: 4);
        _raceSetService.Setup(s => s.GetRaceSetsAsync(_series.Id)).ReturnsAsync(new List<RaceSet>());
        _service = new RaceSetPageService(
            _clubService.Object, _seriesService.Object, _raceSetService.Object, _scoringService.Object,
            _competitorService.Object, _regattaService.Object);
    }

    private void UseSystem(ScoringCalculatorType type, int? promoteCount = null) =>
        _scoringService.Setup(s => s.GetScoringSystemFromCacheAsync(It.IsAny<Series>()))
            .ReturnsAsync(new ScoringSystem
            {
                CalculatorType = type,
                EffectiveSettings = new ScoringSystemSettings { PromoteCount = promoteCount }
            });

    private RaceSet RaceSet(int number, params Race[] heats) => new()
    {
        Id = Guid.NewGuid(), ClubId = _clubId, SeriesId = _series.Id, Number = number,
        Settings = new RaceSetSettings(), Races = heats.ToList()
    };

    private static Race Heat(string name, int rank, int boats, Fleet fleet = null, DateTime? date = null) => new()
    {
        Id = Guid.NewGuid(), StartName = name, StartRank = rank, Name = $"Heat {name}", Fleet = fleet, Date = date,
        Scores = Enumerable.Range(0, boats).Select(_ => new Score()).ToList()
    };

    // Race 1 scored; in Race 2 heat C is scored and A and B are to score: the lowest first
    // (HMS 1.2). Race 3's empty heats wait.
    [Fact]
    public async Task GetIndexAsync_EventUnderWay_NextHeatIsTheLowestToScoreInTheFirstRace()
    {
        var race1 = RaceSet(1, Heat("A", 1, 4), Heat("B", 2, 4));
        var race2 = RaceSet(2, Heat("A", 1, 0), Heat("B", 2, 0), Heat("C", 3, 5));
        var race3 = RaceSet(3, Heat("A", 1, 0), Heat("B", 2, 0));
        _raceSetService.Setup(s => s.GetRaceSetsAsync(_series.Id))
            .ReturnsAsync(new List<RaceSet> { race1, race2, race3 });

        var model = await _service.GetIndexAsync(ClubInitials, _series.Id);

        Assert.Equal(2, model.NextHeatRaceSetNumber);
        Assert.Equal("B", model.NextHeat.StartName);
        Assert.Equal(new[] { "2B" }, model.RaceSets
            .SelectMany(rs => rs.Heats.Where(h => h.IsNext).Select(h => $"{rs.Number}{h.StartName}")));
    }

    [Fact]
    public async Task GetIndexAsync_AbandonedHeatSkippedAndAllScored_NoNextHeat()
    {
        var abandoned = Heat("B", 2, 0);
        abandoned.State = RaceState.Abandoned;
        _raceSetService.Setup(s => s.GetRaceSetsAsync(_series.Id))
            .ReturnsAsync(new List<RaceSet> { RaceSet(1, Heat("A", 1, 4), abandoned) });

        var model = await _service.GetIndexAsync(ClubInitials, _series.Id);

        Assert.Null(model.NextHeat);
        Assert.Null(model.NextHeatRaceSetNumber);
    }

    [Fact]
    public async Task GetIndexAsync_AnotherClubsSeries_Null()
    {
        _series.ClubId = Guid.NewGuid();

        Assert.Null(await _service.GetIndexAsync(ClubInitials, _series.Id));
    }

    private static Race WithState(Race heat, RaceState state)
    {
        heat.State = state;
        return heat;
    }

    // Race 1 and Race 3 are ready (Race 3's abandoned heat doesn't need results); Race 2 waits for
    // its empty heat, and Race 4 is already Raced. One rescore for the lot.
    [Fact]
    public async Task MakeAllFinalAsync_ReadyRaces_ThoseMadeFinalAndRescoredOnce()
    {
        var race1 = RaceSet(1, WithState(Heat("A", 1, 4), RaceState.Preliminary),
            WithState(Heat("B", 2, 4), RaceState.Preliminary));
        var race2 = RaceSet(2, WithState(Heat("A", 1, 4), RaceState.Preliminary), Heat("B", 2, 0));
        var race3 = RaceSet(3, WithState(Heat("A", 1, 4), RaceState.Preliminary),
            WithState(Heat("B", 2, 0), RaceState.Abandoned));
        var race4 = RaceSet(4, WithState(Heat("A", 1, 4), RaceState.Raced));
        _raceSetService.Setup(s => s.GetRaceSetsAsync(_series.Id))
            .ReturnsAsync(new List<RaceSet> { race1, race2, race3, race4 });
        _raceSetService.Setup(s => s.MakeFinalAsync(It.IsAny<Guid>(), "scorer")).ReturnsAsync(1);

        var titles = await _service.MakeAllFinalAsync(ClubInitials, _series.Id, null, "scorer");

        Assert.Equal(new[] { "Race 1", "Race 3" }, titles);
        _raceSetService.Verify(s => s.MakeFinalAsync(race1.Id, "scorer"), Times.Once);
        _raceSetService.Verify(s => s.MakeFinalAsync(race3.Id, "scorer"), Times.Once);
        _raceSetService.Verify(s => s.MakeFinalAsync(race2.Id, It.IsAny<string>()), Times.Never);
        _raceSetService.Verify(s => s.MakeFinalAsync(race4.Id, It.IsAny<string>()), Times.Never);
        _seriesService.Verify(s => s.UpdateSeriesResults(_series.Id, "scorer", true), Times.Once);
    }

    [Fact]
    public async Task MakeAllFinalAsync_NothingReady_NoRescore()
    {
        _raceSetService.Setup(s => s.GetRaceSetsAsync(_series.Id))
            .ReturnsAsync(new List<RaceSet> { RaceSet(1, WithState(Heat("A", 1, 4), RaceState.Raced)) });

        var titles = await _service.MakeAllFinalAsync(ClubInitials, _series.Id, null, "scorer");

        Assert.Empty(titles);
        _seriesService.Verify(s => s.UpdateSeriesResults(It.IsAny<Guid>(), It.IsAny<string>(),
            It.IsAny<bool>()), Times.Never);
    }

    [Fact]
    public async Task MakeAllFinalAsync_AnotherClubsSeries_Unauthorized()
    {
        _series.ClubId = Guid.NewGuid();

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            _service.MakeAllFinalAsync(ClubInitials, _series.Id, null, "scorer"));
    }

    [Theory]
    [InlineData("Race 3", "Race 3")]
    [InlineData("Race 1|Race 2", "Races 1 and 2")]
    [InlineData("Race 1|Race 2|Race 3|Race 4|Race 5|Race 6", "Races 1–6")]
    [InlineData("Race 1|Race 2|Race 4", "Races 1, 2 and 4")]
    [InlineData("Race 6|Final 1", "Race 6 and Final 1")]
    public void Names_Titles_JoinedInWords(string titles, string expected)
    {
        Assert.Equal(expected,
            SailScores.Web.Models.SailScores.RaceSetIndexViewModel.Names(titles.Split('|')));
    }

    [Fact]
    public async Task GetIndexAsync_HmsSeries_LabelsDefaultsAndHeats()
    {
        var fleet = new Fleet { Id = Guid.NewGuid(), Name = "Fleet", IsActive = false };
        _clubService.Setup(c => c.GetAllFleets(_clubId)).ReturnsAsync(new List<Fleet>
        {
            fleet,
            new() { Id = Guid.NewGuid(), Name = "Old", IsActive = false },
            new() { Id = Guid.NewGuid(), Name = "Active", IsActive = true }
        });
        var raceSet = RaceSet(1, Heat("A", 1, 4, fleet, new DateTime(2026, 6, 6)), Heat("B", 2, 3, fleet),
            Heat("C", 3, 0, fleet));
        raceSet.Settings.HeatScoring = HeatScoring.Separately;
        _raceSetService.Setup(s => s.GetRaceSetsAsync(_series.Id)).ReturnsAsync(new List<RaceSet> { raceSet });

        var model = await _service.GetIndexAsync(ClubInitials, _series.Id);

        Assert.Equal("Race", model.RaceSetLabel);
        Assert.Equal("Heat", model.RaceLabel);
        Assert.Equal("/LHYC/2026/nationals", model.SeriesPath);
        Assert.Equal(4, model.DefaultPromoteCount);
        Assert.Equal(3, model.DefaultStartCount);
        Assert.Equal(new DateTime(2026, 6, 6), model.DefaultDate);
        // The series' fleet is offered though inactive; other inactive fleets aren't.
        Assert.Equal(fleet.Id, model.DefaultFleetId);
        Assert.Equal(new[] { "Active", "Fleet" }, model.FleetOptions.Select(f => f.Name));
        var item = Assert.Single(model.RaceSets);
        Assert.Equal(HeatScoring.Separately, item.HeatScoring);
        Assert.Equal(4, item.EffectivePromoteCount);
        Assert.Equal(new[] { 4, 3, 0 }, item.Heats.Select(h => h.BoatCount));
        Assert.True(item.HasResults);
    }

    [Fact]
    public async Task UsesHeatsAsync_HmsOrAppendixA()
    {
        Assert.True(await _service.UsesHeatsAsync(_series));

        UseSystem(ScoringCalculatorType.AppendixA);

        Assert.False(await _service.UsesHeatsAsync(_series));
    }

    [Fact]
    public async Task CreateAsync_UsesTheFormatsLabelsAndRescores()
    {
        var fleetId = Guid.NewGuid();

        await _service.CreateAsync(ClubInitials, _series.Id, 2, fleetId, new DateTime(2026, 6, 6, 14, 0, 0), "pat");

        _raceSetService.Verify(s => s.CreateWithStartsAsync(_series.Id, 2, fleetId, new DateTime(2026, 6, 6),
            "Race", "Heat", "pat"));
        _seriesService.Verify(s => s.UpdateSeriesResults(_series.Id, "pat", true));
    }

    [Fact]
    public async Task DeleteAsync_HeatHasResults_RefusedInTheFormatsWords()
    {
        var raceSet = RaceSet(2, Heat("A", 1, 1));
        _raceSetService.Setup(s => s.GetRaceSetAsync(raceSet.Id)).ReturnsAsync(raceSet);

        var ex = await Assert.ThrowsAsync<RaceSetRuleException>(() =>
            _service.DeleteAsync(ClubInitials, raceSet.Id, "pat"));

        Assert.Equal("Race 2 has results. Delete its heats' results first.", ex.Message);
        _raceSetService.Verify(s => s.DeleteWithStartsAsync(It.IsAny<Guid>()), Times.Never);
    }

    [Fact]
    public async Task UpdateSettingsAsync_AnotherClubsRaceSet_Unauthorized()
    {
        var raceSet = RaceSet(1);
        raceSet.ClubId = Guid.NewGuid();
        _raceSetService.Setup(s => s.GetRaceSetAsync(raceSet.Id)).ReturnsAsync(raceSet);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            _service.UpdateSettingsAsync(ClubInitials, raceSet.Id, HeatScoring.RunOn, 3, "pat"));
        _raceSetService.Verify(s => s.SaveAsync(It.IsAny<RaceSet>()), Times.Never);
    }

    [Fact]
    public async Task UpdateSettingsAsync_KeepsTheNameAndSavesTheSettings()
    {
        var raceSet = RaceSet(1);
        raceSet.Name = "Final";
        _raceSetService.Setup(s => s.GetRaceSetAsync(raceSet.Id)).ReturnsAsync(raceSet);

        await _service.UpdateSettingsAsync(ClubInitials, raceSet.Id, HeatScoring.RunOn, 6, "pat");

        _raceSetService.Verify(s => s.SaveAsync(It.Is<RaceSet>(rs =>
            rs.Name == "Final" && rs.Settings.HeatScoring == HeatScoring.RunOn && rs.Settings.PromoteCount == 6)));
    }
    private static Race HeatWith(string name, int rank, params (Guid Boat, int? Place, string Code)[] results) => new()
    {
        Id = Guid.NewGuid(), StartName = name, StartRank = rank, Name = $"Heat {name}",
        Scores = results.Select(r => new Score { CompetitorId = r.Boat, Place = r.Place, Code = r.Code }).ToList()
    };

    // Heats run on: heat B's first two finishers without codes move up to heat A.
    [Fact]
    public async Task GetHeatEntryAsync_RunOn_BoatsMovingUpAndTheHeatAbove()
    {
        Guid[] b = Enumerable.Range(0, 6).Select(_ => Guid.NewGuid()).ToArray();
        var heatA = HeatWith("A", 1, (b[4], 1, null), (b[0], 2, null));
        var heatB = HeatWith("B", 2, (b[1], 1, "DSQ"), (b[0], 2, null), (b[2], 3, null), (b[3], 4, null));
        var raceSet = RaceSet(2, heatA, heatB);
        raceSet.Settings = new RaceSetSettings { HeatScoring = HeatScoring.RunOn, PromoteCount = 2 };
        _raceSetService.Setup(s => s.GetRaceSetAsync(raceSet.Id)).ReturnsAsync(raceSet);
        _raceSetService.Setup(s => s.GetRaceSetsAsync(_series.Id)).ReturnsAsync(new List<RaceSet> { raceSet });

        var forA = await _service.GetHeatEntryAsync(ClubInitials, raceSet.Id, heatA.Id);
        var forB = await _service.GetHeatEntryAsync(ClubInitials, raceSet.Id, heatB.Id);

        Assert.Equal("B", forA.HeatBelowName);
        Assert.Equal(new[] { b[0], b[2] }, forA.MovingUpIds);
        Assert.False(forA.Promotes);
        Assert.True(forB.Promotes);
        Assert.Equal("A", forB.HeatAboveName);
        Assert.True(forB.HeatAboveHasResults);
        Assert.Equal(new[] { b[4], b[0] }, forB.HeatAboveBoatIds);
        Assert.Equal(new[] { b[0], b[2] }, forB.SavedMovingUpIds);
        Assert.Equal(new[] { "A", "B" }, forB.Heats.Select(h => h.StartName));
        Assert.Equal("Race", forB.RaceSetLabel);
        Assert.Equal("Heat", forB.RaceLabel);
    }

    // Tied for heat B's last place moving up (TIE): Race 2 breaks it for Race 3 (HMS 1.5(a)). In
    // Race 2 itself, after a Race 1 with heats, nothing breaks it: the race officer decides.
    [Fact]
    public async Task GetHeatEntryAsync_TieAtThePromotionBoundary_TieBreakThenRaceOfficer()
    {
        Guid[] b = Enumerable.Range(0, 4).Select(_ => Guid.NewGuid()).ToArray();
        RaceSet Race(int number, HeatScoring scoring, Race above, Race below)
        {
            var raceSet = RaceSet(number, above, below);
            raceSet.Settings = new RaceSetSettings { HeatScoring = scoring, PromoteCount = 2 };
            _raceSetService.Setup(s => s.GetRaceSetAsync(raceSet.Id)).ReturnsAsync(raceSet);
            return raceSet;
        }
        var race1 = Race(1, HeatScoring.Separately,
            HeatWith("A", 1, (b[0], 1, null), (b[2], 2, null)), HeatWith("B", 2, (b[1], 1, null), (b[3], 2, null)));
        var race2Above = HeatWith("A", 1);
        var race2Below = HeatWith("B", 2, (b[0], 1, null), (b[1], 2, null), (b[2], 3, "TIE"), (b[3], 4, null));
        var race2 = Race(2, HeatScoring.RunOn, race2Above, race2Below);
        var race3Above = HeatWith("A", 1);
        var race3Below = HeatWith("B", 2, (b[0], 1, null), (b[1], 2, null), (b[2], 3, "TIE"), (b[3], 4, null));
        var race3 = Race(3, HeatScoring.RunOn, race3Above, race3Below);
        _raceSetService.Setup(s => s.GetRaceSetsAsync(_series.Id))
            .ReturnsAsync(new List<RaceSet> { race1, race2, race3 });
        // In Race 2, b[2] was second and b[1] third.
        SailScores.Core.FlatModel.FlatSeriesScore Record(Guid boat, int race2Place) => new()
        {
            CompetitorId = boat,
            Scores = [new SailScores.Core.FlatModel.FlatCalculatedScore { RaceId = race2.Id, Place = race2Place, ScoreValue = race2Place }]
        };
        _seriesService.Setup(s => s.GetHistoricalResults(It.IsAny<Series>()))
            .ReturnsAsync(new SailScores.Core.FlatModel.FlatResults
            {
                CalculatedScores = [Record(b[0], 1), Record(b[1], 3), Record(b[2], 2), Record(b[3], 4)]
            });

        var inRace2 = await _service.GetHeatEntryAsync(ClubInitials, race2.Id, race2Above.Id);
        var inRace3 = await _service.GetHeatEntryAsync(ClubInitials, race3.Id, race3Above.Id);
        var race3HeatB = await _service.GetHeatEntryAsync(ClubInitials, race3.Id, race3Below.Id);

        Assert.Equal(new[] { b[0] }, inRace2.MovingUpIds);
        Assert.Equal(new[] { b[1], b[2] }, inRace2.MovingUpTiedIds);
        Assert.Equal(1, inRace2.MovingUpTiedPlaces);
        Assert.Equal(new[] { b[0], b[2] }, inRace3.MovingUpIds);
        Assert.Empty(inRace3.MovingUpTiedIds);
        Assert.True(race3HeatB.TieBreakRanks[b[2]] < race3HeatB.TieBreakRanks[b[1]]);
        Assert.Equal(new[] { "TIE" }, race3HeatB.TieCodes);
    }

    // Heats scored separately, without a division: nothing moves up, and the fleet's boats with no
    // result yet in another heat of the race are outlined.
    [Fact]
    public async Task GetHeatEntryAsync_Separately_OutlinesBoatsWithNoResultYet()
    {
        Guid[] b = Enumerable.Range(0, 4).Select(_ => Guid.NewGuid()).ToArray();
        var heatB = HeatWith("B", 2, (b[1], 1, null));
        var raceSet = RaceSet(1, HeatWith("A", 1, (b[0], 1, null)), heatB);
        raceSet.Settings = new RaceSetSettings { HeatScoring = HeatScoring.Separately };
        _raceSetService.Setup(s => s.GetRaceSetAsync(raceSet.Id)).ReturnsAsync(raceSet);
        _raceSetService.Setup(s => s.GetRaceSetsAsync(_series.Id)).ReturnsAsync(new List<RaceSet> { raceSet });
        _competitorService.Setup(c => c.GetCompetitorsAsync(_clubId, It.IsAny<Guid?>(), false))
            .ReturnsAsync(b.Select(id => new Competitor { Id = id }).ToList());

        var model = await _service.GetHeatEntryAsync(ClubInitials, raceSet.Id, heatB.Id);

        Assert.False(model.Promotes);
        Assert.Empty(model.MovingUpIds);
        // b[0] has a result in heat A; b[1], in this heat, stays.
        Assert.Equal(new[] { b[1], b[2], b[3] }, model.ExpectedBoatIds);
        Assert.Equal("No result in Race 1 yet", model.ExpectedHint);
        Assert.False(model.ExpectedAreScheduled);
    }

    // Heats run on, without a division: the heat of the same name in the race before isn't a guide,
    // so nothing is outlined.
    [Fact]
    public async Task GetHeatEntryAsync_RunOnWithoutDivision_NothingOutlined()
    {
        Guid[] b = Enumerable.Range(0, 4).Select(_ => Guid.NewGuid()).ToArray();
        var before = RaceSet(1,
            HeatWith("A", 1, (b[0], 1, null), (b[1], 2, null)),
            HeatWith("B", 2, (b[2], 1, null), (b[3], 2, null)));
        var heatB = HeatWith("B", 2);
        var raceSet = RaceSet(2, HeatWith("A", 1), heatB);
        raceSet.Settings = new RaceSetSettings { HeatScoring = HeatScoring.RunOn };
        _raceSetService.Setup(s => s.GetRaceSetAsync(raceSet.Id)).ReturnsAsync(raceSet);
        _raceSetService.Setup(s => s.GetRaceSetsAsync(_series.Id)).ReturnsAsync(new List<RaceSet> { before, raceSet });

        var model = await _service.GetHeatEntryAsync(ClubInitials, raceSet.Id, heatB.Id);

        Assert.Empty(model.ExpectedBoatIds);
        Assert.Null(model.ExpectedFrom);
        Assert.Null(model.ExpectedHint);
    }

    [Fact]
    public async Task GetHeatEntryAsync_RaceNotInTheRaceSet_Null()
    {
        var raceSet = RaceSet(1, HeatWith("A", 1));
        _raceSetService.Setup(s => s.GetRaceSetAsync(raceSet.Id)).ReturnsAsync(raceSet);

        Assert.Null(await _service.GetHeatEntryAsync(ClubInitials, raceSet.Id, Guid.NewGuid()));
    }
    // Verify runs for each RaceSet, over every boat in the event, naming boats by sail number.
    [Fact]
    public async Task GetIndexAsync_BoatMissingFromARaceSet_VerifyNamesIt()
    {
        var a = new Competitor { Id = Guid.NewGuid(), SailNumber = "101" };
        var b = new Competitor { Id = Guid.NewGuid(), SailNumber = "202" };
        _competitorService.Setup(c => c.GetCompetitorsAsync(_clubId, null, true))
            .ReturnsAsync(new List<Competitor> { a, b });
        var race1 = RaceSet(1, HeatWith("A", 1, (a.Id, 1, null)), HeatWith("B", 2, (b.Id, 1, null)));
        race1.Settings.HeatScoring = HeatScoring.Separately;
        var race2 = RaceSet(2, HeatWith("A", 1, (a.Id, 1, null)));
        race2.Settings.HeatScoring = HeatScoring.RunOn;
        _raceSetService.Setup(s => s.GetRaceSetsAsync(_series.Id)).ReturnsAsync(new List<RaceSet> { race1, race2 });

        var model = await _service.GetIndexAsync(ClubInitials, _series.Id);

        Assert.Empty(model.RaceSets[0].Checks);
        var check = Assert.Single(model.RaceSets[1].Checks);
        Assert.True(check.IsProblem);
        Assert.Equal("202 has no result in this race.", check.Message);
    }

    // The results page: only the races with findings.
    [Fact]
    public async Task GetSeriesChecksAsync_BoatMissingFromARace_ThatRaceOnly()
    {
        var a = new Competitor { Id = Guid.NewGuid(), SailNumber = "101" };
        var b = new Competitor { Id = Guid.NewGuid(), SailNumber = "202" };
        _competitorService.Setup(c => c.GetCompetitorsAsync(_clubId, null, true))
            .ReturnsAsync(new List<Competitor> { a, b });
        var race1 = RaceSet(1, HeatWith("A", 1, (a.Id, 1, null)), HeatWith("B", 2, (b.Id, 1, null)));
        race1.Settings.HeatScoring = HeatScoring.Separately;
        var race2 = RaceSet(2, HeatWith("A", 1, (a.Id, 1, null)));
        race2.Settings.HeatScoring = HeatScoring.RunOn;
        _raceSetService.Setup(s => s.GetRaceSetsAsync(_series.Id)).ReturnsAsync(new List<RaceSet> { race1, race2 });

        var summary = await _service.GetSeriesChecksAsync(ClubInitials, _series.Id);

        var race = Assert.Single(summary.Races);
        Assert.Equal(2, race.Number);
        Assert.True(summary.HasProblems);
        Assert.Equal(_series.Id, summary.SeriesId);
    }

    [Fact]
    public async Task GetSeriesChecksAsync_NoFindings_Null()
    {
        _raceSetService.Setup(s => s.GetRaceSetsAsync(_series.Id)).ReturnsAsync(new List<RaceSet>());

        Assert.Null(await _service.GetSeriesChecksAsync(ClubInitials, _series.Id));
    }
    // The public page: each heat in finishing order, codes last; a boat that moved up shows in its
    // lower heat without points, and its points go with the heat it was scored in.
    [Fact]
    public async Task GetDetailsAsync_RunOn_PointsOnTheScoredHeatAndMovedUpBoatsMarked()
    {
        var a = new Competitor { Id = Guid.NewGuid(), SailNumber = "101", Name = "Ann", UrlName = "ann" };
        var b = new Competitor { Id = Guid.NewGuid(), SailNumber = "202", Name = "Bo" };
        var c = new Competitor { Id = Guid.NewGuid(), SailNumber = "303", Name = "Cy" };
        _competitorService.Setup(s => s.GetCompetitorsAsync(_clubId, null, true))
            .ReturnsAsync(new List<Competitor> { a, b, c });
        var raceSet = RaceSet(2,
            HeatWith("A", 1, (b.Id, 1, null), (a.Id, null, "DSQ")),
            HeatWith("B", 2, (c.Id, 2, null), (b.Id, 1, null)));
        raceSet.Settings.HeatScoring = HeatScoring.RunOn;
        _raceSetService.Setup(s => s.GetRaceSetAsync(raceSet.Id)).ReturnsAsync(raceSet);
        _seriesService.Setup(s => s.GetSeriesDetailsAsync(ClubInitials, "2026", "nationals")).ReturnsAsync(new Series
        {
            FlatResults = new SailScores.Core.FlatModel.FlatResults
            {
                CalculatedScores = new[]
                {
                    Scored(a.Id, raceSet.Id, "A", 4m),
                    Scored(b.Id, raceSet.Id, "A", 1m),
                    Scored(c.Id, raceSet.Id, "B", 2m)
                }
            }
        });

        var model = await _service.GetDetailsAsync(ClubInitials, raceSet.Id);

        Assert.Equal("Race 2", model.Title);
        Assert.Equal("/LHYC/2026/nationals", model.SeriesPath);
        var heatA = model.Heats[0].Results;
        Assert.Equal(new[] { "202", "101" }, heatA.Select(r => r.SailNumber));
        Assert.Equal(new decimal?[] { 1m, 4m }, heatA.Select(r => r.Points));
        Assert.Equal("DSQ", heatA[1].Code);
        Assert.Equal("ann", heatA[1].CompetitorUrlName);
        var heatB = model.Heats[1].Results;
        Assert.Equal(new[] { "202", "303" }, heatB.Select(r => r.SailNumber));
        Assert.True(heatB[0].MovedUp);
        Assert.Null(heatB[0].Points);
        Assert.False(heatB[1].MovedUp);
        Assert.Equal(2m, heatB[1].Points);
    }

    // A boat with no result in any heat shows as scored: DNC in the lowest heat, with its points.
    [Fact]
    public async Task GetDetailsAsync_BoatWithNoResult_DncInTheLowestHeat()
    {
        var a = new Competitor { Id = Guid.NewGuid(), SailNumber = "101", Name = "Ann" };
        var b = new Competitor { Id = Guid.NewGuid(), SailNumber = "202", Name = "Bo" };
        var c = new Competitor { Id = Guid.NewGuid(), SailNumber = "303", Name = "Cy" };
        _competitorService.Setup(s => s.GetCompetitorsAsync(_clubId, null, true))
            .ReturnsAsync(new List<Competitor> { a, b, c });
        var raceSet = RaceSet(2, HeatWith("A", 1, (a.Id, 1, null)), HeatWith("B", 2, (b.Id, 1, null)));
        _raceSetService.Setup(s => s.GetRaceSetAsync(raceSet.Id)).ReturnsAsync(raceSet);
        var missing = Scored(c.Id, raceSet.Id, null, 4m);
        missing.Scores.First().Code = "DNC";
        _seriesService.Setup(s => s.GetSeriesDetailsAsync(ClubInitials, "2026", "nationals")).ReturnsAsync(new Series
        {
            FlatResults = new SailScores.Core.FlatModel.FlatResults
            {
                CalculatedScores = new[] { Scored(a.Id, raceSet.Id, "A", 1m), Scored(b.Id, raceSet.Id, "B", 3m), missing }
            }
        });

        var model = await _service.GetDetailsAsync(ClubInitials, raceSet.Id);

        Assert.Equal(new[] { "101" }, model.Heats[0].Results.Select(r => r.SailNumber));
        var heatB = model.Heats[1].Results;
        Assert.Equal(new[] { "202", "303" }, heatB.Select(r => r.SailNumber));
        Assert.Equal("DNC", heatB[1].Code);
        Assert.True(heatB[1].NotRecorded);
        Assert.Equal(4m, heatB[1].Points);
    }

    // Before any heat has results, no boat is shown as DNC.
    [Fact]
    public async Task GetDetailsAsync_NoResultsYet_NoDncBoats()
    {
        var c = new Competitor { Id = Guid.NewGuid(), SailNumber = "303", Name = "Cy" };
        _competitorService.Setup(s => s.GetCompetitorsAsync(_clubId, null, true))
            .ReturnsAsync(new List<Competitor> { c });
        var raceSet = RaceSet(2, HeatWith("A", 1), HeatWith("B", 2));
        _raceSetService.Setup(s => s.GetRaceSetAsync(raceSet.Id)).ReturnsAsync(raceSet);
        _seriesService.Setup(s => s.GetSeriesDetailsAsync(ClubInitials, "2026", "nationals")).ReturnsAsync(new Series
        {
            FlatResults = new SailScores.Core.FlatModel.FlatResults
            {
                CalculatedScores = new[] { Scored(c.Id, raceSet.Id, null, 4m) }
            }
        });

        var model = await _service.GetDetailsAsync(ClubInitials, raceSet.Id);

        Assert.All(model.Heats, h => Assert.Empty(h.Results));
    }

    [Fact]
    public async Task GetDetailsAsync_AnotherClubsRaceSet_Null()
    {
        var raceSet = RaceSet(1);
        raceSet.ClubId = Guid.NewGuid();
        _raceSetService.Setup(s => s.GetRaceSetAsync(raceSet.Id)).ReturnsAsync(raceSet);

        Assert.Null(await _service.GetDetailsAsync(ClubInitials, raceSet.Id));
    }

    private static SailScores.Core.FlatModel.FlatSeriesScore Scored(Guid competitorId, Guid raceSetId,
        string startName, decimal points) => new()
    {
        CompetitorId = competitorId,
        Scores = new List<SailScores.Core.FlatModel.FlatCalculatedScore>
        {
            new() { RaceId = raceSetId, StartName = startName, ScoreValue = points }
        }
    };
    [Fact]
    public async Task GetIndexAsync_LaterRaceSeeded_NoteToCheckItsHeatScoring()
    {
        var race1 = RaceSet(1, HeatWith("A", 1), HeatWith("B", 2));
        race1.Settings.HeatScoring = HeatScoring.Separately;
        var race2 = RaceSet(2, HeatWith("A", 1), HeatWith("B", 2));
        race2.Settings.HeatScoring = HeatScoring.Separately;
        _raceSetService.Setup(s => s.GetRaceSetsAsync(_series.Id)).ReturnsAsync(new List<RaceSet> { race1, race2 });

        var model = await _service.GetIndexAsync(ClubInitials, _series.Id);

        Assert.Empty(model.RaceSets[0].Checks);
        var check = Assert.Single(model.RaceSets[1].Checks);
        Assert.False(check.IsProblem);
        Assert.StartsWith("This race's heats are scored separately", check.Message);
    }

    private Regatta HeatsRegatta(ScoringCalculatorType regattaType, params Fleet[] fleets)
    {
        var systemId = Guid.NewGuid();
        _scoringService.Setup(s => s.GetScoringSystemAsync(systemId))
            .ReturnsAsync(new ScoringSystem { Id = systemId, Name = regattaType.ToString(), CalculatorType = regattaType });
        return new Regatta
        {
            Id = Guid.NewGuid(), ClubId = _clubId, Name = "Nationals", UrlName = "nationals",
            Season = new Season { UrlName = "2026" }, ScoringSystemId = systemId,
            Fleets = fleets.ToList(), Series = new List<Series>()
        };
    }

    [Fact]
    public async Task GetRegattaFleetHeatsAsync_FleetWithoutSeries_UsesRegattaSystem()
    {
        var fleet = new Fleet { Id = Guid.NewGuid(), ShortName = "Laser" };
        var regatta = HeatsRegatta(ScoringCalculatorType.Hms2022, fleet);

        var result = await _service.GetRegattaFleetHeatsAsync(ClubInitials, regatta);

        var heats = result[fleet.Id];
        Assert.Null(heats.SeriesId);
        Assert.Equal(regatta.Id, heats.RegattaId);
        Assert.True(heats.CanDivide);
        Assert.Equal(1, heats.DivideNumber);
        Assert.Equal("Race", heats.RaceSetLabel);
        Assert.Null(heats.FleetBoard);
    }

    [Fact]
    public async Task GetRegattaFleetHeatsAsync_RegattaWithoutHeats_Empty()
    {
        var regatta = HeatsRegatta(ScoringCalculatorType.AppendixA, new Fleet { Id = Guid.NewGuid() });

        Assert.Empty(await _service.GetRegattaFleetHeatsAsync(ClubInitials, regatta));
    }

    [Fact]
    public async Task GetRegattaFleetHeatsAsync_SeveralHeatsFleets_EachWithItsOwnSeriesAndNextRace()
    {
        var withSeries = new Fleet { Id = Guid.NewGuid(), ShortName = "Laser" };
        var notYet = new Fleet { Id = Guid.NewGuid(), ShortName = "Radial" };
        var regatta = HeatsRegatta(ScoringCalculatorType.Hms2022, withSeries, notYet);
        _series.FleetId = withSeries.Id;
        regatta.Series.Add(_series);
        _raceSetService.Setup(s => s.GetRaceSetsAsync(_series.Id))
            .ReturnsAsync(new List<RaceSet> { RaceSet(1, Heat("A", 1, 3), Heat("B", 2, 3)) });

        var result = await _service.GetRegattaFleetHeatsAsync(ClubInitials, regatta);

        Assert.Equal(2, result.Count);
        Assert.Equal(_series.Id, result[withSeries.Id].SeriesId);
        Assert.Equal(2, result[withSeries.Id].DivideNumber);
        Assert.False(result[withSeries.Id].DivideReplaces);
        Assert.NotNull(result[withSeries.Id].FleetBoard);
        Assert.Null(result[notYet.Id].SeriesId);
        Assert.Equal(1, result[notYet.Id].DivideNumber);
    }

    [Fact]
    public async Task GetRegattaFleetHeatsAsync_LastRaceDividedWithoutResults_DivideReplacesIt()
    {
        var fleet = new Fleet { Id = Guid.NewGuid(), ShortName = "Laser" };
        var regatta = HeatsRegatta(ScoringCalculatorType.Hms2022, fleet);
        _series.FleetId = fleet.Id;
        regatta.Series.Add(_series);
        _raceSetService.Setup(s => s.GetRaceSetsAsync(_series.Id)).ReturnsAsync(new List<RaceSet>
        {
            RaceSet(1, Heat("A", 1, 3), Heat("B", 2, 3)),
            RaceSet(2, Heat("A", 1, 0), Heat("B", 2, 0))
        });

        var heats = (await _service.GetRegattaFleetHeatsAsync(ClubInitials, regatta))[fleet.Id];

        Assert.Equal(2, heats.DivideNumber);
        Assert.True(heats.DivideReplaces);
    }

    [Fact]
    public async Task TakesSingleStartRacesAsync_EveryFleetInHeats_False()
    {
        var regatta = HeatsRegatta(ScoringCalculatorType.Hms2022,
            new Fleet { Id = Guid.NewGuid() }, new Fleet { Id = Guid.NewGuid() });
        var heats = await _service.GetRegattaFleetHeatsAsync(ClubInitials, regatta);

        Assert.False(await _service.TakesSingleStartRacesAsync(regatta, heats));
    }

    // One fleet's series scores by Appendix A: New Race is for that fleet.
    [Fact]
    public async Task TakesSingleStartRacesAsync_AFleetScoresRaces_True()
    {
        var hms = new Fleet { Id = Guid.NewGuid() };
        var appendixA = new Fleet { Id = Guid.NewGuid() };
        var regatta = HeatsRegatta(ScoringCalculatorType.Hms2022, hms, appendixA);
        _series.FleetId = appendixA.Id;
        regatta.Series.Add(_series);
        UseSystem(ScoringCalculatorType.AppendixA);
        var heats = await _service.GetRegattaFleetHeatsAsync(ClubInitials, regatta);

        Assert.True(heats.ContainsKey(hms.Id));
        Assert.True(await _service.TakesSingleStartRacesAsync(regatta, heats));
    }

    [Theory]
    [InlineData(ScoringCalculatorType.Hms2022, false)]
    [InlineData(ScoringCalculatorType.AppendixA, true)]
    public async Task TakesSingleStartRacesAsync_NoFleetsYet_ByTheRegattasSystem(
        ScoringCalculatorType type, bool expected)
    {
        var regatta = HeatsRegatta(type);

        Assert.Equal(expected, await _service.TakesSingleStartRacesAsync(regatta,
            await _service.GetRegattaFleetHeatsAsync(ClubInitials, regatta)));
    }

    [Fact]
    public async Task TakesSingleStartRacesAsync_RegattaWithoutHeats_True()
    {
        var regatta = HeatsRegatta(ScoringCalculatorType.AppendixA, new Fleet { Id = Guid.NewGuid() });

        Assert.True(await _service.TakesSingleStartRacesAsync(regatta,
            await _service.GetRegattaFleetHeatsAsync(ClubInitials, regatta)));
    }

    [Fact]
    public async Task EnsureRegattaFleetSeriesAsync_FleetWithoutSeries_CreatesIt()
    {
        var fleet = new Fleet { Id = Guid.NewGuid() };
        var regatta = HeatsRegatta(ScoringCalculatorType.Hms2022, fleet);
        var newSeriesId = Guid.NewGuid();
        _regattaService.Setup(r => r.GetRegattaAsync(regatta.Id)).ReturnsAsync(regatta);
        _regattaService.Setup(r => r.EnsureFleetSeriesAsync(regatta.Id, fleet.Id, "scorer"))
            .ReturnsAsync(newSeriesId);

        Assert.Equal(newSeriesId,
            await _service.EnsureRegattaFleetSeriesAsync(ClubInitials, regatta.Id, fleet.Id, "scorer"));
    }

    [Fact]
    public async Task EnsureRegattaFleetSeriesAsync_AnotherClubsRegatta_Throws()
    {
        var fleet = new Fleet { Id = Guid.NewGuid() };
        var regatta = HeatsRegatta(ScoringCalculatorType.Hms2022, fleet);
        regatta.ClubId = Guid.NewGuid();
        _regattaService.Setup(r => r.GetRegattaAsync(regatta.Id)).ReturnsAsync(regatta);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            _service.EnsureRegattaFleetSeriesAsync(ClubInitials, regatta.Id, fleet.Id, "scorer"));
        _regattaService.Verify(r => r.EnsureFleetSeriesAsync(It.IsAny<Guid>(), It.IsAny<Guid>(),
            It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task EnsureRegattaFleetSeriesAsync_RegattaWithoutHeats_Throws()
    {
        var fleet = new Fleet { Id = Guid.NewGuid() };
        var regatta = HeatsRegatta(ScoringCalculatorType.AppendixA, fleet);
        _regattaService.Setup(r => r.GetRegattaAsync(regatta.Id)).ReturnsAsync(regatta);

        await Assert.ThrowsAsync<SailScores.Core.Services.RaceSetRuleException>(() =>
            _service.EnsureRegattaFleetSeriesAsync(ClubInitials, regatta.Id, fleet.Id, "scorer"));
    }

    [Theory]
    [InlineData(ScoringCalculatorType.AppendixA, true, true)]
    [InlineData(ScoringCalculatorType.Hms2022, true, false)]
    [InlineData(ScoringCalculatorType.AppendixA, false, false)]
    public async Task GetSeriesHeatsAsRacesWarningAsync_ByNewSystemAndRaceSets(
        ScoringCalculatorType newType, bool hasRaceSets, bool warns)
    {
        var newSystemId = AddSystem(newType);
        if (hasRaceSets)
        {
            WithRaceSets(_series);
        }

        var warning = await _service.GetSeriesHeatsAsRacesWarningAsync(_series, newSystemId);

        if (warns)
        {
            Assert.StartsWith("Nationals has heats. New system scores each heat as a separate race", warning);
        }
        else
        {
            Assert.Null(warning);
        }
    }

    private Guid AddSystem(ScoringCalculatorType type)
    {
        var id = Guid.NewGuid();
        _scoringService.Setup(s => s.GetScoringSystemAsync(id))
            .ReturnsAsync(new ScoringSystem { Id = id, Name = "New system", CalculatorType = type });
        return id;
    }

    private void WithRaceSets(Series series) =>
        _raceSetService.Setup(s => s.GetRaceSetsAsync(series.Id))
            .ReturnsAsync(new List<RaceSet> { RaceSet(1, Heat("A", 1, 3)) });

    // "Use default" on a series outside a regatta: the season's or club's default scores it.
    [Theory]
    [InlineData(ScoringCalculatorType.AppendixA, true)]
    [InlineData(ScoringCalculatorType.Hms2022, false)]
    public async Task GetSeriesHeatsAsRacesWarningAsync_UseDefault_ByTheDefaultSystem(
        ScoringCalculatorType defaultType, bool warns)
    {
        WithRaceSets(_series);
        var defaultId = AddSystem(defaultType);
        _scoringService.Setup(s => s.GetDefaultScoringSystemIdAsync(_clubId, It.IsAny<Guid?>())).ReturnsAsync(defaultId);

        var warning = await _service.GetSeriesHeatsAsRacesWarningAsync(_series, null);

        Assert.Equal(warns, warning != null);
    }

    // "Use default" on a regatta fleet's series: the regatta's system scores it.
    [Fact]
    public async Task GetSeriesHeatsAsRacesWarningAsync_UseDefaultInARegatta_ByTheRegattasSystem()
    {
        WithRaceSets(_series);
        var regatta = HeatsRegatta(ScoringCalculatorType.AppendixA);
        _regattaService.Setup(r => r.GetRegattaForSeriesAsync(_series.Id)).ReturnsAsync(regatta);

        var warning = await _service.GetSeriesHeatsAsRacesWarningAsync(_series, null);

        Assert.StartsWith("Nationals has heats.", warning);
    }

    // A fleet scored by its own (HMS) system keeps it when the regatta's system changes.
    [Fact]
    public async Task GetRegattaHeatsAsRacesWarningAsync_FleetWithItsOwnSystem_LeftOut()
    {
        var regatta = HeatsRegatta(ScoringCalculatorType.AppendixA);
        _series.ScoringSystemId = Guid.NewGuid();
        regatta.Series.Add(_series);
        WithRaceSets(_series);

        var warning = await _service.GetRegattaHeatsAsRacesWarningAsync(regatta, AddSystem(ScoringCalculatorType.AppendixA), null);

        Assert.Null(warning);
    }

    // A series following the regatta: "Use default" on the regatta is the season's or club's.
    [Theory]
    [InlineData(ScoringCalculatorType.AppendixA, true)]
    [InlineData(ScoringCalculatorType.Hms2022, false)]
    public async Task GetRegattaHeatsAsRacesWarningAsync_UseDefault_ByTheDefaultSystem(
        ScoringCalculatorType defaultType, bool warns)
    {
        var regatta = HeatsRegatta(ScoringCalculatorType.Hms2022);
        regatta.Series.Add(_series);
        WithRaceSets(_series);
        var seasonId = Guid.NewGuid();
        var defaultId = AddSystem(defaultType);
        _scoringService.Setup(s => s.GetDefaultScoringSystemIdAsync(_clubId, seasonId)).ReturnsAsync(defaultId);

        var warning = await _service.GetRegattaHeatsAsRacesWarningAsync(regatta, null, seasonId);

        Assert.Equal(warns, warning != null);
    }

    // A regatta on "Use default" whose default scores heats: its fleets get the heats buttons.
    [Fact]
    public async Task GetRegattaFleetHeatsAsync_RegattaUsesTheDefault_DefaultScoresHeats()
    {
        var fleet = new Fleet { Id = Guid.NewGuid() };
        var regatta = HeatsRegatta(ScoringCalculatorType.AppendixA, fleet);
        regatta.ScoringSystemId = null;
        var defaultId = Guid.NewGuid();
        _scoringService.Setup(s => s.GetScoringSystemAsync(defaultId))
            .ReturnsAsync(new ScoringSystem { Id = defaultId, CalculatorType = ScoringCalculatorType.Hms2022 });
        _scoringService.Setup(s => s.GetDefaultScoringSystemIdAsync(_clubId, It.IsAny<Guid?>())).ReturnsAsync(defaultId);

        var result = await _service.GetRegattaFleetHeatsAsync(ClubInitials, regatta);

        Assert.True(result.ContainsKey(fleet.Id));
    }

    [Fact]
    public async Task GetIndexAsync_RegattaSeries_ResultsLinkToTheFleetOnTheRegattaPage()
    {
        var fleet = new Fleet { Id = Guid.NewGuid(), ShortName = "Laser Radial" };
        _series.FleetId = fleet.Id;
        _clubService.Setup(c => c.GetAllFleets(_clubId)).ReturnsAsync(new List<Fleet> { fleet });
        _regattaService.Setup(r => r.GetRegattaForSeriesAsync(_series.Id))
            .ReturnsAsync(new Regatta { Name = "Nationals", UrlName = "nationals", Season = new Season { UrlName = "2026" } });

        var model = await _service.GetIndexAsync(ClubInitials, _series.Id);

        Assert.Equal("/LHYC/Regatta/2026/nationals#laser-radial", model.SeriesPath);
        Assert.Equal("Nationals", model.RegattaName);
    }

    [Fact]
    public async Task GetIndexAsync_ClubSeries_NoRegattaName()
    {
        var model = await _service.GetIndexAsync(ClubInitials, _series.Id);

        Assert.Null(model.RegattaName);
    }

    // Older regatta series have no type, so an untyped series looks for its regatta.
    [Theory]
    [InlineData(SeriesType.Regatta)]
    [InlineData(SeriesType.Unknown)]
    public async Task GetRegattaLinkAsync_SeriesInARegatta_LinksToTheRegattaPage(SeriesType type)
    {
        _series.Type = type;
        _regattaService.Setup(r => r.GetRegattaForSeriesAsync(_series.Id)).ReturnsAsync(new Regatta
        {
            ClubId = _clubId, Name = "Nationals", UrlName = "nationals", Season = new Season { UrlName = "2026" }
        });

        var link = await _service.GetRegattaLinkAsync(ClubInitials, _series);

        Assert.Equal(new RegattaLinkViewModel("Nationals", "/LHYC/Regatta/2026/nationals"), link);
    }

    [Fact]
    public async Task GetRegattaLinkAsync_ClubSeries_NoLinkWithoutLookingUp()
    {
        _series.Type = SeriesType.Standard;

        var link = await _service.GetRegattaLinkAsync(ClubInitials, _series);

        Assert.Null(link);
        _regattaService.Verify(r => r.GetRegattaForSeriesAsync(It.IsAny<Guid>()), Times.Never);
    }

    [Fact]
    public async Task GetRegattaLinkAsync_AnotherClubsRegatta_NoLink()
    {
        _series.Type = SeriesType.Regatta;
        _regattaService.Setup(r => r.GetRegattaForSeriesAsync(_series.Id))
            .ReturnsAsync(new Regatta { ClubId = Guid.NewGuid(), Name = "Nationals" });

        Assert.Null(await _service.GetRegattaLinkAsync(ClubInitials, _series));
    }
}
