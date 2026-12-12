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

// The Races and heats page and heat entry for an SHRS series (docs/ScoringSystems/Shrs2026.md).
public class RaceSetPageServiceShrsTests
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
    private readonly ScoringSystemSettings _settings = new();
    private readonly List<Competitor> _competitors = [];
    private readonly RaceSetPageService _service;

    public RaceSetPageServiceShrsTests()
    {
        _series = new Series
        {
            Id = Guid.NewGuid(), ClubId = _clubId, Name = "Nationals", UrlName = "nationals",
            Season = new Season { UrlName = "2026" }, Type = SeriesType.Regatta
        };
        _clubService.Setup(c => c.GetClubId(ClubInitials)).ReturnsAsync(_clubId);
        _clubService.Setup(c => c.GetAllFleets(_clubId)).ReturnsAsync(new List<Fleet>());
        _seriesService.Setup(s => s.GetOneSeriesAsync(_series.Id)).ReturnsAsync(_series);
        _scoringService.Setup(s => s.GetScoringSystemFromCacheAsync(It.IsAny<Series>()))
            .ReturnsAsync(new ScoringSystem { CalculatorType = ScoringCalculatorType.Shrs2026, EffectiveSettings = _settings });
        _competitorService.Setup(c => c.GetCompetitorsAsync(_clubId, null, true)).ReturnsAsync(_competitors);
        Use();
        _service = new RaceSetPageService(
            _clubService.Object, _seriesService.Object, _raceSetService.Object, _scoringService.Object,
            _competitorService.Object, _regattaService.Object);
    }

    private void Use(params RaceSet[] raceSets)
    {
        _raceSetService.Setup(s => s.GetRaceSetsAsync(_series.Id)).ReturnsAsync(raceSets.ToList());
        foreach (var raceSet in raceSets)
        {
            _raceSetService.Setup(s => s.GetRaceSetAsync(raceSet.Id)).ReturnsAsync(raceSet);
        }
    }

    private Guid Boat(string sailNumber)
    {
        var competitor = _competitors.SingleOrDefault(c => c.SailNumber == sailNumber);
        if (competitor == null)
        {
            competitor = new Competitor { Id = Guid.NewGuid(), SailNumber = sailNumber, ClubId = _clubId };
            _competitors.Add(competitor);
        }
        return competitor.Id;
    }

    // heats: "11 12 13" sail numbers in finishing order, or "" for no results yet.
    private RaceSet RaceSet(int number, RaceSetStage stage, params (string Name, string Results)[] heats) => new()
    {
        Id = Guid.NewGuid(), ClubId = _clubId, SeriesId = _series.Id, Number = number,
        Settings = new RaceSetSettings { HeatScoring = HeatScoring.Separately, Stage = stage },
        Races = heats.Select((h, i) => new Race
        {
            Id = Guid.NewGuid(),
            StartName = h.Name,
            StartRank = stage == RaceSetStage.Final ? ShrsFinals.FleetNames.ToList().IndexOf(h.Name) + 1 : i + 1,
            Name = $"Heat {h.Name}",
            State = h.Results == "" ? RaceState.Scheduled : RaceState.Raced,
            Scores = h.Results.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Select((sail, place) => new Score { CompetitorId = Boat(sail), Place = place + 1 })
                .ToList()
        }).ToList()
    };

    private RaceSet Qualifying(int number, params string[] heats) =>
        RaceSet(number, RaceSetStage.Qualifying, heats.Select((h, i) => ((i + 1).ToString(), h)).ToArray());

    private RaceSet Final(int number, params (string Fleet, string Results)[] fleets) =>
        RaceSet(number, RaceSetStage.Final, fleets);

    [Fact]
    public async Task GetFleetBoardAsync_HeatScored_NextRaceFillsInFromIt()
    {
        Use(Qualifying(1, "11 12 13", ""));

        var board = await _service.GetFleetBoardAsync(ClubInitials, _series.Id);

        Assert.True(board.IsShrs);
        Assert.Equal("Race 1", board.Title);
        // Heats sail from heat 1: heat 2 is sailing.
        Assert.Equal(new[] { "Heat 1", "Heat 2" }, board.Heats.Select(h => h.Title));
        Assert.Equal(FleetBoardHeatStatus.Sailing, board.Heats[1].Status);
        Assert.True(board.NextRaceAfterSailing);
        Assert.Equal("Race 2", board.NextRaceTitle);
        // Heat 1 of 2: odd positions stay, even go to heat 2.
        Assert.Equal(new[] { "11", "13" }, board.NextHeats[0].Boats.Select(b => b.SailNumber));
        Assert.Equal(new[] { "12" }, board.NextHeats[1].Boats.Select(b => b.SailNumber));
        Assert.Equal("2nd, heat 1", board.NextHeats[1].Boats[0].From);
        Assert.Equal(new[] { "Heat 2" }, board.NextHeatsWaitingFor);
    }

    [Fact]
    public async Task GetFleetBoardAsync_LastPlannedQualifyingRace_NoNextRace()
    {
        _settings.QualifyingRaces = 1;
        Use(Qualifying(1, "11 12", ""));

        var board = await _service.GetFleetBoardAsync(ClubInitials, _series.Id);

        Assert.Null(board.NextRaceTitle);
        Assert.Empty(board.NextHeats);
    }

    [Fact]
    public async Task GetFleetBoardAsync_Finals_LowestFleetFirstWithRacesSailed()
    {
        Use(Qualifying(1, "11 12", "21 22"), Qualifying(2, "", ""),
            Final(3, ("Gold", "11 21"), ("Silver", "12 22")),
            Final(4, ("Gold", ""), ("Silver", "22 12")));

        var board = await _service.GetFleetBoardAsync(ClubInitials, _series.Id);

        Assert.True(board.IsFinal);
        Assert.Equal("Final 2", board.Title);
        Assert.Equal("Final 1", board.PreviousTitle);
        Assert.Equal(new[] { "Silver", "Gold" }, board.Heats.Select(h => h.Title));
        Assert.Equal(new int?[] { 2, 2 }, board.Heats.Select(h => h.RacesSailed));
        Assert.Equal(FleetBoardHeatStatus.Sailing, board.Heats[1].Status);
        Assert.False(board.NextRaceAfterSailing);
        // Gold isn't scheduled: its boats from Final 1.
        Assert.Equal(new[] { "11", "21" }, board.Heats[1].Boats.Select(b => b.SailNumber));
        Assert.Empty(board.NextHeats);
    }

    [Fact]
    public async Task GetIndexAsync_QualifyingUnderWay_StagesTitlesAndHeat1Next()
    {
        Use(Qualifying(1, "11 12", "21 22"), Qualifying(2, "", "21 12"));

        var model = await _service.GetIndexAsync(ClubInitials, _series.Id);

        Assert.True(model.IsShrs);
        Assert.Equal(new[] { "Race 1", "Race 2" }, model.RaceSets.Select(rs => rs.Title));
        Assert.All(model.RaceSets, rs => Assert.False(rs.IsFinal));
        Assert.Equal(3, model.NextQualifyingNumber);
        Assert.Equal(2, model.DefaultStartCount);
        Assert.Equal("Race 2", model.NextHeatRaceSetTitle);
        Assert.Equal("1", model.NextHeat.StartName);
        // The first finals race: every fleet name, a fleet for each heat ticked; the Add box opens on Qualifying.
        Assert.Equal(1, model.NextFinalNumber);
        Assert.Equal(new[] { ("Gold", true), ("Silver", true), ("Bronze", false), ("Copper", false), ("Alloy", false) }, model.FinalsFleets.Select(f => (f.Name, f.Selected)));
        Assert.False(model.AddFinalFirst);
    }

    [Fact]
    public async Task GetIndexAsync_FinalsUnderWay_FleetsThatSailedFewestTicked()
    {
        Use(Qualifying(1, "11 12", "21 22"),
            Final(2, ("Gold", "11 21"), ("Silver", "12 22")),
            Final(3, ("Gold", "21 11")));

        var model = await _service.GetIndexAsync(ClubInitials, _series.Id);

        Assert.Equal(new[] { "Race 1", "Final 1", "Final 2" }, model.RaceSets.Select(rs => rs.Title));
        Assert.Equal(new[] { false, true, true }, model.RaceSets.Select(rs => rs.IsFinal));
        Assert.Equal(3, model.NextFinalNumber);
        Assert.Equal(new[] { ("Gold", 2, false), ("Silver", 1, true) },
            model.FinalsFleets.Select(f => (f.Name, f.RacesSailed, f.Selected)));
        Assert.Null(model.NextHeat);
    }

    [Fact]
    public async Task GetIndexAsync_FinalsHaveResults_UnsailedQualifyingRaceIsntNext()
    {
        Use(Qualifying(1, "11 12", "21 22"), Qualifying(2, "", ""),
            Final(3, ("Gold", "11 21"), ("Silver", "12 22")),
            Final(4, ("Gold", "")));

        var model = await _service.GetIndexAsync(ClubInitials, _series.Id);

        Assert.Equal("Final 2", model.NextHeatRaceSetTitle);
        Assert.Equal("Gold", model.NextHeat.StartName);
        Assert.Contains(model.RaceSets[1].Checks, c => c.Message.Contains("doesn't count"));
    }

    [Fact]
    public async Task GetIndexAsync_BoatChangesFleet_VerifyNamesIt()
    {
        Use(Qualifying(1, "11 12", "21 22"),
            Final(2, ("Gold", "11 21"), ("Silver", "12 22")),
            Final(3, ("Gold", "11 12"), ("Silver", "21 22")));

        var model = await _service.GetIndexAsync(ClubInitials, _series.Id);

        Assert.Contains(model.RaceSets[2].Checks, c => c.IsProblem && c.Message.Contains("12 sailed in Silver in Final 1"));
    }

    [Fact]
    public async Task CreateAsync_Shrs_HeatsNumberedAndQualifyingStage()
    {
        var fleetId = Guid.NewGuid();

        await _service.CreateAsync(ClubInitials, _series.Id, 3, fleetId, new DateTime(2026, 6, 6, 14, 0, 0), "pat");

        _raceSetService.Verify(s => s.CreateWithStartsAsync(_series.Id,
            It.Is<IReadOnlyList<RaceSetStart>>(starts => String.Join(",", starts.Select(x => $"{x.Name}{x.Rank}")) == "11,22,33"),
            fleetId, new DateTime(2026, 6, 6),
            It.Is<RaceSetSettings>(rs => rs.Stage == RaceSetStage.Qualifying && rs.HeatScoring == HeatScoring.Separately),
            "Race", "Heat", "pat"));
        _seriesService.Verify(s => s.UpdateSeriesResults(_series.Id, "pat", true));
    }

    [Fact]
    public async Task CreateAsync_LetteredHeats_Letters()
    {
        _settings.LetteredHeats = true;

        await _service.CreateAsync(ClubInitials, _series.Id, 2, Guid.NewGuid(), DateTime.Today, "pat");

        _raceSetService.Verify(s => s.CreateWithStartsAsync(_series.Id,
            It.Is<IReadOnlyList<RaceSetStart>>(starts => String.Join(",", starts.Select(x => x.Name)) == "A,B"),
            It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<RaceSetSettings>(), "Race", "Heat", "pat"));
    }

    [Fact]
    public async Task CreateFinalAsync_FirstFinal_FleetsRankedByTheirSHRSNames()
    {
        Use(Qualifying(1, "11 12", "21 22"));

        await _service.CreateFinalAsync(ClubInitials, _series.Id, ["Silver", "gold"], Guid.NewGuid(), DateTime.Today, "pat");

        _raceSetService.Verify(s => s.CreateWithStartsAsync(_series.Id,
            It.Is<IReadOnlyList<RaceSetStart>>(starts =>
                String.Join(",", starts.OrderBy(x => x.Rank).Select(x => $"{x.Name}{x.Rank}")) == "Gold1,Silver2"),
            It.IsAny<Guid>(), It.IsAny<DateTime>(),
            It.Is<RaceSetSettings>(rs => rs.IsFinal && rs.HeatScoring == HeatScoring.Separately),
            "Race", "Heat", "pat"));
    }

    [Fact]
    public async Task CreateFinalAsync_LaterFinal_OnlyTheFinalsFleets()
    {
        Use(Qualifying(1, "11 12", "21 22"), Final(2, ("Gold", "11 21"), ("Silver", "12 22")));

        await Assert.ThrowsAsync<RaceSetRuleException>(() =>
            _service.CreateFinalAsync(ClubInitials, _series.Id, ["Bronze"], Guid.NewGuid(), DateTime.Today, "pat"));
        await Assert.ThrowsAsync<RaceSetRuleException>(() =>
            _service.CreateFinalAsync(ClubInitials, _series.Id, [], Guid.NewGuid(), DateTime.Today, "pat"));
    }

    [Fact]
    public async Task CreateFinalAsync_LaterFinal_EachFleetScheduledWithItsBoats()
    {
        Use(Qualifying(1, "11 12", "21 22"), Final(2, ("Gold", "11 21"), ("Silver", "12 22")));
        var created = Final(3, ("Silver", ""));
        _raceSetService.Setup(s => s.CreateWithStartsAsync(_series.Id, It.IsAny<IReadOnlyList<RaceSetStart>>(),
                It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<RaceSetSettings>(), "Race", "Heat", "pat"))
            .ReturnsAsync(created.Id);
        _raceSetService.Setup(s => s.GetRaceSetAsync(created.Id)).ReturnsAsync(created);

        await _service.CreateFinalAsync(ClubInitials, _series.Id, ["Silver"], Guid.NewGuid(), DateTime.Today, "pat");

        _raceSetService.Verify(s => s.SetEntriesAsync(created.Id, It.Is<IEnumerable<RaceEntry>>(entries =>
            entries.All(e => e.RaceId == created.Races[0].Id && e.Reason == RaceEntryReason.Divided)
            && entries.Select(e => e.CompetitorId).SequenceEqual(new[] { Boat("12"), Boat("22") }))));
    }

    [Fact]
    public async Task CreateFinalAsync_HmsSeries_Refused()
    {
        _scoringService.Setup(s => s.GetScoringSystemFromCacheAsync(It.IsAny<Series>()))
            .ReturnsAsync(new ScoringSystem { CalculatorType = ScoringCalculatorType.Hms2022, EffectiveSettings = new() });

        await Assert.ThrowsAsync<RaceSetRuleException>(() =>
            _service.CreateFinalAsync(ClubInitials, _series.Id, ["Gold"], Guid.NewGuid(), DateTime.Today, "pat"));
    }

    [Fact]
    public async Task GetHeatEntryAsync_ScoredQualifyingHeat_EachBoatsNextHeat()
    {
        var race1 = Qualifying(1, "11 12 13 14", "");
        Use(race1);

        var model = await _service.GetHeatEntryAsync(ClubInitials, race1.Id, race1.Races[0].Id);

        Assert.Equal("Race 1 · Heat 1", model.Title);
        Assert.Equal("Race 2", model.NextRaceTitle);
        Assert.Equal(new[] { ("11", "1"), ("12", "2"), ("13", "1"), ("14", "2") },
            model.NextHeats.Select(n => (n.SailNumber, n.NextHeat)));
        Assert.False(model.Promotes);
    }

    [Fact]
    public async Task GetHeatEntryAsync_LastPlannedQualifyingRace_NoNextHeats()
    {
        _settings.QualifyingRaces = 1;
        var race1 = Qualifying(1, "11 12", "21 22");
        Use(race1);

        var model = await _service.GetHeatEntryAsync(ClubInitials, race1.Id, race1.Races[0].Id);

        Assert.Empty(model.NextHeats);
    }

    [Fact]
    public async Task GetHeatEntryAsync_LaterQualifyingHeat_BoatsTheMovementTablePutsInIt()
    {
        var race1 = Qualifying(1, "11 12 13", "21 22 23");
        var race2 = Qualifying(2, "", "");
        Use(race1, race2);

        var model = await _service.GetHeatEntryAsync(ClubInitials, race2.Id, race2.Races[1].Id);

        // Heat 1's 2nd to heat 2; heat 2's 1st and 3rd stay in heat 2.
        Assert.Equal(new[] { Boat("12"), Boat("21"), Boat("23") }.OrderBy(g => g),
            model.ExpectedBoatIds.OrderBy(g => g));
        Assert.Equal("the movement table from Race 1", model.ExpectedFrom);
    }

    [Fact]
    public async Task GetHeatEntryAsync_FinalsFleet_TitleAndTheFleetsBoatsFromItsLastRace()
    {
        var final1 = Final(2, ("Gold", "11 21"), ("Silver", "12 22"));
        var final2 = Final(3, ("Gold", "21 11"));
        var final3 = Final(4, ("Silver", ""));
        Use(Qualifying(1, "11 12", "21 22"), final1, final2, final3);

        var model = await _service.GetHeatEntryAsync(ClubInitials, final3.Id, final3.Races[0].Id);

        Assert.Equal("Final 3 · Silver", model.Title);
        Assert.Equal(new[] { Boat("12"), Boat("22") }, model.ExpectedBoatIds);
        Assert.Equal("Silver in Final 1", model.ExpectedFrom);
        Assert.Empty(model.NextHeats);
    }

    [Fact]
    public async Task GetIndexAsync_RacesPlannedAhead_DividesTheNextToSailAndOffersTheOneAfter()
    {
        Use(Qualifying(1, "11 12", "21 22"), Qualifying(2, "", ""), Qualifying(3, "", ""));

        var model = await _service.GetIndexAsync(ClubInitials, _series.Id);

        Assert.True(model.CanDivide);
        Assert.Equal(2, model.DivideNumber);
        Assert.True(model.DivideReplaces);
        Assert.Equal(4, model.AheadNumber);
    }

    [Fact]
    public async Task GetIndexAsync_LastRaceHasResults_NothingToPlanAhead()
    {
        Use(Qualifying(1, "11 12", "21 22"));

        var model = await _service.GetIndexAsync(ClubInitials, _series.Id);

        Assert.Equal(2, model.DivideNumber);
        Assert.False(model.DivideReplaces);
        Assert.Null(model.AheadNumber);
    }

    [Fact]
    public async Task GetIndexAsync_AllQualifyingRacesPlanned_NothingToPlanAhead()
    {
        _settings.QualifyingRaces = 2;
        Use(Qualifying(1, "", ""), Qualifying(2, "", ""));

        var model = await _service.GetIndexAsync(ClubInitials, _series.Id);

        Assert.Equal(1, model.DivideNumber);
        Assert.Null(model.AheadNumber);
    }

    [Fact]
    public async Task GetFleetBoardAsync_NextRacePlanned_ShowsItsHeatsAsSet()
    {
        var race2 = Qualifying(2, "", "");
        Use(Qualifying(1, "11 12", ""), race2);
        _raceSetService.Setup(s => s.GetEntriesAsync(It.IsAny<IEnumerable<Guid>>()))
            .ReturnsAsync(new Dictionary<Guid, IList<RaceEntry>>
            {
                [race2.Races[0].Id] = [new RaceEntry { CompetitorId = Boat("21"), Order = 1 }, new RaceEntry { CompetitorId = Boat("12"), Order = 2 }],
                [race2.Races[1].Id] = [new RaceEntry { CompetitorId = Boat("11"), Order = 1 }, new RaceEntry { CompetitorId = Boat("22"), Order = 2 }]
            });

        var board = await _service.GetFleetBoardAsync(ClubInitials, _series.Id);

        Assert.True(board.NextRacePlanned);
        var race1 = (await _raceSetService.Object.GetRaceSetsAsync(_series.Id))[0];
        var entry = await _service.GetHeatEntryAsync(ClubInitials, race1.Id, race1.Races[0].Id);
        Assert.True(entry.NextRacePlanned);
        Assert.Equal(new[] { ("11", "2"), ("12", "1") }, entry.NextHeats.Select(n => (n.SailNumber, n.NextHeat)));
        Assert.Equal("Race 2", board.NextRaceTitle);
        Assert.Equal(new[] { "21", "12" }, board.NextHeats[0].Boats.Select(b => b.SailNumber));
        Assert.Equal(new[] { "11", "22" }, board.NextHeats[1].Boats.Select(b => b.SailNumber));
        Assert.Empty(board.NextHeatsWaitingFor);
    }
}
