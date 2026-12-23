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

public class HeatDivisionPageServiceTests
{
    private const string ClubInitials = "LHYC";
    private readonly Guid _clubId = Guid.NewGuid();
    private readonly Guid _fleetId = Guid.NewGuid();
    private readonly Mock<IClubService> _clubService = new();
    private readonly Mock<ISeriesService> _seriesService = new();
    private readonly Mock<IScoringService> _scoringService = new();
    private readonly Mock<ICompetitorService> _competitorService = new();
    private readonly Mock<IRaceSetService> _raceSetService = new();
    private readonly Mock<IHeatDivisionService> _divisionService = new();
    private readonly Mock<IRegattaService> _regattaService = new();
    private readonly Series _series;
    private readonly HeatDivisionPageService _service;
    private readonly List<HeatDivisionBoat> _boats;

    public HeatDivisionPageServiceTests()
    {
        _series = new Series { Id = Guid.NewGuid(), ClubId = _clubId, Name = "Nationals", FleetId = _fleetId };
        _clubService.Setup(c => c.GetClubId(ClubInitials)).ReturnsAsync(_clubId);
        _clubService.Setup(c => c.GetAllFleets(_clubId)).ReturnsAsync(new List<Fleet>
        {
            new() { Id = _fleetId, Name = "IOM", IsActive = true }
        });
        _seriesService.Setup(s => s.GetOneSeriesAsync(_series.Id)).ReturnsAsync(_series);
        _scoringService.Setup(s => s.GetScoringSystemFromCacheAsync(It.IsAny<Series>()))
            .ReturnsAsync(new ScoringSystem { CalculatorType = ScoringCalculatorType.Hms2022 });
        _raceSetService.Setup(s => s.GetRaceSetsAsync(_series.Id)).ReturnsAsync(new List<RaceSet>());
        _boats = new[] { "11", "22", "33", "44" }
            .Select(n => new HeatDivisionBoat { Id = Guid.NewGuid(), SailNumber = n, Name = $"Skipper {n}" })
            .ToList();
        _competitorService.Setup(c => c.GetCompetitorsAsync(_clubId, _fleetId, false))
            .ReturnsAsync(new List<Competitor>());
        _service = new HeatDivisionPageService(_clubService.Object, _seriesService.Object, _scoringService.Object,
            _competitorService.Object, _raceSetService.Object, _divisionService.Object, _regattaService.Object,
            new Mock<IShrsDivisionService>().Object);
    }

    private Guid Id(string sail) => _boats.Single(b => b.SailNumber == sail).Id;

    private HeatDivisionPlan Plan(HeatDivisionKind kind, params string[][] heats) => Plan(kind, null, heats);

    // targetRaceSetId: the RaceSet whose heats the division replaces.
    private HeatDivisionPlan Plan(HeatDivisionKind kind, Guid? targetRaceSetId, params string[][] heats) => new()
    {
        SeriesId = _series.Id,
        TargetRaceSetId = targetRaceSetId,
        TargetNumber = kind == HeatDivisionKind.Seeding ? 1 : 3,
        FromNumber = kind == HeatDivisionKind.Seeding ? null : 2,
        FromRaceSetId = kind == HeatDivisionKind.Seeding ? null : Guid.NewGuid(),
        Kind = kind,
        Schedule = kind == HeatDivisionKind.Seeding ? null : HmsSchedule.B4,
        ScheduleOptions = kind == HeatDivisionKind.Seeding ? [] : [HmsSchedule.B4],
        FleetId = _fleetId,
        Boats = _boats,
        Proposal = new DivisionProposal
        {
            Heats = heats.Select(h => (IReadOnlyList<Guid>)h.Select(Id).ToList()).ToList(),
            HeatCountOptions = [1, 2]
        }
    };

    private static string[] Labels(IEnumerable<HeatDivisionBoatViewModel> boats) =>
        boats.Select(b => b.Label).ToArray();

