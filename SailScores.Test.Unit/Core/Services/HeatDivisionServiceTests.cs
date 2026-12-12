using Microsoft.EntityFrameworkCore;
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

// HMS heat division read from the database and the saved results (docs/ScoringSystems/Hms2022.md,
// "Heat division").
public class HeatDivisionServiceTests
{
    private readonly ISailScoresContext _context;
    private readonly RaceSetService _raceSetService;
    private readonly Mock<ISeriesService> _seriesService = new();
    private readonly Mock<ICompetitorService> _competitorService = new();
    private readonly Mock<IScoringService> _scoringService = new();
    private readonly HeatDivisionService _service;
    private readonly Db.Series _series;
    private readonly Db.Fleet _fleet;
    private readonly Dictionary<string, Guid> _boats = new();
    private readonly List<FlatSeriesScore> _saved = new();

    public HeatDivisionServiceTests()
    {
        _context = InMemoryContextBuilder.GetContext();
        _raceSetService = new RaceSetService(_context, MapperBuilder.GetSailScoresMapper());
        _series = _context.Series.Single(s => s.UrlName == "SeriesOne");
        _fleet = _context.Fleets.First(f => f.ClubId == _series.ClubId);
        _seriesService.Setup(s => s.GetOneSeriesAsync(_series.Id))
            .ReturnsAsync(new Series { Id = _series.Id, ClubId = _series.ClubId });
        _seriesService.Setup(s => s.GetHistoricalResults(It.IsAny<Series>()))
            .ReturnsAsync(() => new FlatResults { CalculatedScores = _saved });
        _competitorService.Setup(s => s.GetCompetitorsAsync(_series.ClubId, It.IsAny<Guid?>(), It.IsAny<bool>()))
            .ReturnsAsync(() => _boats.Select(kv => new Competitor { Id = kv.Value, SailNumber = kv.Key, Name = kv.Key })
                .ToList());
        _service = new HeatDivisionService(_raceSetService, _seriesService.Object, _competitorService.Object,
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
                Id = id,
                ClubId = _series.ClubId,
                SailNumber = sailNumber,
                Name = sailNumber,
                IsActive = true
            });
            _context.SaveChanges();
        }
        return id;
    }

    private string Name(Guid id) => _boats.Single(kv => kv.Value == id).Key;

    private string[] Names(IEnumerable<Guid> ids) => ids.Select(Name).ToArray();

    private async Task<RaceSet> RaceSetWithHeats(int heats, HeatScoring scoring)
    {
        var id = await _raceSetService.CreateWithStartsAsync(_series.Id, heats, _fleet.Id, DateTime.Today,
            "Race", "Heat", "tester");
        var raceSet = await _raceSetService.GetRaceSetAsync(id);
        raceSet.Settings.HeatScoring = scoring;
        await _raceSetService.SaveAsync(raceSet);
        return await _raceSetService.GetRaceSetAsync(id);
    }

    // Results "a1:1 a2:DNC" in the heat, saved as the series' results would be: points by place
    // run on from offset, codes with the points given.
    private void Enter(RaceSet raceSet, int heatIndex, string results, int offset = 0,
        IDictionary<string, decimal> codePoints = null)
    {
        var heat = raceSet.Races.OrderBy(r => r.StartRank).ElementAt(heatIndex);
        foreach (var result in results.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var p = result.Split(':');
            var boat = Boat(p[0]);
            int? place = int.TryParse(p[1], out var n) ? n : null;
            var code = place == null ? p[1] : null;
            _context.Scores.Add(new Db.Score { Id = Guid.NewGuid(), RaceId = heat.Id, CompetitorId = boat, Place = place, Code = code });
            _saved.Add(new FlatSeriesScore
            {
                CompetitorId = boat,
                Scores = new[]
                {
                    new FlatCalculatedScore
                    {
                        RaceId = raceSet.Id,
                        StartName = heat.StartName,
                        Place = place + offset,
                        Code = code,
                        ScoreValue = place != null ? place + offset : codePoints?[code] ?? 99
                    }
                }
            });
        }
        _context.SaveChanges();
    }

    [Fact]
    public async Task ProposeAsync_NoRaces_SeedsTheFleet()
    {
        foreach (var n in Enumerable.Range(1, 14))
        {
            Boat($"GBR {n}");
        }

        var plan = await _service.ProposeAsync(_series.Id, new HeatDivisionChoices
        {
            FleetId = _fleet.Id,
            Heats = 2,
            Seeded = [Boat("GBR 14")]
        });

        Assert.Equal(HeatDivisionKind.Seeding, plan.Kind);
        Assert.Equal(1, plan.TargetNumber);
        Assert.Null(plan.TargetRaceSetId);
        Assert.Equal(new[] { 7, 7 }, plan.Proposal.Heats.Select(h => h.Count));
        Assert.Equal(new[] { "GBR 14", "GBR 3", "GBR 4" }, Names(plan.Proposal.Heats[0].Take(3)));
        Assert.Equal(new[] { "GBR 1", "GBR 2", "GBR 5" }, Names(plan.Proposal.Heats[1].Take(3)));
    }

    [Fact]
    public async Task ProposeAsync_NoFleetToSeed_Problem()
    {
        var plan = await _service.ProposeAsync(_series.Id, new HeatDivisionChoices());

        Assert.Equal("Choose the fleet to seed.", plan.Problem);
    }

    [Fact]
    public async Task ConfirmAsync_Seeding_CreatesRace1WithSeededEntries()
    {
        var heatA = new[] { Boat("1"), Boat("4") };
        var heatB = new[] { Boat("2"), Boat("3") };

        var id = await _service.ConfirmAsync(_series.Id, new HeatDivisionConfirmation
        {
            Heats = [heatA, heatB],
            FleetId = _fleet.Id,
            Date = new DateTime(2026, 6, 6),
            RaceSetLabel = "Race",
            StartLabel = "Heat"
        }, "tester");

        var raceSet = await _raceSetService.GetRaceSetAsync(id);
        Assert.Equal(1, raceSet.Number);
        Assert.Equal(HeatScoring.Separately, raceSet.Settings.HeatScoring);
        Assert.Null(raceSet.Settings.PromoteCount);
        var entries = await _raceSetService.GetEntriesAsync(raceSet.Races.Select(r => r.Id));
        Assert.Equal(new[] { "1", "4" }, Names(entries[raceSet.Races[0].Id].Select(e => e.CompetitorId)));
        Assert.Equal(new[] { "2", "3" }, Names(entries[raceSet.Races[1].Id].Select(e => e.CompetitorId)));
        Assert.All(entries.Values.SelectMany(e => e), e => Assert.Equal(RaceEntryReason.Seeded, e.Reason));
    }

    [Fact]
    public async Task ProposeAsync_RaceBeforeHasAHeatToSail_Problem()
    {
        var race1 = await RaceSetWithHeats(2, HeatScoring.Separately);
        Enter(race1, 0, "a1:1 a2:2");

        var plan = await _service.ProposeAsync(_series.Id, new HeatDivisionChoices());

        Assert.Equal("Race 1 has heats with no results yet. Enter them before dividing the fleet for Race 2.", plan.Problem);
        Assert.Empty(plan.Proposal.Heats);
    }

    // HMS 3.1 by schedule A4: 16 boats in 2 heats are 6 and 10.
    [Fact]
    public async Task ProposeAsync_AfterSeededRace_WinnersThenSecondsByA4()
    {
        var race1 = await RaceSetWithHeats(2, HeatScoring.Separately);
        Enter(race1, 0, "a1:1 a2:2 a3:3 a4:4 a5:5 a6:6 a7:7 a8:8");
        Enter(race1, 1, "b1:1 b2:2 b3:3 b4:4 b5:5 b6:6 b7:7 b8:8");

        var plan = await _service.ProposeAsync(_series.Id, new HeatDivisionChoices());

        Assert.Equal(HeatDivisionKind.AfterSeeded, plan.Kind);
        Assert.Equal(HmsSchedule.A4, plan.Schedule);
        Assert.Equal(new[] { HmsSchedule.A4 }, plan.ScheduleOptions);
        Assert.Equal(2, plan.TargetNumber);
        Assert.Equal(new[] { "a1", "b1", "a2", "b2", "a3", "b3" }, Names(plan.Proposal.Heats[0]));
        Assert.Equal(10, plan.Proposal.Heats[1].Count);
    }

    // HMS 1.3: 4 DNC in the lowest heat leave 8 able to sail (B4), so they're withdrawn; a WDN
    // boat stays withdrawn.
    [Fact]
    public async Task ProposeAsync_AfterRunOn_WithdrawsAsRequiredAndKeepsWithdrawn()
    {
        var race = await RaceSetWithHeats(2, HeatScoring.RunOn);
        Enter(race, 0, "a1:1 a2:2 a3:3 a4:4 a5:5 a6:6 a7:7 a8:8");
        Enter(race, 1, "b1:1 b2:2 b3:3 b4:4 b5:5 b6:6 b7:7 b8:8 x1:DNC x2:DNC x3:DNC x4:DNC w:WDN", offset: 8,
            codePoints: new Dictionary<string, decimal> { ["DNC"] = 22, ["WDN"] = 22 });

        var plan = await _service.ProposeAsync(_series.Id, new HeatDivisionChoices());

        Assert.Equal(HeatDivisionKind.AfterRunOn, plan.Kind);
        Assert.Equal(HmsSchedule.B4, plan.Schedule);
        Assert.Equal(new[] { "w" }, Names(plan.Withdrawn));
        Assert.Equal(new[] { "x1", "x2", "x3", "x4" }, Names(plan.WithdrawalCandidates).Order());
        Assert.True(plan.Proposal.WithdrawalRequired);
        Assert.Equal(new[] { 6, 10 }, plan.Proposal.Heats.Select(h => h.Count));
        Assert.Equal(new[] { "a1", "a2", "a3", "a4", "a5", "a6" }, Names(plan.Proposal.Heats[0]));
    }

    // HMS 1.3(a): only boats recorded DNC in the lowest heat, after Race 1 too.
    [Fact]
    public async Task ProposeAsync_AfterSeededRace_CandidatesOnlyFromTheLowestHeat()
    {
        var race1 = await RaceSetWithHeats(2, HeatScoring.Separately);
        Enter(race1, 0, "a1:1 a2:2 a3:3 a4:4 a5:5 a6:6 xa:DNC",
            codePoints: new Dictionary<string, decimal> { ["DNC"] = 15 });
        Enter(race1, 1, "b1:1 b2:2 b3:3 b4:4 b5:5 b6:6 xb:DNC",
            codePoints: new Dictionary<string, decimal> { ["DNC"] = 15 });

        var plan = await _service.ProposeAsync(_series.Id, new HeatDivisionChoices());

        Assert.Equal(new[] { "xb" }, Names(plan.WithdrawalCandidates));
    }

    // A boat with no result in the race before is scored DNC in its lowest heat, but wasn't
    // recorded there, so it isn't a candidate; nor is a DNC in a higher heat.
    [Fact]
    public async Task ProposeAsync_AfterRunOn_NoResultOrHigherHeatDnc_NotCandidates()
    {
        var race1 = await RaceSetWithHeats(1, HeatScoring.Separately);
        Enter(race1, 0, "a1:1 a2:2 a3:3 a4:4 b1:5 b2:6 b3:7 b4:8 b5:9 b6:10 x1:11 gone:12");
        var race2 = await RaceSetWithHeats(2, HeatScoring.RunOn);
        Enter(race2, 0, "a1:1 a2:2 a3:3 a4:4 xa:DNC",
            codePoints: new Dictionary<string, decimal> { ["DNC"] = 14 });
        Enter(race2, 1, "b1:1 b2:2 b3:3 b4:4 b5:5 b6:6 x1:DNC", offset: 5,
            codePoints: new Dictionary<string, decimal> { ["DNC"] = 14 });

        var plan = await _service.ProposeAsync(_series.Id, new HeatDivisionChoices());

        Assert.Equal(3, plan.TargetNumber);
        Assert.Equal(new[] { "x1" }, Names(plan.WithdrawalCandidates));
    }

    // A boat scheduled for the lowest heat that didn't sail is DNC there, entered or not; one
    // scheduled for a higher heat isn't a candidate.
    [Fact]
    public async Task ProposeAsync_ScheduledForLowestWithNoResult_Candidate()
    {
        var race1 = await RaceSetWithHeats(1, HeatScoring.Separately);
        Enter(race1, 0, "a1:1 a2:2 a3:3 a4:4 xa:5 b1:6 b2:7 b3:8 b4:9 b5:10 b6:11 xb:12 xc:13");
        var race2 = await RaceSetWithHeats(2, HeatScoring.RunOn);
        var heats = race2.Races.OrderBy(r => r.StartRank).ToList();
        await _raceSetService.SetEntriesAsync(race2.Id,
            new[] { "a1", "a2", "a3", "a4", "xa" }.Select((s, i) => Entry(heats[0], s, i))
                .Concat(new[] { "b1", "b2", "b3", "b4", "b5", "b6", "xb", "xc" }.Select((s, i) => Entry(heats[1], s, i))));
        Enter(race2, 0, "a1:1 a2:2 a3:3 a4:4");
        Enter(race2, 1, "b1:1 b2:2 b3:3 b4:4 b5:5 b6:6 xc:DNC", offset: 4,
            codePoints: new Dictionary<string, decimal> { ["DNC"] = 14 });

        var plan = await _service.ProposeAsync(_series.Id, new HeatDivisionChoices());

        Assert.Equal(new[] { "xb", "xc" }, Names(plan.WithdrawalCandidates).Order());
    }

    private RaceEntry Entry(Race heat, string sailNumber, int order) => new()
    {
        RaceId = heat.Id,
        CompetitorId = Boat(sailNumber),
        Order = order + 1,
        Reason = RaceEntryReason.Divided
    };

    [Fact]
    public async Task ProposeAsync_Returning_JoinsTheLowestHeat()
    {
        var race = await RaceSetWithHeats(2, HeatScoring.RunOn);
        Enter(race, 0, "a1:1 a2:2 a3:3 a4:4 a5:5 a6:6");
        Enter(race, 1, "b1:1 b2:2 b3:3 b4:4 b5:5 b6:6 b7:7 b8:8 b9:9 b10:10 w:WDN", offset: 6,
            codePoints: new Dictionary<string, decimal> { ["WDN"] = 18 });

        var plan = await _service.ProposeAsync(_series.Id, new HeatDivisionChoices { Returning = [Boat("w")] });

        Assert.Equal("w", Name(plan.Proposal.Heats[^1][^1]));
        Assert.Equal(new[] { "w" }, Names(plan.Returning));
    }

    [Fact]
    public async Task ConfirmAsync_AfterRunOn_NextRaceRunsOnWithDividedAndWithdrawnEntries()
    {
        var race = await RaceSetWithHeats(2, HeatScoring.RunOn);
        Enter(race, 0, "a1:1 a2:2");
        Enter(race, 1, "b1:1 x:DNC", offset: 2);

        var id = await _service.ConfirmAsync(_series.Id, new HeatDivisionConfirmation
        {
            Schedule = HmsSchedule.B6,
            Heats = [[Boat("a1")], [Boat("a2"), Boat("b1")]],
            Withdrawn = [Boat("x")],
            RaceSetLabel = "Race",
            StartLabel = "Heat"
        }, "tester");

        var raceSet = await _raceSetService.GetRaceSetAsync(id);
        Assert.Equal(2, raceSet.Number);
        Assert.Equal(HeatScoring.RunOn, raceSet.Settings.HeatScoring);
        Assert.Equal(6, raceSet.Settings.PromoteCount);
        var lowest = (await _raceSetService.GetEntriesAsync([raceSet.Races[1].Id]))[raceSet.Races[1].Id];
        Assert.Equal(new[] { "a2", "b1", "x" }, Names(lowest.Select(e => e.CompetitorId)));
        Assert.Equal(new[] { RaceEntryReason.Divided, RaceEntryReason.Divided, RaceEntryReason.Withdrawn },
            lowest.Select(e => e.Reason));
    }

    // Dividing again before any results replaces the heats and entries.
    [Fact]
    public async Task ConfirmAsync_NextRaceHasNoResults_ResizedAndEntriesReplaced()
    {
        var race = await RaceSetWithHeats(2, HeatScoring.RunOn);
        Enter(race, 0, "a1:1 a2:2");
        Enter(race, 1, "b1:1 b2:2", offset: 2);
        var next = await RaceSetWithHeats(3, HeatScoring.RunOn);

        var id = await _service.ConfirmAsync(_series.Id, new HeatDivisionConfirmation
        {
            Schedule = HmsSchedule.B4,
            Heats = [[Boat("a1"), Boat("a2")], [Boat("b1"), Boat("b2")]],
            RaceSetLabel = "Race",
            StartLabel = "Heat"
        }, "tester");

        Assert.Equal(next.Id, id);
        var raceSet = await _raceSetService.GetRaceSetAsync(id);
        Assert.Equal(new[] { "A", "B" }, raceSet.Races.Select(r => r.StartName));
        Assert.Equal(4, (await _raceSetService.GetEntriesAsync(raceSet.Races.Select(r => r.Id))).Values.Sum(e => e.Count));
    }

    [Fact]
    public async Task ConfirmAsync_BoatInTwoHeats_Refused()
    {
        var ex = await Assert.ThrowsAsync<RaceSetRuleException>(() => _service.ConfirmAsync(_series.Id,
            new HeatDivisionConfirmation { Heats = [[Boat("1")], [Boat("1")]], FleetId = _fleet.Id }, "tester"));

        Assert.StartsWith("A boat is in more than one heat", ex.Message);
    }
}
