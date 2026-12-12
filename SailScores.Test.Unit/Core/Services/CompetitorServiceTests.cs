using AutoMapper;
using Microsoft.EntityFrameworkCore;
using Moq;
using SailScores.Core.Model;
using SailScores.Core.Scoring;
using SailScores.Core.Services;
using SailScores.Database;
using System;
using System.Linq;
using System.Threading.Tasks;
using SailScores.Api.Dtos;
using SailScores.Api.Enumerations;
using SailScores.Test.Unit.Utilities;
using Xunit;

namespace SailScores.Test.Unit.Core.Services
{
    public class CompetitorServiceTests
    {
        private readonly CompetitorService _service;
            private readonly Mock<IScoringCalculator> _mockCalculator;
            private readonly Mock<IScoringCalculatorFactory> _mockScoringCalculatorFactory;
            private readonly Mock<IForwarderService> _mockForwarder;
            private readonly Mock<IClubService> _mockClubService;
            private readonly Mock<IConversionService> _mockConversionService;
            private readonly IMapper _mapper;
            private readonly ISailScoresContext _context;
            private readonly Guid _clubId;

            public CompetitorServiceTests()
            {
                _mockCalculator = new Mock<IScoringCalculator>();
                _mockCalculator.Setup(c => c.CalculateResults(It.IsAny<Series>())).Returns(new SeriesResults());
                _mockScoringCalculatorFactory = new Mock<IScoringCalculatorFactory>();
                _mockScoringCalculatorFactory.Setup(f => f.CreateScoringCalculatorAsync(It.IsAny<SailScores.Core.Model.ScoringSystem>()))
                    .ReturnsAsync(_mockCalculator.Object);
                _mockForwarder = new Mock<IForwarderService>();
                _mockClubService = new Mock<IClubService>();
                _mockConversionService = new Mock<IConversionService>();

                _context = Utilities.InMemoryContextBuilder.GetContext();
                _clubId = _context.Clubs.First().Id;
                _mapper = MapperBuilder.GetSailScoresMapper();

                _service = new SailScores.Core.Services.CompetitorService(
                    _context,
                    _mockForwarder.Object,
                    _mapper,
                    _mockClubService.Object,
                    _mockConversionService.Object
                    );
            }

        [Fact]
        public async Task GetIncludeInactive_ReturnsSomeInactive()
        {
            // arrange

            // act
            var result = await _service.GetCompetitorsAsync(
                _clubId,
                null,
                true);

            Assert.True(result.Any(), "No competitors were returned.");
            Assert.True(result.Any(c => !c.IsActive), "No inactive competitors were returned.");
            // assert
        }

        [Fact]
        public async Task GetCompetitors_ReturnsActive()
        {
            // arrange

            // act
            var result = await _service.GetCompetitorsAsync(
                _clubId,
                null,
                false);

            Assert.True(result.Any());
            Assert.True(result.All(c => c.IsActive));
            // assert
        }


        [Fact]
        public async Task SaveAsync_NullCompetitor_throws()
        {
            // arrange

            // act
            Exception ex = await Assert.ThrowsAsync<ArgumentNullException>(() => _service.SaveAsync((Competitor)null));

            Assert.NotNull(ex);
            // assert
        }

        [Fact]
        public async Task SaveAsync_NullCompetitorDto_throws()
        {
            // arrange

            // act
            Exception ex = await Assert.ThrowsAsync<ArgumentNullException>(() => _service.SaveAsync((CompetitorDto)null));

            Assert.NotNull(ex);
            // assert
        }

        [Fact]
        public async Task SaveAsync_NewCompetitor_AddsToDb()
        {
            // arrange
            var sailNumber = "tmpNum";
            var boatClass = await _context.BoatClasses.FirstAsync(TestContext.Current.CancellationToken);
            var newComp = new Competitor
            {
                Name = "Newbie",
                SailNumber = sailNumber,
                BoatClassId = boatClass.Id,
                ClubId = _clubId
            };

            // act
            await _service.SaveAsync(newComp);

            // assert
            Assert.NotEmpty(_context.Competitors.Where(c => c.SailNumber == sailNumber));
        }


        [Fact]
        public async Task SaveAsync_ExistingCompetitor_SavesName()
        {
            // arrange
            var newName = "tmpName";
            var existingComp = await _context.Competitors.FirstAsync(TestContext.Current.CancellationToken);

            var existingCompCount = await _context.Competitors.CountAsync(TestContext.Current.CancellationToken);

            var coreObject = _mapper.Map<Competitor>(existingComp);
            coreObject.Name = newName;

            // act
            await _service.SaveAsync(coreObject);
            var newCompCount = await _context.Competitors.CountAsync(TestContext.Current.CancellationToken);

            // assert
            Assert.Equal(existingCompCount, newCompCount);
            Assert.NotEmpty(_context.Competitors.Where(c => c.Name == newName));
        }