    [Fact]
    public async Task GetAsync_Proposal_BoatsByHeat()
    {
        _divisionService.Setup(d => d.ProposeAsync(_series.Id, It.IsAny<HeatDivisionChoices>()))
            .ReturnsAsync(Plan(HeatDivisionKind.AfterRunOn, ["11", "22"], ["33", "44"]));

        var model = await _service.GetAsync(ClubInitials, _series.Id, new HeatDivisionQuery());

        Assert.Equal("Divide the fleet for Race 3", model.Title);
        Assert.Equal(new[] { "A", "B" }, model.Heats.Select(h => h.StartName));
        Assert.Equal(new[] { "11 · Skipper 11", "22 · Skipper 22" }, Labels(model.Heats[0].Boats));
        Assert.Equal(Id("11"), model.Heats[0].Boats[0].Id);
        Assert.Equal(HmsSchedule.B4, model.Schedule);
    }

    [Fact]
    public async Task GetAsync_RaceAlreadyDivided_TitleSaysRedivide()
    {
        _divisionService.Setup(d => d.ProposeAsync(_series.Id, It.IsAny<HeatDivisionChoices>()))
            .ReturnsAsync(Plan(HeatDivisionKind.AfterRunOn, Guid.NewGuid(), ["11", "22"], ["33", "44"]));

        var model = await _service.GetAsync(ClubInitials, _series.Id, new HeatDivisionQuery());

        Assert.Equal("Re-divide the fleet for Race 3", model.Title);
    }

    // The page adds and pastes only these: the event's boats and the fleet's late entries.
    [Fact]
    public async Task GetAsync_FleetBoats_EventBoatsAndLateEntriesBySailNumber()
    {
        _divisionService.Setup(d => d.ProposeAsync(_series.Id, It.IsAny<HeatDivisionChoices>()))
            .ReturnsAsync(Plan(HeatDivisionKind.AfterRunOn, ["11", "22"], ["33", "44"]));
        var late = new Competitor { Id = Guid.NewGuid(), SailNumber = "05", Name = "Late" };
        _competitorService.Setup(c => c.GetCompetitorsAsync(_clubId, _fleetId, false))
            .ReturnsAsync(new List<Competitor> { late });

        var model = await _service.GetAsync(ClubInitials, _series.Id, new HeatDivisionQuery());

        Assert.Equal(new[] { "05", "11", "22", "33", "44" }, model.FleetBoats.Select(b => b.Key));
        Assert.Equal("05 · Late", model.FleetBoats[0].Label);
        Assert.Equal(new[] { "05 · Late" }, Labels(model.UnplacedBoats));
    }

    // Boats the scorer took out of the heats show under Not in a heat, with late entries.
    [Fact]
    public async Task GetAsync_PostedFormLeavesBoatsOut_TheyAreNotInAHeat()
    {
        _divisionService.Setup(d => d.ProposeAsync(_series.Id, It.IsAny<HeatDivisionChoices>()))
            .ReturnsAsync(Plan(HeatDivisionKind.AfterRunOn, ["11", "22"], ["33", "44"]));

        var model = await _service.GetAsync(ClubInitials, _series.Id, new HeatDivisionForm
        {
            Placement = [$"0:{Id("11")}", $"1:{Id("33")}", "", ""]
        });

        Assert.Equal(new[] { "22 · Skipper 22", "44 · Skipper 44" }, Labels(model.UnplacedBoats));
    }

    private async Task<DateTime> DefaultDate()
    {
        _divisionService.Setup(d => d.ProposeAsync(_series.Id, It.IsAny<HeatDivisionChoices>()))
            .ReturnsAsync(Plan(HeatDivisionKind.Seeding, ["11", "22", "33", "44"]));
        return (await _service.GetAsync(ClubInitials, _series.Id, new HeatDivisionQuery())).Date;
    }

    private void InRegatta(DateTime start, DateTime end) =>
        _regattaService.Setup(r => r.GetRegattaForSeriesAsync(_series.Id))
            .ReturnsAsync(new Regatta { StartDate = start, EndDate = end });

    [Fact]
    public async Task GetAsync_RegattaIncludesToday_DateIsToday()
    {
        InRegatta(DateTime.Today.AddDays(-1), DateTime.Today.AddDays(1));

        Assert.Equal(DateTime.Today, await DefaultDate());
    }

