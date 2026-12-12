using Moq;
using SailScores.Api.Enumerations;
using SailScores.Core.FlatModel;
using SailScores.Core.Model;
using SailScores.Core.Scoring.RaceSets;
using SailScores.Core.Services;
using SailScores.Database;
using SailScores.Test.Unit.Utilities;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Xunit;
using Db = SailScores.Database.Entities;

namespace SailScores.Test.Unit.Core.Services;

// SHRS heat division read from the database and the saved results (docs/ScoringSystems/Shrs2026.md).
public class ShrsDivisionServiceTests
{
    private readonly ISailScoresContext _context;
    private readonly RaceSetService _raceSetService;
    private readonly Mock<ISeriesService> _seriesService = new();
    private readonly Mock<ICompetitorService> _competitorService = new();
    private readonly Mock<IScoringService> _scoringService = new();
    private readonly ShrsDivisionService _service;
    private readonly Db.Series _series;
    private readonly Db.Fleet _fleet;
    private readonly ScoringSystem _system;
    private readonly Dictionary<string, Guid> _boats = new();
    private readonly Dictionary<Guid, List<FlatCalculatedScore>> _saved = new();

    public ShrsDivisionServiceTests()
    {
        _context = InMemoryContextBuilder.GetContext();
        _raceSetService = new RaceSetService(_context, MapperBuilder.GetSailScoresMapper());
        _series = _context.Series.Single(s => s.UrlName == "SeriesOne");
        _fleet = _context.Fleets.First(f => f.ClubId == _series.ClubId);
        _system = new ScoringSystem
        {
            CalculatorType = ScoringCalculatorType.Shrs2026,
            EffectiveDiscardPattern = "0,0,0,1,1,1,1,2",
            EffectiveSettings = new ScoringSystemSettings(),
            ScoreCodes = [new ScoreCode { Name = "DNE", Discardable = false }, new ScoreCode { Name = "DNC", Discardable = true }]
        };
        _seriesService.Setup(s => s.GetOneSeriesAsync(_series.Id))
            .ReturnsAsync(new Series { Id = _series.Id, ClubId = _series.ClubId, FleetId = _fleet.Id });
        _seriesService.Setup(s => s.GetHistoricalResults(It.IsAny<Series>()))
            .ReturnsAsync(() => new FlatResults
            {
                CalculatedScores = _saved.Select(kv => new FlatSeriesScore { CompetitorId = kv.Key, Scores = kv.Value }).ToList()
            });
        _scoringService.Setup(s => s.GetScoringSystemFromCacheAsync(It.IsAny<Series>())).ReturnsAsync(_system);
        _competitorService.Setup(s => s.GetCompetitorsAsync(_series.ClubId, It.IsAny<Guid?>(), It.IsAny<bool>()))
            .ReturnsAsync(() => _boats.Select(kv => new Competitor { Id = kv.Value, SailNumber = kv.Key, Name = kv.Key })
                .ToList());
        _service = new ShrsDivisionService(_raceSetService, _seriesService.Object, _competitorService.Object,
            _scoringService.Object);
    }

    private Guid Boat(string sailNumber)
    {
        if (!_boats.TryGetValue(sailNumber, out var id))
        {
            id = Guid.NewGuid();
            _boats[sailNumber] = id;
            _context.Competitors.Add(new Db.Competitor
            {
                Id = id, ClubId = _series.ClubId, SailNumber = sailNumber, Name = sailNumber, IsActive = true
            });
            _context.SaveChanges();
        }
        return id;
    }

    private string Name(Guid id) => _boats.Single(kv => kv.Value == id).Key;

    private string[] Names(IEnumerable<Guid> ids) => ids.Select(Name).ToArray();

