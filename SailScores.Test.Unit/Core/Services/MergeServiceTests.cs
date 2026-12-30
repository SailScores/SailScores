using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Moq;
using SailScores.Core.Services;
using SailScores.Database;
using SailScores.Database.Entities;
using SailScores.Test.Unit.Utilities;
using Xunit;

namespace SailScores.Test.Unit.Core.Services;

public class MergeServiceTests
{
    private readonly ISailScoresContext _context;
    private readonly MergeService _service;
    private readonly Guid _clubId;
    private readonly Guid _regattaId;

    public MergeServiceTests()
    {
        _context = InMemoryContextBuilder.GetContext();
        _clubId = _context.Clubs.First().Id;
        _regattaId = _context.Regattas.First().Id;
        _service = new MergeService(
            _context,
            Mock.Of<ICompetitorService>(),
            Mock.Of<ISeriesService>(),
            Mock.Of<ILogger<MergeService>>());
    }

    private Competitor AddCompetitor(string sailNumber)
    {
        var competitor = new Competitor { Id = Guid.NewGuid(), ClubId = _clubId, SailNumber = sailNumber, Name = sailNumber };
        _context.Competitors.Add(competitor);
        return competitor;
    }

    private Team AddTeam(string name, params Competitor[] members)
    {
        var team = new Team { Id = Guid.NewGuid(), ClubId = _clubId, RegattaId = _regattaId, Name = name };
        _context.Teams.Add(team);
        foreach (var member in members)
        {
            _context.TeamMembers.Add(new TeamMember { Id = Guid.NewGuid(), TeamId = team.Id, CompetitorId = member.Id });
        }
        return team;
    }

    [Fact]
    public async Task Merge_SourceInATeam_TargetTakesItsPlace()
    {
        var target = AddCompetitor("T1");
        var source = AddCompetitor("S1");
        var team = AddTeam("Red", source);
        await _context.SaveChangesAsync(TestContext.Current.CancellationToken);

        await _service.Merge(target.Id, source.Id, "scorer");

        var member = Assert.Single(await _context.TeamMembers.ToListAsync(TestContext.Current.CancellationToken));
        Assert.Equal(team.Id, member.TeamId);
        Assert.Equal(target.Id, member.CompetitorId);
    }

    [Fact]
    public async Task Merge_BothInTheSameTeam_SourcesMembershipGoes()
    {
        var target = AddCompetitor("T1");
        var source = AddCompetitor("S1");
        AddTeam("Red", target, source);
        await _context.SaveChangesAsync(TestContext.Current.CancellationToken);

        await _service.Merge(target.Id, source.Id, "scorer");

        var member = Assert.Single(await _context.TeamMembers.ToListAsync(TestContext.Current.CancellationToken));
        Assert.Equal(target.Id, member.CompetitorId);
    }

    private Fleet AddFleet(string name, params Competitor[] members)
    {
        var fleet = new Fleet { Id = Guid.NewGuid(), ClubId = _clubId, Name = name, ShortName = name };
        _context.Fleets.Add(fleet);
        foreach (var member in members)
        {
            _context.CompetitorFleets.Add(new CompetitorFleet { CompetitorId = member.Id, FleetId = fleet.Id });
        }
        return fleet;
    }

    [Fact]
    public async Task Merge_SourceInFleets_TargetJoinsThemAndKeepsItsOwn()
    {
        var target = AddCompetitor("T1");
        var source = AddCompetitor("S1");
        var own = AddFleet("Own", target);
        var both = AddFleet("Both", target, source);
        var women = AddFleet("Women", source);
        await _context.SaveChangesAsync(TestContext.Current.CancellationToken);

        await _service.Merge(target.Id, source.Id, "scorer");

        var fleetIds = await _context.CompetitorFleets
            .Where(cf => cf.CompetitorId == target.Id)
            .Select(cf => cf.FleetId)
            .ToListAsync(TestContext.Current.CancellationToken);
        Assert.Equal(
            new[] { own.Id, both.Id, women.Id }.OrderBy(id => id),
            fleetIds.OrderBy(id => id));
    }

    [Fact]
    public async Task Merge_SourceInSeriesFleet_TargetIsInTheFleetWhenTheSeriesIsRescored()
    {
        var target = AddCompetitor("T1");
        var source = AddCompetitor("S1");
        var women = AddFleet("Women", source);
        var race = await _context.SeriesRaces.FirstAsync(TestContext.Current.CancellationToken);
        _context.Scores.Add(new Score { Id = Guid.NewGuid(), RaceId = race.RaceId, CompetitorId = source.Id, Place = 1 });
        await _context.SaveChangesAsync(TestContext.Current.CancellationToken);
        bool? inFleetAtRescore = null;
        var seriesService = new Mock<ISeriesService>();
        seriesService
            .Setup(s => s.UpdateSeriesResults(race.SeriesId, "scorer", false))
            .Callback(() => inFleetAtRescore = _context.CompetitorFleets
                .Any(cf => cf.CompetitorId == target.Id && cf.FleetId == women.Id))
            .Returns(Task.CompletedTask);
        var service = new MergeService(
            _context,
            Mock.Of<ICompetitorService>(),
            seriesService.Object,
            Mock.Of<ILogger<MergeService>>());

        await service.Merge(target.Id, source.Id, "scorer");

        Assert.True(inFleetAtRescore);
    }
}