    [Fact]
    public async Task GetAsync_RegattaLater_DateIsItsStart()
    {
        InRegatta(DateTime.Today.AddDays(10), DateTime.Today.AddDays(12));

        Assert.Equal(DateTime.Today.AddDays(10), await DefaultDate());
    }

    [Fact]
    public async Task GetAsync_RegattaOver_DateIsItsEnd()
    {
        InRegatta(DateTime.Today.AddDays(-12), DateTime.Today.AddDays(-10));

        Assert.Equal(DateTime.Today.AddDays(-10), await DefaultDate());
    }

    [Fact]
    public async Task GetAsync_HeatsEntered_DateIsTheLastHeats()
    {
        InRegatta(DateTime.Today.AddDays(-12), DateTime.Today.AddDays(-10));
        _raceSetService.Setup(s => s.GetRaceSetsAsync(_series.Id)).ReturnsAsync(new List<RaceSet>
        {
            new() { Races = [new Race { Date = DateTime.Today.AddDays(-11) }] }
        });

        Assert.Equal(DateTime.Today.AddDays(-11), await DefaultDate());
    }

    [Fact]
    public async Task GetAsync_SeasonOver_DateIsItsEnd()
    {
        _series.Season = new Season { Start = DateTime.Today.AddMonths(-8), End = DateTime.Today.AddMonths(-2) };

        Assert.Equal(DateTime.Today.AddMonths(-2), await DefaultDate());
    }

    [Fact]
    public async Task GetAsync_DateRestrictedSeriesLater_DateIsItsStart()
    {
        _series.Season = new Season { Start = DateTime.Today.AddMonths(-1), End = DateTime.Today.AddMonths(6) };
        _series.DateRestricted = true;
        _series.EnforcedStartDate = DateOnly.FromDateTime(DateTime.Today.AddDays(5));
        _series.EnforcedEndDate = DateOnly.FromDateTime(DateTime.Today.AddDays(6));

        Assert.Equal(DateTime.Today.AddDays(5), await DefaultDate());
    }

    [Fact]
    public async Task GetAsync_SeasonIncludesToday_DateIsToday()
    {
        _series.Season = new Season { Start = DateTime.Today.AddMonths(-1), End = DateTime.Today.AddMonths(6) };

        Assert.Equal(DateTime.Today, await DefaultDate());
    }

    [Fact]
    public async Task GetAsync_SeededBoats_PassedInOrderAndUnknownDropped()
    {
        HeatDivisionChoices last = null;
        _divisionService.Setup(d => d.ProposeAsync(_series.Id, It.IsAny<HeatDivisionChoices>()))
            .Callback<Guid, HeatDivisionChoices>((_, c) => last = c)
            .ReturnsAsync(Plan(HeatDivisionKind.Seeding, ["11", "22", "33", "44"]));

        var model = await _service.GetAsync(ClubInitials, _series.Id,
            new HeatDivisionQuery { Seeded = [Id("33"), Guid.NewGuid(), Id("11")] });

        Assert.Equal(new[] { Id("33"), Id("11") }, last.Seeded);
        Assert.Equal(_fleetId, last.FleetId);
        Assert.Equal(new[] { "33 · Skipper 33", "11 · Skipper 11" }, Labels(model.SeededBoats));
    }

    // A refused confirmation shows the heats as the scorer left them.
    [Fact]
    public async Task GetAsync_PostedForm_ShowsThePostedHeats()
    {
        _divisionService.Setup(d => d.ProposeAsync(_series.Id, It.IsAny<HeatDivisionChoices>()))
            .ReturnsAsync(Plan(HeatDivisionKind.AfterRunOn, ["11", "22"], ["33", "44"]));

        var model = await _service.GetAsync(ClubInitials, _series.Id, new HeatDivisionForm
        {
            Placement = [$"0:{Id("11")}", $"0:{Id("33")}", $"W:{Id("44")}", ""]
        });

        Assert.Equal(new[] { "11 · Skipper 11", "33 · Skipper 33" }, Labels(model.Heats[0].Boats));
        Assert.Empty(model.Heats[1].Boats);
        Assert.Equal(new[] { "44 · Skipper 44" }, Labels(model.WithdrawnBoats));
    }

