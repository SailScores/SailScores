using Microsoft.EntityFrameworkCore;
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

public class RaceSetServiceTests
{
    private readonly ISailScoresContext _context;
    private readonly RaceSetService _service;
    private readonly Db.Series _series;
    private readonly Db.Race _heatA;
    private readonly Db.Race _heatB;

    public RaceSetServiceTests()
    {
        _context = InMemoryContextBuilder.GetContext();
        _service = new RaceSetService(_context, MapperBuilder.GetSailScoresMapper());
        _series = _context.Series.Single(s => s.UrlName == "SeriesOne");
        _heatA = _context.Races.Single(r => r.SeriesRaces.Any(sr => sr.SeriesId == _series.Id));
        _heatB = AddRaceToSeries(_series);
    }

    private Db.Race AddRaceToSeries(Db.Series series)
    {
        var race = new Db.Race
        {
            Id = Guid.NewGuid(),
            ClubId = series.ClubId,
            Date = DateTime.Today,
            SeriesRaces = new List<Db.SeriesRace> { new() { SeriesId = series.Id } }
        };
        _context.Races.Add(race);
        _context.SaveChanges();
        return race;
    }

    private Task<Guid> CreateRaceSet(string name = null, int? promoteCount = null) =>
        _service.SaveAsync(new RaceSet
        {
            SeriesId = _series.Id,
            Name = name,
            Settings = new RaceSetSettings { PromoteCount = promoteCount },
            UpdatedBy = "tester"
        });

    [Fact]
    public async Task SaveAsync_NewRaceSets_NumberedInOrderWithSeriesClub()
    {
        var firstId = await CreateRaceSet();
        var secondId = await CreateRaceSet();

        var first = await _context.RaceSets.SingleAsync(rs => rs.Id == firstId, TestContext.Current.CancellationToken);
        var second = await _context.RaceSets.SingleAsync(rs => rs.Id == secondId, TestContext.Current.CancellationToken);
        Assert.Equal(1, first.Number);
        Assert.Equal(2, second.Number);
        Assert.Equal(_series.ClubId, first.ClubId);
        Assert.Equal("tester", first.UpdatedBy);
    }

    [Fact]
    public async Task SaveAsync_Settings_RoundTripThroughJson()
    {
        var id = await CreateRaceSet(promoteCount: 6);

        Assert.Equal("{\"PromoteCount\":6,\"HeatScoring\":\"Separately\"}",
            (await _context.RaceSets.SingleAsync(rs => rs.Id == id, TestContext.Current.CancellationToken)).Settings);
        Assert.Equal(6, (await _service.GetRaceSetAsync(id)).Settings.PromoteCount);
    }

    [Fact]
    public async Task SaveAsync_NewRaceSets_FirstSeparatelyLaterRunOn()
    {
        var firstId = await CreateRaceSet();
        var secondId = await CreateRaceSet();

        Assert.Equal(HeatScoring.Separately, (await _service.GetRaceSetAsync(firstId)).Settings.HeatScoring);
        Assert.Equal(HeatScoring.RunOn, (await _service.GetRaceSetAsync(secondId)).Settings.HeatScoring);
        Assert.Null((await _service.GetRaceSetAsync(firstId)).Settings.PromoteCount);
    }

    [Fact]
    public async Task SaveAsync_NewRaceSetWithHeatScoring_KeepsIt()
    {
        var id = await _service.SaveAsync(new RaceSet
        {
            SeriesId = _series.Id,
            Settings = new RaceSetSettings { HeatScoring = HeatScoring.RunOn }
        });

        Assert.Equal(HeatScoring.RunOn, (await _service.GetRaceSetAsync(id)).Settings.HeatScoring);
    }

    [Fact]
    public async Task SaveAsync_ExistingWithoutHeatScoring_KeepsStoredValue()
    {
        var id = await CreateRaceSet();

        await _service.SaveAsync(new RaceSet { Id = id, SeriesId = _series.Id, Settings = new RaceSetSettings() });

        Assert.Equal(HeatScoring.Separately, (await _service.GetRaceSetAsync(id)).Settings.HeatScoring);
    }