        [Fact]
        public async Task GetCompetitors_ForAllBoatsFleet_ReturnsCompetitors()
        {
            // arrange
            var allBoatsFleet = await _context.Fleets.SingleAsync(
                f => f.FleetType == FleetType.AllBoatsInClub
                && f.ClubId == _clubId, TestContext.Current.CancellationToken);

            // act
            var result = await _service.GetCompetitorsAsync(
                _clubId, allBoatsFleet.Id, true);

            // assert
            Assert.NotEmpty(result);
        }

        [Fact]
        public async Task GetCompetitors_ForSelectedBoatsFleet_IncludeInactiveTrue_ReturnsInactiveCompetitorInThatFleet()
        {
            // arrange
            var selectedBoatsFleet = await _context.Fleets.SingleAsync(
                f => f.FleetType == FleetType.SelectedBoats
                && f.ClubId == _clubId, TestContext.Current.CancellationToken);
            var inactiveCompetitor = await _context.Competitors.SingleAsync(c => c.IsActive == false, TestContext.Current.CancellationToken);

            // act
            var result = await _service.GetCompetitorsAsync(
                _clubId, selectedBoatsFleet.Id, true);

            // assert
            Assert.Contains(result, c => c.Id == inactiveCompetitor.Id);
        }

        [Fact]
        public async Task GetCompetitors_ForSelectedBoatsFleet_IncludeInactiveFalse_ExcludesInactiveCompetitorButKeepsActive()
        {
            // arrange
            var selectedBoatsFleet = await _context.Fleets.SingleAsync(
                f => f.FleetType == FleetType.SelectedBoats
                && f.ClubId == _clubId, TestContext.Current.CancellationToken);
            var inactiveCompetitor = await _context.Competitors.SingleAsync(c => c.IsActive == false, TestContext.Current.CancellationToken);
            var activeCompetitor = await _context.Competitors.SingleAsync(c => c.IsActive != false, TestContext.Current.CancellationToken);

            // act
            var result = await _service.GetCompetitorsAsync(
                _clubId, selectedBoatsFleet.Id, false);

            // assert
            Assert.DoesNotContain(result, c => c.Id == inactiveCompetitor.Id);
            Assert.Contains(result, c => c.Id == activeCompetitor.Id);
        }

        [Fact]
        public async Task DeleteCompetitorAsync_WithHeatEntries_RemovesThem()
        {
            var competitor = new SailScores.Database.Entities.Competitor { Id = Guid.NewGuid(), ClubId = _clubId, SailNumber = "E1", Name = "Entry only" };
            _context.Competitors.Add(competitor);
            _context.RaceEntries.Add(new SailScores.Database.Entities.RaceEntry
            {
                Id = Guid.NewGuid(),
                RaceId = _context.Races.First().Id,
                CompetitorId = competitor.Id,
                Order = 1
            });
            await _context.SaveChangesAsync(TestContext.Current.CancellationToken);

            await _service.DeleteCompetitorAsync(competitor.Id);

            Assert.False(_context.RaceEntries.Any(e => e.CompetitorId == competitor.Id));
        }

        [Fact]
        public async Task DeleteCompetitorAsync_InATeam_RemovesTheMembership()
        {
            var competitor = new SailScores.Database.Entities.Competitor { Id = Guid.NewGuid(), ClubId = _clubId, SailNumber = "T1", Name = "Team boat" };
            _context.Competitors.Add(competitor);
            var team = new SailScores.Database.Entities.Team
            {
                Id = Guid.NewGuid(), ClubId = _clubId, RegattaId = _context.Regattas.First().Id, Name = "Red"
            };
            _context.Teams.Add(team);
            _context.TeamMembers.Add(new SailScores.Database.Entities.TeamMember
            {
                Id = Guid.NewGuid(), TeamId = team.Id, CompetitorId = competitor.Id
            });
            await _context.SaveChangesAsync(TestContext.Current.CancellationToken);

            await _service.DeleteCompetitorAsync(competitor.Id);

            Assert.False(_context.TeamMembers.Any(m => m.CompetitorId == competitor.Id));
            Assert.True(_context.Teams.Any(t => t.Id == team.Id));
        }
    }
}