    // The target RaceSet as confirmed: each heat's boats in order, a withdrawn boat after the
    // lowest heat's.
    private Guid SavedDivision(int? promoteCount, string[][] heats, params string[] withdrawn)
    {
        var raceSetId = Guid.NewGuid();
        var starts = heats.Select((_, i) => new Race { Id = Guid.NewGuid(), StartRank = i + 1 }).ToList();
        _raceSetService.Setup(s => s.GetRaceSetAsync(raceSetId)).ReturnsAsync(new RaceSet
        {
            Id = raceSetId,
            Number = 3,
            Races = starts,
            Settings = new RaceSetSettings { PromoteCount = promoteCount }
        });
        var entries = starts.ToDictionary(s => s.Id, s => (IList<RaceEntry>)new List<RaceEntry>());
        for (int i = 0; i < heats.Length; i++)
        {
            foreach (var (sail, j) in heats[i].Select((s, j) => (s, j)))
            {
                entries[starts[i].Id].Add(new RaceEntry
                {
                    RaceId = starts[i].Id, CompetitorId = Id(sail), Order = j + 1, Reason = RaceEntryReason.Divided
                });
            }
        }
        foreach (var (sail, j) in withdrawn.Select((s, j) => (s, j)))
        {
            entries[starts[^1].Id].Add(new RaceEntry
            {
                RaceId = starts[^1].Id, CompetitorId = Id(sail), Order = heats[^1].Length + j + 1,
                Reason = RaceEntryReason.Withdrawn
            });
        }
        _raceSetService.Setup(s => s.GetEntriesAsync(It.IsAny<IEnumerable<Guid>>())).ReturnsAsync(entries);
        return raceSetId;
    }

    // Re-dividing opens on the heats as confirmed, hand moves and withdrawals included, not a new
    // division from the race before.
    [Fact]
    public async Task GetAsync_RedivideFirstOpen_ShowsTheConfirmedHeats()
    {
        var raceSetId = SavedDivision(4, [["44", "11"], ["22"]], "33");
        var plan = Plan(HeatDivisionKind.AfterRunOn, raceSetId, ["11", "22"], ["33", "44"]);
        plan = new HeatDivisionPlan
        {
            SeriesId = plan.SeriesId, TargetRaceSetId = plan.TargetRaceSetId, TargetNumber = plan.TargetNumber,
            FromNumber = plan.FromNumber, FromRaceSetId = plan.FromRaceSetId, Kind = plan.Kind,
            Schedule = plan.Schedule, ScheduleOptions = plan.ScheduleOptions, FleetId = plan.FleetId,
            Boats = plan.Boats, Proposal = plan.Proposal, WithdrawalCandidates = [Id("33")]
        };
        var choices = new List<HeatDivisionChoices>();
        _divisionService.Setup(d => d.ProposeAsync(_series.Id, Capture.In(choices))).ReturnsAsync(plan);

        var model = await _service.GetAsync(ClubInitials, _series.Id, new HeatDivisionQuery());

        Assert.True(model.ShowsSaved);
        Assert.Equal(new[] { "44 · Skipper 44", "11 · Skipper 11" }, Labels(model.Heats[0].Boats));
        Assert.Equal(new[] { "22 · Skipper 22" }, Labels(model.Heats[1].Boats));
        Assert.Equal(new[] { "33 · Skipper 33" }, Labels(model.WithdrawnBoats));
        Assert.Empty(model.UnplacedBoats);
        Assert.Equal(new[] { Id("33") }, model.Query.Withdraw);
        Assert.True(model.Query.WithdrawChosen);
        Assert.Equal(2, choices[^1].Heats);
        Assert.Equal(HmsSchedule.B4, choices[^1].Schedule);
        Assert.Equal(new[] { Id("33") }, choices[^1].Withdraw);
    }

