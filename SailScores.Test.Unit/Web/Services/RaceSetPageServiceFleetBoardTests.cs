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

// The public fleet board (decided 2026-11-21).
public class RaceSetPageServiceFleetBoardTests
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
    private readonly Dictionary<string, Guid> _boats = new();
    private readonly Dictionary<Guid, IList<RaceEntry>> _entries = new();

    public RaceSetPageServiceFleetBoardTests()
    {
        _series = new Series
        {
            Id = Guid.NewGuid(), ClubId = _clubId, Name = "Nationals", UrlName = "nationals",
            Season = new Season { UrlName = "2026" }, Type = SeriesType.Regatta
        };
        _clubService.Setup(c => c.GetClubId(ClubInitials)).ReturnsAsync(_clubId);
        _seriesService.Setup(s => s.GetOneSeriesAsync(_series.Id)).ReturnsAsync(_series);
        _scoringService.Setup(s => s.GetScoringSystemFromCacheAsync(It.IsAny<Series>()))
            .ReturnsAsync(new ScoringSystem
            {
                CalculatorType = ScoringCalculatorType.Hms2022,
                EffectiveSettings = new ScoringSystemSettings { PromoteCount = 2 }
            });
        _raceSetService.Setup(s => s.GetEntriesAsync(It.IsAny<IEnumerable<Guid>>())).ReturnsAsync(_entries);
        _competitorService.Setup(c => c.GetCompetitorsAsync(_clubId, null, true))
            .ReturnsAsync(() => _boats.Select(kv => new Competitor { Id = kv.Value, SailNumber = kv.Key, Name = kv.Key }).ToList());
        _service = new RaceSetPageService(_clubService.Object, _seriesService.Object, _raceSetService.Object,
            _scoringService.Object, _competitorService.Object, _regattaService.Object);
    }

    private Guid Boat(string sail)
    {
        if (!_boats.TryGetValue(sail, out var id))
        {
            id = Guid.NewGuid();
            _boats[sail] = id;
        }
        return id;
    }

    // "a:1 b:2 c:DNF", or "" for a heat still to sail.
    private Race Heat(string name, int rank, string results, params string[] scheduled)
    {
        var heat = new Race
        {
            Id = Guid.NewGuid(), StartName = name, StartRank = rank,
            State = results.Length == 0 ? RaceState.Scheduled : RaceState.Raced,
            Scores = results.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(r =>
            {
                var p = r.Split(':');
                var place = int.TryParse(p[1], out var n) ? n : (int?)null;
                return new Score { CompetitorId = Boat(p[0]), Place = place, Code = place == null ? p[1] : null };
            }).ToList()
        };
        if (scheduled.Length > 0)
        {
            _entries[heat.Id] = scheduled.Select((s, i) => new RaceEntry
            {
                RaceId = heat.Id,
                CompetitorId = Boat(s.TrimStart('-')),
                Order = i + 1,
                Reason = s.StartsWith('-') ? RaceEntryReason.Withdrawn : RaceEntryReason.Divided
            }).ToList();
        }
        return heat;
    }

    private void RaceSets(params RaceSet[] raceSets) =>
        _raceSetService.Setup(s => s.GetRaceSetsAsync(_series.Id)).ReturnsAsync(raceSets.ToList());

    private RaceSet RaceSet(int number, HeatScoring scoring, params Race[] heats) => new()
    {
        Id = Guid.NewGuid(), ClubId = _clubId, SeriesId = _series.Id, Number = number,
        Settings = new RaceSetSettings { HeatScoring = scoring }, Races = heats.ToList()
    };

    [Fact]
    public async Task GetFleetBoardAsync_LowerHeatFinished_TopFinishersMoveUpIntoTheHeatAbove()
    {
        RaceSets(
            RaceSet(1, HeatScoring.Separately, Heat("A", 1, "x:1"), Heat("B", 2, "y:1")),
            RaceSet(2, HeatScoring.RunOn,
                Heat("A", 1, "", "a1", "a2"),
                Heat("B", 2, "b1:1 b2:2 b3:3 w:WDN", "b1", "b2", "b3", "-w")));

        var model = await _service.GetFleetBoardAsync(ClubInitials, _series.Id);

        Assert.Equal(2, model.Number);
        Assert.Equal(1, model.PreviousNumber);
        Assert.False(model.Finished);
        Assert.Equal(new[] { "B", "A" }, model.Heats.Select(h => h.StartName));
        var a = model.Heats[1];
        Assert.Equal(FleetBoardHeatStatus.Sailing, a.Status);
        Assert.Equal(new[] { "b1", "b2", "a1", "a2" }, a.Boats.Select(b => b.SailNumber));
        Assert.Equal(new[] { true, true, false, false }, a.Boats.Select(b => b.FromBelow));
        var b = model.Heats[0];
        Assert.Equal(FleetBoardHeatStatus.Finished, b.Status);
        Assert.Equal(new[] { "b1", "b2" }, b.Boats.Where(x => x.MovesUp).Select(x => x.SailNumber));
        Assert.Equal(new[] { "w" }, model.Withdrawn);
    }

    [Fact]
    public async Task GetFleetBoardAsync_LowerHeatToSail_CountsTheBoatsToMoveUp()
    {
        RaceSets(RaceSet(1, HeatScoring.RunOn, Heat("A", 1, "", "a1"), Heat("B", 2, "", "b1", "b2", "b3")));

        var model = await _service.GetFleetBoardAsync(ClubInitials, _series.Id);

        Assert.Equal(FleetBoardHeatStatus.Sailing, model.Heats[0].Status);
        Assert.Equal(FleetBoardHeatStatus.ToSail, model.Heats[1].Status);
        Assert.Equal(2, model.Heats[1].PendingFromBelow);
    }

    // Heats in sailing order; the one sailing and the one after it are marked.
    [Fact]
    public async Task GetFleetBoardAsync_ThreeHeats_SailingOrderAndTheHeatAfter()
    {
        RaceSets(RaceSet(1, HeatScoring.RunOn,
            Heat("A", 1, "", "a1"), Heat("B", 2, "", "b1"), Heat("C", 3, "c1:1 c2:2 c3:3")));

        var model = await _service.GetFleetBoardAsync(ClubInitials, _series.Id);

        Assert.Equal(new[] { "C", "B", "A" }, model.Heats.Select(h => h.StartName));
        Assert.Equal(new[] { FleetBoardHeatStatus.Finished, FleetBoardHeatStatus.Sailing, FleetBoardHeatStatus.ToSail },
            model.Heats.Select(h => h.Status));
        Assert.Equal(new[] { false, false, true }, model.Heats.Select(h => h.SailsAfter));
        Assert.False(model.NextRaceAfterSailing);
    }

    // The top heat sailing: the heat after it is the next race's, not divided yet.
    [Fact]
    public async Task GetFleetBoardAsync_TopHeatSailing_NextRaceAfter()
    {
        RaceSets(RaceSet(1, HeatScoring.RunOn, Heat("A", 1, "", "a1"), Heat("B", 2, "b1:1 b2:2 b3:3")));

        var model = await _service.GetFleetBoardAsync(ClubInitials, _series.Id);

        Assert.Equal(FleetBoardHeatStatus.Sailing, model.Heats[1].Status);
        Assert.DoesNotContain(model.Heats, h => h.SailsAfter);
        Assert.True(model.NextRaceAfterSailing);
    }

    [Fact]
    public async Task GetFleetBoardAsync_EveryHeatSailed_FinishedLastRace()
    {
        RaceSets(RaceSet(1, HeatScoring.Separately, Heat("A", 1, "a:1"), Heat("B", 2, "b:1")));

        var model = await _service.GetFleetBoardAsync(ClubInitials, _series.Id);

        Assert.True(model.Finished);
        Assert.Equal(1, model.Number);
    }

    // The version (ETag) doesn't change while the data doesn't, whatever order scores come in.
    [Fact]
    public async Task GetFleetBoardAsync_SameDataInAnotherOrder_SameVersion()
    {
        var heat = Heat("A", 1, "a:1 x:WDN y:WDN");
        RaceSets(RaceSet(1, HeatScoring.RunOn, heat));
        var first = await _service.GetFleetBoardAsync(ClubInitials, _series.Id);
        heat.Scores = heat.Scores.Reverse().ToList();

        var second = await _service.GetFleetBoardAsync(ClubInitials, _series.Id);

        Assert.Equal(first.Version, second.Version);
        heat.Scores[0].Place = 2;
        Assert.NotEqual(first.Version, (await _service.GetFleetBoardAsync(ClubInitials, _series.Id)).Version);
    }

    [Fact]
    public async Task GetFleetBoardAsync_NotAHeatsSeries_Null()
    {
        _scoringService.Setup(s => s.GetScoringSystemFromCacheAsync(It.IsAny<Series>()))
            .ReturnsAsync(new ScoringSystem { CalculatorType = ScoringCalculatorType.AppendixA });

        Assert.Null(await _service.GetFleetBoardAsync(ClubInitials, _series.Id));
    }

    [Fact]
    public async Task GetFleetBoardLinkAsync_HeatToSail_Live()
    {
        RaceSets(RaceSet(1, HeatScoring.RunOn, Heat("A", 1, ""), Heat("B", 2, "b:1")));

        var link = await _service.GetFleetBoardLinkAsync(ClubInitials, _series);

        Assert.True(link.IsLive);
        Assert.Equal($"/LHYC/RaceSet/Board/{_series.Id}", link.Url);
    }

    [Fact]
    public async Task GetFleetBoardLinkAsync_AllSailedEarlier_NotLive()
    {
        var heat = Heat("A", 1, "a:1");
        heat.Date = DateTime.Today.AddDays(-3);
        RaceSets(RaceSet(1, HeatScoring.RunOn, heat));

        Assert.False((await _service.GetFleetBoardLinkAsync(ClubInitials, _series)).IsLive);
    }

    [Fact]
    public async Task GetFleetBoardLinkAsync_NoRaces_Null()
    {
        RaceSets();

        Assert.Null(await _service.GetFleetBoardLinkAsync(ClubInitials, _series));
    }
}