    // A qualifying race with a heat for each results string ("11:1 12:2 13:DNF"; "" for none
    // yet), saved as the series' results would be: points the place, codes the largest heat + 1.
    private async Task<RaceSet> Race(params string[] heats)
    {
        var starts = heats.Select((_, i) => new RaceSetStart((i + 1).ToString(), i + 1)).ToList();
        var id = await _raceSetService.CreateWithStartsAsync(_series.Id, starts, _fleet.Id, DateTime.Today,
            new RaceSetSettings { HeatScoring = HeatScoring.Separately, Stage = RaceSetStage.Qualifying },
            "Race", "Heat", "tester");
        var raceSet = await _raceSetService.GetRaceSetAsync(id);
        var largest = heats.Max(h => h.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length);
        for (int i = 0; i < heats.Length; i++)
        {
            var heat = raceSet.Races.Single(r => r.StartRank == i + 1);
            foreach (var result in heats[i].Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var p = result.Split(':');
                var boat = Boat(p[0]);
                int? place = int.TryParse(p[1], out var n) ? n : null;
                var code = place == null ? p[1] : null;
                _context.Scores.Add(new Db.Score { Id = Guid.NewGuid(), RaceId = heat.Id, CompetitorId = boat, Place = place, Code = code });
                if (!_saved.TryGetValue(boat, out var list))
                {
                    list = [];
                    _saved[boat] = list;
                }
                list.Add(new FlatCalculatedScore
                {
                    RaceId = raceSet.Id, StartName = heat.StartName, Place = place, Code = code,
                    ScoreValue = place ?? largest + 1
                });
            }
            if (heats[i] != "")
            {
                _context.Races.Single(r => r.Id == heat.Id).State = RaceState.Raced;
            }
        }
        _context.SaveChanges();
        return await _raceSetService.GetRaceSetAsync(id);
    }

    [Fact]
    public async Task ProposeAsync_NoRaces_SeedsTheFleetAtTwentyAHeat()
    {
        foreach (var n in Enumerable.Range(1, 41))
        {
            Boat($"{n}");
        }

        var plan = await _service.ProposeAsync(_series.Id, new ShrsDivisionChoices { Seeded = [Boat("41")] });

        Assert.Equal(ShrsDivisionKind.Seeding, plan.Kind);
        Assert.Equal("Race 1", plan.TargetTitle);
        Assert.Equal(new[] { "1", "2", "3" }, plan.HeatNames);
        Assert.Equal(new[] { 13, 14, 14 }, plan.Heats.Select(h => h.Count));
        // The seeded boat first, then by sail number, dealt 1, 2, 3, 3, 2, 1, 1..: heat 1 gets
        // the 1st, 6th and 7th.
        Assert.Equal(new[] { "41", "5", "6" }, Names(plan.Heats[0].Take(3)));
        // One heat more than needed can be chosen.
        Assert.Equal(new[] { 1, 2, 3, 4 }, plan.HeatCountOptions);
    }

    [Fact]
    public async Task ProposeAsync_LetteredHeats_HeatsNamedByLetter()
    {
        _system.EffectiveSettings.LetteredHeats = true;
        Boat("1");
        Boat("2");

        var plan = await _service.ProposeAsync(_series.Id, new ShrsDivisionChoices { Heats = 2 });

        Assert.Equal(new[] { "A", "B" }, plan.HeatNames);
    }

    [Fact]
    public async Task ProposeAsync_AfterRace1_MovementTableWithEachBoatsResult()
    {
        await Race("11:1 12:2 13:DNF", "21:1 22:2 23:3");

        var plan = await _service.ProposeAsync(_series.Id, new ShrsDivisionChoices());

        Assert.Equal(ShrsDivisionKind.Movement, plan.Kind);
        Assert.Equal("Race 2", plan.TargetTitle);
        Assert.Equal("Race 1", plan.FromTitle);
        Assert.Equal(ShrsMovementMethod.Table, plan.Method);
        Assert.Equal(new[] { ShrsMovementMethod.Table, ShrsMovementMethod.OddEven }, plan.MethodOptions);
        // Heat 1: 1st stays, 2nd to 2, 3rd (DNF) to 1. Heat 2: 1st stays, 2nd to 1, 3rd to 2.
        Assert.Equal(new[] { "11", "13", "22" }, Names(plan.Heats[0]));
        Assert.Equal(new[] { "12", "21", "23" }, Names(plan.Heats[1]));
        Assert.Equal(new ShrsBefore("1", 3, "DNF"), plan.Before[Boat("13")]);
    }