    // Race 1's seeding list isn't stored: re-dividing shows the heats as dealt, not dealt again.
    [Fact]
    public async Task GetAsync_RedivideRace1_ShowsTheConfirmedHeats()
    {
        var raceSetId = SavedDivision(null, [["33", "11"], ["44", "22"]]);
        _divisionService.Setup(d => d.ProposeAsync(_series.Id, It.IsAny<HeatDivisionChoices>()))
            .ReturnsAsync(Plan(HeatDivisionKind.Seeding, raceSetId, ["11", "33"], ["22", "44"]));

        var model = await _service.GetAsync(ClubInitials, _series.Id, new HeatDivisionQuery());

        Assert.True(model.ShowsSaved);
        Assert.Equal(new[] { "33 · Skipper 33", "11 · Skipper 11" }, Labels(model.Heats[0].Boats));
        Assert.Equal(new[] { "44 · Skipper 44", "22 · Skipper 22" }, Labels(model.Heats[1].Boats));
    }

    // The choices form divides again from the race before.
    [Fact]
    public async Task GetAsync_RedivideWithChoices_ShowsTheNewDivision()
    {
        var raceSetId = SavedDivision(4, [["44", "11"], ["22", "33"]]);
        _divisionService.Setup(d => d.ProposeAsync(_series.Id, It.IsAny<HeatDivisionChoices>()))
            .ReturnsAsync(Plan(HeatDivisionKind.AfterRunOn, raceSetId, ["11", "22"], ["33", "44"]));

        var model = await _service.GetAsync(ClubInitials, _series.Id, new HeatDivisionQuery { Heats = 2 });

        Assert.False(model.ShowsSaved);
        Assert.Equal(new[] { "11 · Skipper 11", "22 · Skipper 22" }, Labels(model.Heats[0].Boats));
    }

    // Heats added by hand have no entries: the page proposes a division.
    [Fact]
    public async Task GetAsync_RedivideHeatsWithoutEntries_ShowsTheProposal()
    {
        var raceSetId = SavedDivision(null, [[], []]);
        _divisionService.Setup(d => d.ProposeAsync(_series.Id, It.IsAny<HeatDivisionChoices>()))
            .ReturnsAsync(Plan(HeatDivisionKind.AfterRunOn, raceSetId, ["11", "22"], ["33", "44"]));

        var model = await _service.GetAsync(ClubInitials, _series.Id, new HeatDivisionQuery());

        Assert.False(model.ShowsSaved);
        Assert.Equal(new[] { "11 · Skipper 11", "22 · Skipper 22" }, Labels(model.Heats[0].Boats));
    }

    [Fact]
    public async Task GetAsync_NotHms_Problem()
    {
        _scoringService.Setup(s => s.GetScoringSystemFromCacheAsync(It.IsAny<Series>()))
            .ReturnsAsync(new ScoringSystem { CalculatorType = ScoringCalculatorType.AppendixA });

        var model = await _service.GetAsync(ClubInitials, _series.Id, new HeatDivisionQuery());

        Assert.Equal("This series' scoring system doesn't divide the fleet into heats.", model.Problem);
        _divisionService.Verify(d => d.ProposeAsync(It.IsAny<Guid>(), It.IsAny<HeatDivisionChoices>()), Times.Never);
    }

    [Fact]
    public async Task GetAsync_OtherClubsSeries_Null()
    {
        _clubService.Setup(c => c.GetClubId("OTHER")).ReturnsAsync(Guid.NewGuid());

        Assert.Null(await _service.GetAsync("OTHER", _series.Id, new HeatDivisionQuery()));
    }

