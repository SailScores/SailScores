using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;
using SailScores.Api.Enumerations;
using SailScores.Core.JobQueue;
using SailScores.Core.Services;
using SailScores.Database;
using SailScores.Test.Unit.Utilities;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Xunit;
using Db = SailScores.Database.Entities;

namespace SailScores.Test.Unit.Core.Services
{
    // #517: the race whose boats a race form marks, from the same fleet and day.
    public class RaceServiceSameDayRaceTests
    {
        private static readonly DateTime Day = new DateTime(2026, 7, 4);

        private readonly ISailScoresContext _context;
        private readonly RaceService _service;
        private readonly Guid _clubId;
        private readonly Db.Fleet _fleet;
        private readonly Db.Fleet _otherFleet;

        public RaceServiceSameDayRaceTests()
        {
            _context = InMemoryContextBuilder.GetContext();
            _service = new RaceService(
                _context,
                new Mock<ISeriesService>().Object,
                new Mock<IBackgroundTaskQueue>().Object,
                new Mock<ILogger<IRaceService>>().Object,
                new Mock<IServiceScopeFactory>().Object,
                MapperBuilder.GetSailScoresMapper());
            _clubId = _context.Clubs.First().Id;
            _fleet = _context.Fleets.First(f => f.Name == "The Fleet");
            _otherFleet = _context.Fleets.First(f => f.Name == "A competitor fleet");
        }

        [Fact]
        public async Task GetSameDayRaceAsync_NewRace_ReturnsDaysLastRace()
        {
            AddRace(1);
            var last = AddRace(2);

            var result = await _service.GetSameDayRaceAsync(_clubId, _fleet.Id, Day, null);

            Assert.Equal(last.Id, result.Id);
            Assert.Equal(2, result.Order);
        }

        [Fact]
        public async Task GetSameDayRaceAsync_ScoreCodes_LeavesOutOnlyDnc()
        {
            var finisher = Guid.NewGuid();
            var didNotFinish = Guid.NewGuid();
            var volunteer = Guid.NewGuid();
            var race = AddRace(1, boats: new[] { finisher });
            race.Scores.Add(new Db.Score { CompetitorId = didNotFinish, Code = "DNF" });
            race.Scores.Add(new Db.Score { CompetitorId = volunteer, Code = "RC" });
            race.Scores.Add(new Db.Score { CompetitorId = Guid.NewGuid(), Code = "dnc" });
            _context.SaveChanges();

            var result = await _service.GetSameDayRaceAsync(_clubId, _fleet.Id, Day, null);

            Assert.Equal(
                new[] { finisher, didNotFinish, volunteer }.OrderBy(id => id),
                result.CompetitorIds.OrderBy(id => id));
        }

        [Theory]
        [InlineData(RaceState.Scheduled)]
        [InlineData(RaceState.Abandoned)]
        public async Task GetSameDayRaceAsync_LastRaceNotSailed_ReturnsSailedRace(RaceState state)
        {
            var sailed = AddRace(1);
            AddRace(2, state);

            var result = await _service.GetSameDayRaceAsync(_clubId, _fleet.Id, Day, null);

            Assert.Equal(sailed.Id, result.Id);
        }

        [Theory]
        [InlineData(null)]
        [InlineData(RaceState.Raced)]
        [InlineData(RaceState.Preliminary)]
        public async Task GetSameDayRaceAsync_SailedState_Counts(RaceState? state)
        {
            AddRace(1);
            var last = AddRace(2, state);

            var result = await _service.GetSameDayRaceAsync(_clubId, _fleet.Id, Day, null);

            Assert.Equal(last.Id, result.Id);
        }

        [Fact]
        public async Task GetSameDayRaceAsync_LastRaceOnlyDnc_ReturnsRaceWithResults()
        {
            var sailed = AddRace(1);
            var dncOnly = AddRace(2, boats: Array.Empty<Guid>());
            dncOnly.Scores.Add(new Db.Score { CompetitorId = Guid.NewGuid(), Code = "DNC" });
            _context.SaveChanges();

            var result = await _service.GetSameDayRaceAsync(_clubId, _fleet.Id, Day, null);

            Assert.Equal(sailed.Id, result.Id);
        }