    [Fact]
    public async Task ProposeAsync_OddEvenChosen_OddPlacesToHeat1()
    {
        await Race("11:1 12:2 13:3", "21:1 22:2 23:3");

        var plan = await _service.ProposeAsync(_series.Id, new ShrsDivisionChoices { Method = ShrsMovementMethod.OddEven });

        Assert.Equal(new[] { "11", "13", "21", "23" }, Names(plan.Heats[0]));
    }

    [Fact]
    public async Task ProposeAsync_HeatWithoutResults_Problem()
    {
        await Race("11:1 12:2", "");

        var plan = await _service.ProposeAsync(_series.Id, new ShrsDivisionChoices());

        Assert.Empty(plan.Heats);
        Assert.StartsWith("Race 1 has heats with no results yet", plan.Problem);
    }

    [Fact]
    public async Task ProposeAsync_BoatNotInTheRaceBefore_JoinsTheSmallestHeat()
    {
        await Race("11:1 12:2", "21:1 22:2 23:3");
        await Race("11:1 12:2", "21:1 22:2 23:3 24:4");
        // 24 sailed Race 2 only; Race 3 is divided from Race 2. 31 is in the event (an entry
        // in Race 1) but didn't sail Race 2.
        var race1 = (await _raceSetService.GetRaceSetsAsync(_series.Id)).First();
        await _raceSetService.SetEntriesAsync(race1.Id, [new RaceEntry { RaceId = race1.Races[0].Id, CompetitorId = Boat("31"), Order = 1 }]);

        var plan = await _service.ProposeAsync(_series.Id, new ShrsDivisionChoices());

        Assert.Equal(new[] { Boat("31") }, plan.NewBoats);
        // Race 2's movement gives heats of 3 and 3; the new boat joins the first of equals.
        Assert.Equal(new[] { 4, 3 }, plan.Heats.Select(h => h.Count));
        Assert.Equal(Boat("31"), plan.Heats[0][^1]);
    }

    [Fact]
    public async Task ProposeAsync_PlannedQualifyingRacesSailed_FinalsFromTheRanking()
    {
        _system.EffectiveSettings.QualifyingRaces = 2;
        await Race("11:1 12:2 13:3", "21:1 22:2 23:3");
        await Race("11:1 21:2 13:3", "12:1 22:2 23:3");

        var plan = await _service.ProposeAsync(_series.Id, new ShrsDivisionChoices());

        Assert.Equal(ShrsDivisionKind.Finals, plan.Kind);
        Assert.Equal("Final 1", plan.TargetTitle);
        Assert.Equal(new[] { "Gold", "Silver" }, plan.HeatNames);
        Assert.Equal(new[] { 1, 2, 3, 4, 5 }, plan.HeatCountOptions);
        Assert.Equal(new[] { "Race 1", "Race 2" }, plan.RankingRaces);
        Assert.Equal(0, plan.RankingDiscards);
        Assert.Equal(new[] { "11", "12", "21" }, Names(plan.Heats[0]));
        Assert.Equal(new[] { "22", "13", "23" }, Names(plan.Heats[1]));
    }

    // Two qualifying heats, three finals fleets when the scorer chooses them.
    [Fact]
    public async Task ProposeAsync_MoreFleetsThanHeatsChosen_ThreeFleetsFromTheRanking()
    {
        _system.EffectiveSettings.QualifyingRaces = 2;
        await Race("11:1 12:2 13:3", "21:1 22:2 23:3");
        await Race("11:1 21:2 13:3", "12:1 22:2 23:3");

        var plan = await _service.ProposeAsync(_series.Id, new ShrsDivisionChoices { Heats = 3 });

        Assert.Equal(new[] { "Gold", "Silver", "Bronze" }, plan.HeatNames);
        Assert.Equal(new[] { "11", "12" }, Names(plan.Heats[0]));
        Assert.Equal(new[] { "21", "22" }, Names(plan.Heats[1]));
        Assert.Equal(new[] { "13", "23" }, Names(plan.Heats[2]));
    }