    [Fact]
    public async Task ConfirmAsync_MovedBoats_StoredAndRescored()
    {
        HeatDivisionConfirmation stored = null;
        _divisionService.Setup(d => d.ProposeAsync(_series.Id, It.IsAny<HeatDivisionChoices>()))
            .ReturnsAsync(Plan(HeatDivisionKind.AfterRunOn, ["11", "22"], ["33", "44"]));
        _divisionService.Setup(d => d.ConfirmAsync(_series.Id, It.IsAny<HeatDivisionConfirmation>(), "Pat"))
            .Callback<Guid, HeatDivisionConfirmation, string>((_, c, _) => stored = c)
            .ReturnsAsync(Guid.NewGuid());

        var number = await _service.ConfirmAsync(ClubInitials, _series.Id, new HeatDivisionForm
        {
            Placement = [$"0:{Id("11")}", $"1:{Id("22")}", $"0:{Id("33")}", $"W:{Id("44")}", ""]
        }, "Pat");

        Assert.Equal(3, number);
        Assert.Equal(2, stored.Heats.Count);
        Assert.Equal(new[] { Id("11"), Id("33") }, stored.Heats[0]);
        Assert.Equal(new[] { Id("22") }, stored.Heats[1]);
        Assert.Equal(new[] { Id("44") }, stored.Withdrawn);
        Assert.Equal(HmsSchedule.B4, stored.Schedule);
        Assert.Equal("Race", stored.RaceSetLabel);
        _seriesService.Verify(s => s.UpdateSeriesResults(_series.Id, "Pat", It.IsAny<bool>()), Times.Once);
    }

    [Fact]
    public async Task ConfirmAsync_LateEntryFromTheFleet_Stored()
    {
        HeatDivisionConfirmation stored = null;
        _divisionService.Setup(d => d.ProposeAsync(_series.Id, It.IsAny<HeatDivisionChoices>()))
            .ReturnsAsync(Plan(HeatDivisionKind.AfterRunOn, ["11", "22"], ["33", "44"]));
        _divisionService.Setup(d => d.ConfirmAsync(_series.Id, It.IsAny<HeatDivisionConfirmation>(), "Pat"))
            .Callback<Guid, HeatDivisionConfirmation, string>((_, c, _) => stored = c)
            .ReturnsAsync(Guid.NewGuid());
        var late = new Competitor { Id = Guid.NewGuid(), SailNumber = "05" };
        _competitorService.Setup(c => c.GetCompetitorsAsync(_clubId, _fleetId, false))
            .ReturnsAsync(new List<Competitor> { late });

        await _service.ConfirmAsync(ClubInitials, _series.Id, new HeatDivisionForm
        {
            Placement = [$"0:{Id("11")}", $"0:{late.Id}"]
        }, "Pat");

        Assert.Equal(new[] { Id("11"), late.Id }, stored.Heats[0]);
    }

    // Only the fleet's boats can be posted, so no typed text becomes a boat.
    [Theory]
    [InlineData("unknown")]
    [InlineData("77")]
    [InlineData("0:not-a-guid")]
    public async Task ConfirmAsync_NotAFleetBoat_RefusedAndNothingStored(string placement)
    {
        _divisionService.Setup(d => d.ProposeAsync(_series.Id, It.IsAny<HeatDivisionChoices>()))
            .ReturnsAsync(Plan(HeatDivisionKind.AfterRunOn, ["11", "22"], ["33", "44"]));
        var value = placement == "unknown" ? $"0:{Guid.NewGuid()}" : placement;

        var ex = await Assert.ThrowsAsync<RaceSetRuleException>(() => _service.ConfirmAsync(ClubInitials, _series.Id,
            new HeatDivisionForm { Placement = [$"0:{Id("11")}", value] }, "Pat"));

        Assert.Equal("A boat in the list isn't in the fleet. Reload the page and try again.", ex.Message);
        _divisionService.Verify(d => d.ConfirmAsync(It.IsAny<Guid>(), It.IsAny<HeatDivisionConfirmation>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task ConfirmAsync_RaceBeforeUnfinished_Refused()
    {
        _divisionService.Setup(d => d.ProposeAsync(_series.Id, It.IsAny<HeatDivisionChoices>()))
            .ReturnsAsync(new HeatDivisionPlan { FromRaceSetId = Guid.NewGuid(), Problem = "Race 2 has heats with no results yet." });

        var ex = await Assert.ThrowsAsync<RaceSetRuleException>(() => _service.ConfirmAsync(ClubInitials, _series.Id,
            new HeatDivisionForm { Placement = [$"0:{Id("11")}"] }, "Pat"));

        Assert.Equal("Race 2 has heats with no results yet.", ex.Message);
    }
}