    [Fact]
    public async Task SaveAsync_ExistingWithHeatScoring_ChangesIt()
    {
        var id = await CreateRaceSet();

        await _service.SaveAsync(new RaceSet
        {
            Id = id,
            SeriesId = _series.Id,
            Settings = new RaceSetSettings { HeatScoring = HeatScoring.RunOn }
        });

        Assert.Equal(HeatScoring.RunOn, (await _service.GetRaceSetAsync(id)).Settings.HeatScoring);
    }

    [Fact]
    public async Task SaveAsync_Existing_UpdatesNameAndSettingsNotNumber()
    {
        var id = await CreateRaceSet("Race 1", 4);

        await _service.SaveAsync(new RaceSet
        {
            Id = id,
            SeriesId = _series.Id,
            Number = 9,
            Name = "  Race One ",
            Settings = new RaceSetSettings { PromoteCount = 3 }
        });

        var saved = await _service.GetRaceSetAsync(id);
        Assert.Equal("Race One", saved.Name);
        Assert.Equal(3, saved.Settings.PromoteCount);
        Assert.Equal(1, saved.Number);
    }

    [Fact]
    public async Task SaveAsync_UnknownSeries_Throws()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _service.SaveAsync(new RaceSet { SeriesId = Guid.NewGuid() }));
    }

    [Fact]
    public async Task SetRaceStartAsync_TwoHeats_ListedByRankWithScores()
    {
        var id = await CreateRaceSet();

        await _service.SetRaceStartAsync(_heatB.Id, id, "B", 2);
        await _service.SetRaceStartAsync(_heatA.Id, id, " A ", 1);

        var raceSet = await _service.GetRaceSetAsync(id);
        Assert.Equal(new[] { _heatA.Id, _heatB.Id }, raceSet.Races.Select(r => r.Id));
        Assert.Equal(new[] { "A", "B" }, raceSet.Races.Select(r => r.StartName));
        Assert.Equal(new int?[] { 1, 2 }, raceSet.Races.Select(r => r.StartRank));
        Assert.All(raceSet.Races, r => Assert.Equal(id, r.RaceSetId));
        Assert.Single(raceSet.Races[0].Scores);
    }

    [Fact]
    public async Task GetRaceSetsAsync_ListsSeriesRaceSetsByNumber()
    {
        var first = await CreateRaceSet("Race 1");
        var second = await CreateRaceSet("Race 2");
        await _service.SetRaceStartAsync(_heatA.Id, second, "A", 1);

        var raceSets = await _service.GetRaceSetsAsync(_series.Id);

        Assert.Equal(new[] { first, second }, raceSets.Select(rs => rs.Id));
        Assert.Empty(raceSets[0].Races);
        Assert.Equal(_heatA.Id, Assert.Single(raceSets[1].Races).Id);
    }

    [Fact]
    public async Task SetRaceStartAsync_RaceNotInSeries_Throws()
    {
        var id = await CreateRaceSet();
        var otherSeries = _context.Series.Single(s => s.Name == "Regatta Series");
        var otherRace = AddRaceToSeries(otherSeries);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _service.SetRaceStartAsync(otherRace.Id, id, "A", 1));
    }

    [Theory]
    [InlineData("a", 3)]
    [InlineData("C", 1)]
    public async Task SetRaceStartAsync_NameOrOrderUsed_Throws(string name, int order)
    {
        var id = await CreateRaceSet();
        await _service.SetRaceStartAsync(_heatA.Id, id, "A", 1);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _service.SetRaceStartAsync(_heatB.Id, id, name, order));
    }

    [Theory]
    [InlineData("", 1)]
    [InlineData("   ", 1)]
    [InlineData("ABCDEFGHIJKLMNOPQRSTU", 1)]
    [InlineData("A", 0)]
    [InlineData("A", null)]
    public async Task SetRaceStartAsync_BadNameOrOrder_Throws(string name, int? order)
    {
        var id = await CreateRaceSet();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _service.SetRaceStartAsync(_heatA.Id, id, name, order));
    }

    [Fact]
    public async Task SetRaceStartAsync_SameRaceAgain_KeepsNameAndOrder()
    {
        var id = await CreateRaceSet();
        await _service.SetRaceStartAsync(_heatA.Id, id, "A", 1);

        await _service.SetRaceStartAsync(_heatA.Id, id, "A", 1);

        Assert.Equal("A", (await _context.Races.SingleAsync(r => r.Id == _heatA.Id, TestContext.Current.CancellationToken)).StartName);
    }

    [Fact]
    public async Task SetRaceStartAsync_NullRaceSet_MakesOrdinaryRace()
    {
        var id = await CreateRaceSet();
        await _service.SetRaceStartAsync(_heatA.Id, id, "A", 1);

        await _service.SetRaceStartAsync(_heatA.Id, null, null, null);

        var race = await _context.Races.SingleAsync(r => r.Id == _heatA.Id, TestContext.Current.CancellationToken);
        Assert.Null(race.RaceSetId);
        Assert.Null(race.StartName);
        Assert.Null(race.StartRank);
    }

    [Fact]
    public async Task DeleteAsync_KeepsRacesInSeriesAndRenumbersLaterRaceSets()
    {
        var first = await CreateRaceSet();
        var second = await CreateRaceSet();
        var third = await CreateRaceSet();
        await _service.SetRaceStartAsync(_heatA.Id, second, "A", 1);

        await _service.DeleteAsync(second);

        Assert.False(await _context.RaceSets.AnyAsync(rs => rs.Id == second, TestContext.Current.CancellationToken));
        Assert.Equal(2, (await _context.RaceSets.SingleAsync(rs => rs.Id == third, TestContext.Current.CancellationToken)).Number);
        Assert.Equal(1, (await _context.RaceSets.SingleAsync(rs => rs.Id == first, TestContext.Current.CancellationToken)).Number);
        var race = await _context.Races.Include(r => r.SeriesRaces)
            .SingleAsync(r => r.Id == _heatA.Id, TestContext.Current.CancellationToken);
        Assert.Null(race.RaceSetId);
        Assert.Null(race.StartName);
        Assert.Contains(race.SeriesRaces, sr => sr.SeriesId == _series.Id);
    }

    [Fact]
    public async Task CreateWithStartsAsync_ThreeStarts_ScheduledHeatsInTheSeriesLowestOrderedFirst()
    {
        var fleet = _context.Fleets.First();
        var date = new DateTime(2026, 6, 6);

        var id = await _service.CreateWithStartsAsync(_series.Id, 3, fleet.Id, date, "Race", "Heat", "tester");

        var raceSet = await _service.GetRaceSetAsync(id);
        Assert.Equal(1, raceSet.Number);
        Assert.Equal(HeatScoring.Separately, raceSet.Settings.HeatScoring);
        Assert.Equal(new[] { "A", "B", "C" }, raceSet.Races.Select(r => r.StartName));
        Assert.Equal(new int?[] { 1, 2, 3 }, raceSet.Races.Select(r => r.StartRank));
        Assert.Equal(new[] { "Race 1 Heat A", "Race 1 Heat B", "Race 1 Heat C" }, raceSet.Races.Select(r => r.Name));
        Assert.All(raceSet.Races, r =>
        {
            Assert.Equal(SailScores.Api.Enumerations.RaceState.Scheduled, r.State);
            Assert.Equal(date, r.Date);
            Assert.Equal(fleet.Id, r.Fleet.Id);
        });
        // Heat C sails first.
        Assert.True(raceSet.Races[2].Order < raceSet.Races[1].Order);
        Assert.True(raceSet.Races[1].Order < raceSet.Races[0].Order);
        var raceIds = raceSet.Races.Select(r => r.Id).ToList();
        Assert.Equal(3, await _context.SeriesRaces.CountAsync(
            sr => sr.SeriesId == _series.Id && raceIds.Contains(sr.RaceId), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task CreateWithStartsAsync_SecondRaceSet_RunsOn()
    {
        var fleet = _context.Fleets.First();
        await _service.CreateWithStartsAsync(_series.Id, 2, fleet.Id, DateTime.Today, "Race", "Heat", "tester");

        var id = await _service.CreateWithStartsAsync(_series.Id, 2, fleet.Id, DateTime.Today, "Race", "Heat", "tester");

        var raceSet = await _service.GetRaceSetAsync(id);
        Assert.Equal(2, raceSet.Number);
        Assert.Equal(HeatScoring.RunOn, raceSet.Settings.HeatScoring);
        Assert.Equal("Race 2 Heat A", raceSet.Races[0].Name);
    }

    [Fact]
    public async Task CreateWithStartsAsync_NoStarts_Refused()
    {
        await Assert.ThrowsAsync<RaceSetRuleException>(() => _service.CreateWithStartsAsync(
            _series.Id, 0, _context.Fleets.First().Id, DateTime.Today, "Race", "Heat", "tester"));
        Assert.False(await _context.RaceSets.AnyAsync(TestContext.Current.CancellationToken));
    }

    private static readonly RaceSetSettings Qualifying = new() { HeatScoring = HeatScoring.Separately, Stage = RaceSetStage.Qualifying };
    private static readonly RaceSetSettings Final = new() { HeatScoring = HeatScoring.Separately, Stage = RaceSetStage.Final };

    private static List<RaceSetStart> Starts(params string[] names) =>
        names.Select((name, i) => new RaceSetStart(name, i + 1)).ToList();

    [Fact]
    public async Task CreateWithStartsAsync_NamedStartsAndStage_NamedAndKept()
    {
        var fleet = _context.Fleets.First();

        var id = await _service.CreateWithStartsAsync(_series.Id, Starts("1", "2"), fleet.Id, DateTime.Today,
            Qualifying, "Race", "Heat", "tester");

        var raceSet = await _service.GetRaceSetAsync(id);
        Assert.Equal(RaceSetStage.Qualifying, raceSet.Settings.Stage);
        Assert.Equal(HeatScoring.Separately, raceSet.Settings.HeatScoring);
        Assert.Equal(new[] { "Race 1 Heat 1", "Race 1 Heat 2" }, raceSet.Races.Select(r => r.Name));
    }

    [Fact]
    public async Task CreateWithStartsAsync_FinalsRaceSets_NamedFinalAndFleet()
    {
        var fleet = _context.Fleets.First();
        await _service.CreateWithStartsAsync(_series.Id, Starts("1", "2"), fleet.Id, DateTime.Today,
            Qualifying, "Race", "Heat", "tester");
        await _service.CreateWithStartsAsync(_series.Id, Starts("Gold", "Silver"), fleet.Id, DateTime.Today,
            Final, "Race", "Heat", "tester");

        var id = await _service.CreateWithStartsAsync(_series.Id, new List<RaceSetStart> { new("Gold", 1) },
            fleet.Id, DateTime.Today, Final, "Race", "Heat", "tester");

        var raceSet = await _service.GetRaceSetAsync(id);
        Assert.Equal(3, raceSet.Number);
        Assert.True(raceSet.Settings.IsFinal);
        Assert.Equal("Final 2 Gold", Assert.Single(raceSet.Races).Name);
    }

    [Fact]
    public async Task CreateWithStartsAsync_DuplicateStartNames_Refused()
    {
        await Assert.ThrowsAsync<RaceSetRuleException>(() => _service.CreateWithStartsAsync(_series.Id,
            new List<RaceSetStart> { new("Gold", 1), new("gold", 2) }, _context.Fleets.First().Id, DateTime.Today,
            Final, "Race", "Heat", "tester"));
        Assert.False(await _context.RaceSets.AnyAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task SaveAsync_ExistingWithoutStage_KeepsStoredStage()
    {
        var id = await _service.SaveAsync(new RaceSet { SeriesId = _series.Id, Settings = Final });

        await _service.SaveAsync(new RaceSet { Id = id, SeriesId = _series.Id, Settings = new RaceSetSettings { PromoteCount = 3 } });

        Assert.True((await _service.GetRaceSetAsync(id)).Settings.IsFinal);
    }

    [Fact]
    public async Task AddStartAsync_NumberedHeats_AddsTheNextNumber()
    {
        var fleet = _context.Fleets.First();
        var id = await _service.CreateWithStartsAsync(_series.Id, Starts("1", "2"), fleet.Id, DateTime.Today,
            Qualifying, "Race", "Heat", "tester");

        var raceId = await _service.AddStartAsync(id, "Race", "Heat", "tester");

        var added = (await _service.GetRaceSetAsync(id)).Races.Single(r => r.Id == raceId);
        Assert.Equal("3", added.StartName);
        Assert.Equal("Race 1 Heat 3", added.Name);
    }

    [Fact]
    public async Task AddStartAsync_FinalsRaceSet_Refused()
    {
        var id = await _service.CreateWithStartsAsync(_series.Id, Starts("Gold", "Silver"), _context.Fleets.First().Id,
            DateTime.Today, Final, "Race", "Heat", "tester");

        await Assert.ThrowsAsync<RaceSetRuleException>(() => _service.AddStartAsync(id, "Race", "Heat", "tester"));
    }

    [Fact]
    public async Task AddStartAsync_AddsTheNextLetterBelowTheLowest()
    {
        var fleet = _context.Fleets.First();
        var id = await _service.CreateWithStartsAsync(_series.Id, 2, fleet.Id, new DateTime(2026, 6, 6), "Race", "Heat", "tester");

        var raceId = await _service.AddStartAsync(id, "Race", "Heat", "tester");

        var raceSet = await _service.GetRaceSetAsync(id);
        var added = raceSet.Races.Single(r => r.Id == raceId);
        Assert.Equal("C", added.StartName);
        Assert.Equal(3, added.StartRank);
        Assert.Equal("Race 1 Heat C", added.Name);
        Assert.Equal(new DateTime(2026, 6, 6), added.Date);
    }

    [Fact]
    public async Task DeleteWithStartsAsync_NoResults_DeletesTheRaceSetAndItsStarts()
    {
        var id = await _service.CreateWithStartsAsync(_series.Id, 2, _context.Fleets.First().Id, DateTime.Today, "Race", "Heat", "tester");

        await _service.DeleteWithStartsAsync(id);

        Assert.False(await _context.RaceSets.AnyAsync(rs => rs.Id == id, TestContext.Current.CancellationToken));
        Assert.False(await _context.Races.AnyAsync(r => r.RaceSetId == id, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task DeleteWithStartsAsync_StartHasResults_Refused()
    {
        var id = await _service.CreateWithStartsAsync(_series.Id, 2, _context.Fleets.First().Id, DateTime.Today, "Race", "Heat", "tester");
        var heat = await _context.Races.FirstAsync(r => r.RaceSetId == id, TestContext.Current.CancellationToken);
        _context.Scores.Add(new Db.Score
        {
            Id = Guid.NewGuid(), RaceId = heat.Id, CompetitorId = _context.Competitors.First().Id, Place = 1
        });
        await _context.SaveChangesAsync(TestContext.Current.CancellationToken);

        await Assert.ThrowsAsync<RaceSetRuleException>(() => _service.DeleteWithStartsAsync(id));

        Assert.True(await _context.RaceSets.AnyAsync(rs => rs.Id == id, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task GetRaceSetAsync_Unknown_ReturnsNull()
    {
        Assert.Null(await _service.GetRaceSetAsync(Guid.NewGuid()));
    }
    [Fact]
    public async Task ResizeStartsAsync_GrowAndShrink_StartsFollow()
    {
        var fleet = _context.Fleets.First();
        var id = await _service.CreateWithStartsAsync(_series.Id, 2, fleet.Id, DateTime.Today, "Race", "Heat", "tester");

        await _service.ResizeStartsAsync(id, 4, "Race", "Heat", "tester");
        Assert.Equal(new[] { "A", "B", "C", "D" }, (await _service.GetRaceSetAsync(id)).Races.Select(r => r.StartName));

        await _service.ResizeStartsAsync(id, 1, "Race", "Heat", "tester");
        var raceSet = await _service.GetRaceSetAsync(id);
        Assert.Equal(new[] { "A" }, raceSet.Races.Select(r => r.StartName));
        Assert.Equal(1, await _context.SeriesRaces.CountAsync(sr => sr.Race.RaceSetId == id, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ResizeStartsAsync_StartWithResults_Refused()
    {
        var fleet = _context.Fleets.First();
        var id = await _service.CreateWithStartsAsync(_series.Id, 2, fleet.Id, DateTime.Today, "Race", "Heat", "tester");
        var heat = (await _service.GetRaceSetAsync(id)).Races[0];
        _context.Scores.Add(new Db.Score { Id = Guid.NewGuid(), RaceId = heat.Id, CompetitorId = _context.Competitors.First().Id, Place = 1 });
        await _context.SaveChangesAsync(TestContext.Current.CancellationToken);

        await Assert.ThrowsAsync<RaceSetRuleException>(() => _service.ResizeStartsAsync(id, 3, "Race", "Heat", "tester"));
    }

    [Fact]
    public async Task SetEntriesAsync_ThenGet_InOrderByRace()
    {
        var fleet = _context.Fleets.First();
        var id = await _service.CreateWithStartsAsync(_series.Id, 2, fleet.Id, DateTime.Today, "Race", "Heat", "tester");
        var heats = (await _service.GetRaceSetAsync(id)).Races;
        var boats = _context.Competitors.Take(2).Select(c => c.Id).ToList();

        await _service.SetEntriesAsync(id, new[]
        {
            new RaceEntry { RaceId = heats[0].Id, CompetitorId = boats[1], Order = 2, Reason = SailScores.Api.Enumerations.RaceEntryReason.Divided },
            new RaceEntry { RaceId = heats[0].Id, CompetitorId = boats[0], Order = 1, Reason = SailScores.Api.Enumerations.RaceEntryReason.Divided }
        });

        var entries = await _service.GetEntriesAsync(heats.Select(h => h.Id));
        Assert.Equal(boats, entries[heats[0].Id].Select(e => e.CompetitorId));
        Assert.False(entries.ContainsKey(heats[1].Id));
    }

    [Fact]
    public async Task DeleteWithStartsAsync_WithEntries_RemovesThem()
    {
        var fleet = _context.Fleets.First();
        var id = await _service.CreateWithStartsAsync(_series.Id, 1, fleet.Id, DateTime.Today, "Race", "Heat", "tester");
        var heat = (await _service.GetRaceSetAsync(id)).Races[0];
        await _service.SetEntriesAsync(id, new[]
        {
            new RaceEntry { RaceId = heat.Id, CompetitorId = _context.Competitors.First().Id, Order = 1 }
        });

        await _service.DeleteWithStartsAsync(id);

        Assert.False(await _context.RaceEntries.AnyAsync(e => e.RaceId == heat.Id, TestContext.Current.CancellationToken));
    }

    // Only the RaceSet's Preliminary starts become Raced; other states, and races outside it, stay.
    [Fact]
    public async Task MakeFinalAsync_PreliminaryStartsOnly()
    {
        var id = await CreateRaceSet();
        await _service.SetRaceStartAsync(_heatA.Id, id, "A", 1);
        await _service.SetRaceStartAsync(_heatB.Id, id, "B", 2);
        var heatC = AddRaceToSeries(_series);
        await _service.SetRaceStartAsync(heatC.Id, id, "C", 3);
        var outside = AddRaceToSeries(_series);
        _heatA.State = Api.Enumerations.RaceState.Preliminary;
        _heatB.State = Api.Enumerations.RaceState.Abandoned;
        heatC.State = Api.Enumerations.RaceState.Preliminary;
        outside.State = Api.Enumerations.RaceState.Preliminary;
        _context.SaveChanges();

        var changed = await _service.MakeFinalAsync(id, "scorer");

        Assert.Equal(2, changed);
        Assert.Equal(Api.Enumerations.RaceState.Raced, _context.Races.Single(r => r.Id == _heatA.Id).State);
        Assert.Equal("scorer", _context.Races.Single(r => r.Id == _heatA.Id).UpdatedBy);
        Assert.Equal(Api.Enumerations.RaceState.Raced, _context.Races.Single(r => r.Id == heatC.Id).State);
        Assert.Equal(Api.Enumerations.RaceState.Abandoned, _context.Races.Single(r => r.Id == _heatB.Id).State);
        Assert.Equal(Api.Enumerations.RaceState.Preliminary, _context.Races.Single(r => r.Id == outside.Id).State);
    }
}