    [Fact]
    public async Task ProposeAsync_FinalsChosenEarly_FinalsAndQualifyingNotChosen_Movement()
    {
        await Race("11:1 12:2", "21:1 22:2");

        var finals = await _service.ProposeAsync(_series.Id, new ShrsDivisionChoices { Finals = true, Heats = 1 });
        var movement = await _service.ProposeAsync(_series.Id, new ShrsDivisionChoices());

        Assert.Equal(ShrsDivisionKind.Finals, finals.Kind);
        Assert.Equal(4, Assert.Single(finals.Heats).Count);
        Assert.Equal(ShrsDivisionKind.Movement, movement.Kind);
        Assert.True(movement.CanDivideIntoFinals);
    }

    [Fact]
    public async Task ProposeAsync_SixRaces_TemporaryDiscardForTheDivision()
    {
        for (int i = 0; i < 6; i++)
        {
            await Race(i == 5 ? "11:3 12:1 13:2" : "11:1 12:2 13:3");
        }

        var plan = await _service.ProposeAsync(_series.Id, new ShrsDivisionChoices { Finals = true });

        // The pattern discards 1 at 6 races; 4.3 adds one for the division.
        Assert.Equal(2, plan.RankingDiscards);
        Assert.True(plan.TemporaryDiscard);
        Assert.Equal(2, plan.Ranking.Excluded[Boat("11")].Count);
    }

    [Fact]
    public async Task ProposeAsync_WithdrawnBoat_ToTheLowestFleet()
    {
        await Race("11:1 12:2 13:DNC", "21:1 22:2 23:3");

        var plan = await _service.ProposeAsync(_series.Id, new ShrsDivisionChoices { Finals = true, Withdraw = [Boat("11")] });

        Assert.Equal(new[] { Boat("13") }, plan.WithdrawalCandidates);
        Assert.Equal(Boat("11"), plan.Heats[1][^1]);
    }

    [Fact]
    public async Task ProposeAsync_FinalsStarted_Problem()
    {
        await Race("11:1 12:2", "21:1 22:2");
        await _raceSetService.CreateWithStartsAsync(_series.Id, [new RaceSetStart("Gold", 1)], _fleet.Id, DateTime.Today,
            new RaceSetSettings { Stage = RaceSetStage.Final }, "Race", "Heat", "tester");

        var plan = await _service.ProposeAsync(_series.Id, new ShrsDivisionChoices());

        Assert.StartsWith("The finals have started", plan.Problem);
    }

    [Fact]
    public async Task ConfirmAsync_Seeding_NumberedQualifyingHeatsWithEntries()
    {
        var id = await _service.ConfirmAsync(_series.Id, new ShrsDivisionConfirmation
        {
            Kind = ShrsDivisionKind.Seeding,
            Heats = [[Boat("1"), Boat("4")], [Boat("2"), Boat("3")]],
            FleetId = _fleet.Id,
            Date = new DateTime(2026, 6, 6),
            RaceSetLabel = "Race",
            StartLabel = "Heat"
        }, "tester");

        var raceSet = await _raceSetService.GetRaceSetAsync(id);
        Assert.Equal(RaceSetStage.Qualifying, raceSet.Settings.Stage);
        Assert.Equal(HeatScoring.Separately, raceSet.Settings.HeatScoring);
        Assert.Null(raceSet.Settings.Movement);
        Assert.Equal(new[] { "1", "2" }, raceSet.Races.Select(r => r.StartName));
        var entries = await _raceSetService.GetEntriesAsync(raceSet.Races.Select(r => r.Id));
        Assert.Equal(new[] { "1", "4" }, Names(entries[raceSet.Races[0].Id].Select(e => e.CompetitorId)));
        Assert.All(entries.Values.SelectMany(e => e), e => Assert.Equal(RaceEntryReason.Seeded, e.Reason));
    }