        [Fact]
        public async Task GetSameDayRaceAsync_OtherFleetOrDay_IsIgnored()
        {
            AddRace(1, fleet: _otherFleet);
            AddRace(2, date: Day.AddDays(1));

            var result = await _service.GetSameDayRaceAsync(_clubId, _fleet.Id, Day, null);

            Assert.Null(result);
        }

        [Fact]
        public async Task GetSameDayRaceAsync_EditedRace_ReturnsRaceBefore()
        {
            AddRace(1);
            var before = AddRace(2);
            var edited = AddRace(3);
            AddRace(4);

            var result = await _service.GetSameDayRaceAsync(_clubId, _fleet.Id, Day, null, edited.Id);

            Assert.Equal(before.Id, result.Id);
        }

        [Fact]
        public async Task GetSameDayRaceAsync_EditedFirstRace_ReturnsRaceAfter()
        {
            var edited = AddRace(1);
            var after = AddRace(2);
            AddRace(3);

            var result = await _service.GetSameDayRaceAsync(_clubId, _fleet.Id, Day, null, edited.Id);

            Assert.Equal(after.Id, result.Id);
        }

        [Fact]
        public async Task GetSameDayRaceAsync_EditedRaceWithFormOrder_UsesFormOrder()
        {
            var edited = AddRace(1);
            AddRace(2);
            var before = AddRace(3);

            var result = await _service.GetSameDayRaceAsync(_clubId, _fleet.Id, Day, null, edited.Id, order: 4);

            Assert.Equal(before.Id, result.Id);
        }

        [Fact]
        public async Task GetSameDayRaceAsync_ClubRace_IgnoresRegattaRaces()
        {
            var club = AddRace(1);
            AddRace(2, regatta: _context.Regattas.First());

            var result = await _service.GetSameDayRaceAsync(_clubId, _fleet.Id, Day, null);

            Assert.Equal(club.Id, result.Id);
        }

        [Fact]
        public async Task GetSameDayRaceAsync_RegattaRace_UsesOnlyItsRegatta()
        {
            var regatta = _context.Regattas.First();
            var inRegatta = AddRace(1, regatta: regatta);
            AddRace(2);

            var result = await _service.GetSameDayRaceAsync(_clubId, _fleet.Id, Day, regatta.Id);

            Assert.Equal(inRegatta.Id, result.Id);
        }

        [Fact]
        public async Task GetSameDayRaceAsync_NoRaces_ReturnsNull()
        {
            var result = await _service.GetSameDayRaceAsync(_clubId, _fleet.Id, Day, null);

            Assert.Null(result);
        }

        private Db.Race AddRace(
            int order,
            RaceState? state = RaceState.Raced,
            Db.Fleet fleet = null,
            DateTime? date = null,
            Db.Regatta regatta = null,
            IEnumerable<Guid> boats = null)
        {
            var race = new Db.Race
            {
                Id = Guid.NewGuid(),
                ClubId = _clubId,
                Fleet = fleet ?? _fleet,
                Date = date ?? Day,
                Order = order,
                State = state,
                Scores = (boats ?? new[] { Guid.NewGuid() })
                    .Select((id, i) => new Db.Score { CompetitorId = id, Place = i + 1 })
                    .ToList(),
                SeriesRaces = new List<Db.SeriesRace>()
            };
            if (regatta != null)
            {
                var seriesId = _context.Regattas
                    .Where(r => r.Id == regatta.Id)
                    .SelectMany(r => r.RegattaSeries)
                    .Select(rs => rs.SeriesId)
                    .First();
                race.SeriesRaces.Add(new Db.SeriesRace { SeriesId = seriesId });
            }
            _context.Races.Add(race);
            _context.SaveChanges();
            return race;
        }
    }
}