    [Fact]
    public async Task ConfirmAsync_Movement_StoresTheMethodOnTheRace()
    {
        await Race("11:1 12:2", "21:1 22:2");

        var id = await _service.ConfirmAsync(_series.Id, new ShrsDivisionConfirmation
        {
            Kind = ShrsDivisionKind.Movement,
            Heats = [[Boat("11"), Boat("21")], [Boat("12"), Boat("22")]],
            Method = ShrsMovementMethod.OddEven,
            RaceSetLabel = "Race",
            StartLabel = "Heat"
        }, "tester");

        var raceSet = await _raceSetService.GetRaceSetAsync(id);
        Assert.Equal(2, raceSet.Number);
        Assert.Equal(ShrsMovementMethod.OddEven, raceSet.Settings.Movement);
        Assert.Equal(ShrsMovementMethod.OddEven, ShrsEvent.Movement(await _raceSetService.GetRaceSetsAsync(_series.Id)));
    }

    [Fact]
    public async Task ConfirmAsync_Finals_AFleetEachWithItsBoats()
    {
        await Race("11:1 12:2", "21:1 22:2");

        var id = await _service.ConfirmAsync(_series.Id, new ShrsDivisionConfirmation
        {
            Kind = ShrsDivisionKind.Finals,
            Heats = [[Boat("11"), Boat("21")], [Boat("12"), Boat("22")]],
            RaceSetLabel = "Race",
            StartLabel = "Heat"
        }, "tester");

        var raceSet = await _raceSetService.GetRaceSetAsync(id);
        Assert.True(raceSet.Settings.IsFinal);
        Assert.Equal(new[] { "Final 1 Gold", "Final 1 Silver" }, raceSet.Races.Select(r => r.Name));
        var entries = await _raceSetService.GetEntriesAsync(raceSet.Races.Select(r => r.Id));
        Assert.Equal(new[] { "12", "22" }, Names(entries[raceSet.Races[1].Id].Select(e => e.CompetitorId)));
    }

    [Fact]
    public async Task ConfirmAsync_FinalsStarted_Refused()
    {
        await Race("11:1 12:2", "21:1 22:2");
        await _raceSetService.CreateWithStartsAsync(_series.Id, [new RaceSetStart("Gold", 1)], _fleet.Id, DateTime.Today,
            new RaceSetSettings { Stage = RaceSetStage.Final }, "Race", "Heat", "tester");

        await Assert.ThrowsAsync<RaceSetRuleException>(() => _service.ConfirmAsync(_series.Id, new ShrsDivisionConfirmation
        {
            Kind = ShrsDivisionKind.Finals,
            Heats = [[Boat("11")]],
            RaceSetLabel = "Race",
            StartLabel = "Heat"
        }, "tester"));
    }

    // Race 1 seeded, not sailed: boats 1..count dealt across the heats.
    private async Task<Guid> SeedRace1(int count, int heats)
    {
        var plan = ShrsMovement.Seed(Enumerable.Range(1, count).Select(n => Boat($"{n}")).ToList(), heats);
        return await _service.ConfirmAsync(_series.Id, new ShrsDivisionConfirmation
        {
            Kind = ShrsDivisionKind.Seeding,
            Heats = plan.Heats,
            FleetId = _fleet.Id,
            RaceSetLabel = "Race",
            StartLabel = "Heat"
        }, "tester");
    }

    private ShrsDivisionConfirmation Planned(ShrsDivisionPlan plan) => new()
    {
        Kind = ShrsDivisionKind.Planned,
        Heats = plan.Heats,
        RaceSetLabel = "Race",
        StartLabel = "Heat"
    };

    [Fact]
    public async Task ProposeAsync_AheadOfAnUnsailedRace1_PlansRace2MixingRace1sHeats()
    {
        var race1 = await _raceSetService.GetRaceSetAsync(await SeedRace1(9, 3));
        var race1Entries = await _raceSetService.GetEntriesAsync(race1.Races.Select(r => r.Id));
        var race1HeatOf = race1Entries.SelectMany(kv => kv.Value.Select(e => (e.CompetitorId, kv.Key)))
            .ToDictionary(x => x.CompetitorId, x => x.Key);

        var plan = await _service.ProposeAsync(_series.Id, new ShrsDivisionChoices { Ahead = true });

        Assert.Equal(ShrsDivisionKind.Planned, plan.Kind);
        Assert.Null(plan.TargetRaceSetId);
        Assert.Equal("Race 2", plan.TargetTitle);
        Assert.Equal("Race 1", plan.FromTitle);
        Assert.Equal(new[] { "1", "2", "3" }, plan.HeatNames);
        Assert.All(plan.Heats, heat => Assert.Equal(3, heat.Select(id => race1HeatOf[id]).Distinct().Count()));
    }

    [Fact]
    public async Task ProposeAsync_AheadOnceTheLastRaceHasResults_MovementAsUsual()
    {
        await Race("11:1 12:2", "21:1 22:2");

        var plan = await _service.ProposeAsync(_series.Id, new ShrsDivisionChoices { Ahead = true });

        Assert.Equal(ShrsDivisionKind.Movement, plan.Kind);
        Assert.Equal("Race 2", plan.TargetTitle);
    }

    [Fact]
    public async Task ProposeAsync_RacesPlannedAhead_DividesTheNextRaceToSail()
    {
        await Race("11:1 12:2", "21:1 22:2");
        var race2 = await _service.ConfirmAsync(_series.Id, new ShrsDivisionConfirmation
        {
            Kind = ShrsDivisionKind.Movement,
            Heats = [[Boat("11"), Boat("22")], [Boat("12"), Boat("21")]],
            RaceSetLabel = "Race",
            StartLabel = "Heat"
        }, "tester");
        await _service.ConfirmAsync(_series.Id,
            Planned(await _service.ProposeAsync(_series.Id, new ShrsDivisionChoices { Ahead = true })), "tester");

        var plan = await _service.ProposeAsync(_series.Id, new ShrsDivisionChoices());

        Assert.Equal(ShrsDivisionKind.Movement, plan.Kind);
        Assert.Equal(race2, plan.TargetRaceSetId);
        Assert.Equal("Race 2", plan.TargetTitle);
        Assert.Equal("Race 1", plan.FromTitle);
        Assert.Equal(new[] { "Race 3" }, plan.LaterPlanned);
    }

    [Fact]
    public async Task ConfirmAsync_Planned_AddsTheRaceAfterTheLast()
    {
        await SeedRace1(6, 2);
        var plan = await _service.ProposeAsync(_series.Id, new ShrsDivisionChoices { Ahead = true });

        var id = await _service.ConfirmAsync(_series.Id, Planned(plan), "tester");

        var raceSet = await _raceSetService.GetRaceSetAsync(id);
        Assert.Equal(2, raceSet.Number);
        Assert.Equal(RaceSetStage.Qualifying, raceSet.Settings.Stage);
        Assert.Null(raceSet.Settings.Movement);
        Assert.Equal(new[] { "1", "2" }, raceSet.Races.Select(r => r.StartName));
        var entries = await _raceSetService.GetEntriesAsync(raceSet.Races.Select(r => r.Id));
        Assert.Equal(6, entries.Values.Sum(e => e.Count));
        // Race 3 can be planned next, from both races so far.
        var next = await _service.ProposeAsync(_series.Id, new ShrsDivisionChoices { Ahead = true });
        Assert.Equal("Race 3", next.TargetTitle);
    }

    [Fact]
    public async Task ConfirmAsync_PlannedOnceTheLastRaceHasResults_Refused()
    {
        await Race("11:1 12:2", "21:1 22:2");

        await Assert.ThrowsAsync<RaceSetRuleException>(() => _service.ConfirmAsync(_series.Id, new ShrsDivisionConfirmation
        {
            Kind = ShrsDivisionKind.Planned,
            Heats = [[Boat("11"), Boat("22")], [Boat("12"), Boat("21")]],
            RaceSetLabel = "Race",
            StartLabel = "Heat"
        }, "tester"));
    }

    [Fact]
    public async Task ConfirmAsync_BoatInTwoHeats_Refused()
    {
        await Assert.ThrowsAsync<RaceSetRuleException>(() => _service.ConfirmAsync(_series.Id, new ShrsDivisionConfirmation
        {
            Kind = ShrsDivisionKind.Seeding,
            Heats = [[Boat("1")], [Boat("1")]],
            FleetId = _fleet.Id,
            RaceSetLabel = "Race",
            StartLabel = "Heat"
        }, "tester"));
    }
}
