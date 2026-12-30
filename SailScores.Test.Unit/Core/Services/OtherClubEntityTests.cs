using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Moq;
using SailScores.Core.Model;
using SailScores.Core.Scoring;
using SailScores.Core.Services;
using SailScores.Core.Services.Interfaces;
using SailScores.Database;
using SailScores.Test.Unit.Utilities;
using System;
using System.Linq;
using System.Threading.Tasks;
using Xunit;
using Db = SailScores.Database.Entities;

namespace SailScores.Test.Unit.Core.Services;

// The rest of OtherClubSaveTests' rule: for each kind of record, a save made for one club refuses
// a record, or a link to one, that belongs to another.
public class OtherClubEntityTests
{
    private const string Theirs = "Theirs";
    private const string Mine = "Mine";

    private readonly ISailScoresContext _context = InMemoryContextBuilder.GetContext();
    private readonly IMemoryCache _cache = new MemoryCache(new MemoryCacheOptions());
    private readonly Guid _clubId;
    private readonly Guid _otherClubId = Guid.NewGuid();
    private readonly Db.BoatClass _class;
    private readonly Db.Fleet _fleet;
    private readonly Db.Season _season;
    private readonly Db.Series _series;
    private readonly Db.Regatta _regatta;
    private readonly Db.Race _race;
    private readonly Db.Competitor _competitor;
    private readonly Db.ScoringSystem _scoringSystem;
    private readonly Db.HandicapSystem _handicapSystem;

    public OtherClubEntityTests()
    {
        _clubId = _context.Clubs.First().Id;
        _class = new Db.BoatClass { Id = Guid.NewGuid(), ClubId = _otherClubId, Name = Theirs };
        _fleet = new Db.Fleet { Id = Guid.NewGuid(), ClubId = _otherClubId, Name = Theirs, ShortName = Theirs };
        _season = new Db.Season
        {
            Id = Guid.NewGuid(), ClubId = _otherClubId, Name = Theirs, UrlName = Theirs,
            Start = DateTime.Today.AddMonths(-6), End = DateTime.Today.AddMonths(6)
        };
        _series = new Db.Series { Id = Guid.NewGuid(), ClubId = _otherClubId, Name = Theirs, Season = _season };
        _regatta = new Db.Regatta { Id = Guid.NewGuid(), ClubId = _otherClubId, Name = Theirs, Season = _season };
        _race = new Db.Race { Id = Guid.NewGuid(), ClubId = _otherClubId, Name = Theirs, Fleet = _fleet };
        _competitor = new Db.Competitor
        {
            Id = Guid.NewGuid(), ClubId = _otherClubId, Name = Theirs, SailNumber = "1", BoatClassId = _class.Id
        };
        _scoringSystem = new Db.ScoringSystem
        {
            Id = Guid.NewGuid(), ClubId = _otherClubId, Name = Theirs, DiscardPattern = "0"
        };
        _handicapSystem = new Db.HandicapSystem { Id = Guid.NewGuid(), ClubId = _otherClubId, Name = Theirs };
        _context.Clubs.Add(new Db.Club { Id = _otherClubId, Name = "Other", Initials = "OTH" });
        _context.BoatClasses.Add(_class);
        _context.Fleets.Add(_fleet);
        _context.Seasons.Add(_season);
        _context.Series.Add(_series);
        _context.Regattas.Add(_regatta);
        _context.Races.Add(_race);
        _context.Competitors.Add(_competitor);
        _context.ScoringSystems.Add(_scoringSystem);
        _context.HandicapSystems.Add(_handicapSystem);
        _context.SaveChanges();
    }

    private static async Task RefusedAsync(Func<Task> save) =>
        await Assert.ThrowsAsync<UnauthorizedAccessException>(save);

    [Fact]
    public async Task AnnouncementUpdate_OtherClubs_Refused()
    {
        var service = new AnnouncementService(_context);
        var notice = new Db.Announcement { Id = Guid.NewGuid(), ClubId = _otherClubId, Content = Theirs };
        _context.Announcements.Add(notice);
        await _context.SaveChangesAsync(TestContext.Current.CancellationToken);

        await RefusedAsync(() => service.Update(new Announcement { Id = notice.Id, ClubId = _clubId, Content = Mine }));

        Assert.Equal(Theirs, notice.Content);
    }

    [Fact]
    public async Task AnnouncementSaveNew_OtherClubsRegatta_Refused()
    {
        await RefusedAsync(() => new AnnouncementService(_context).SaveNew(
            new Announcement { ClubId = _clubId, RegattaId = _regatta.Id, Content = Mine }));

        Assert.Empty(_context.Announcements);
    }

    [Fact]
    public async Task DocumentSave_OtherClubs_Refused()
    {
        var doc = new Db.Document { Id = Guid.NewGuid(), ClubId = _otherClubId, Name = Theirs };
        _context.Documents.Add(doc);
        await _context.SaveChangesAsync(TestContext.Current.CancellationToken);

        await RefusedAsync(() => new DocumentService(_context).Save(
            new Document { Id = doc.Id, ClubId = _clubId, Name = Mine }));

        Assert.Equal(Theirs, doc.Name);
    }

    [Fact]
    public async Task DocumentSave_NewOnOtherClubsRegatta_Refused()
    {
        await RefusedAsync(() => new DocumentService(_context).Save(
            new Document { ClubId = _clubId, RegattaId = _regatta.Id, Name = Mine }));

        Assert.Empty(_context.Documents);
    }

    [Fact]
    public async Task FleetUpdate_OtherClubs_Refused()
    {
        await RefusedAsync(() => new FleetService(_context).Update(
            new Fleet { Id = _fleet.Id, ClubId = _clubId, Name = Mine, ShortName = Mine }));

        Assert.Equal(Theirs, _fleet.Name);
    }

    [Fact]
    public async Task BoatClassUpdate_OtherClubs_Refused()
    {
        await RefusedAsync(() => new BoatClassService(_context).Update(
            new BoatClass { Id = _class.Id, ClubId = _clubId, Name = Mine }));

        Assert.Equal(Theirs, _class.Name);
    }

    [Fact]
    public async Task SeasonUpdate_OtherClubs_Refused()
    {
        await RefusedAsync(() => new SeasonService(_context).Update(
            new Season { Id = _season.Id, ClubId = _clubId, Name = Mine }));

        Assert.Equal(Theirs, _season.Name);
    }

    [Fact]
    public async Task SeasonSaveNew_OtherClubsScoringSystem_Refused()
    {
        await RefusedAsync(() => new SeasonService(_context).SaveNew(
            new Season { ClubId = _clubId, Name = Mine, DefaultScoringSystemId = _scoringSystem.Id }));

        Assert.False(_context.Seasons.Any(s => s.Name == Mine));
    }

    [Fact]
    public async Task ScoringSystemSave_OtherClubsOrShared_Refused()
    {
        var service = new ScoringService(_context, _cache);
        var shared = _context.ScoringSystems.First(s => s.ClubId == null);
        var sharedName = shared.Name;

        await RefusedAsync(() => service.SaveScoringSystemAsync(
            new ScoringSystem { Id = _scoringSystem.Id, ClubId = _clubId, Name = Mine }));
        await RefusedAsync(() => service.SaveScoringSystemAsync(
            new ScoringSystem { Id = shared.Id, ClubId = _clubId, Name = Mine }));

        Assert.Equal(Theirs, _scoringSystem.Name);
        Assert.Equal(sharedName, shared.Name);
        Assert.Null(shared.ClubId);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FleetSave_OtherClubsMembers_Refused(bool isNew)
    {
        var service = new FleetService(_context);
        var own = await _context.Fleets.FirstAsync(f => f.ClubId == _clubId, TestContext.Current.CancellationToken);
        Fleet Fleet() => new() { Id = isNew ? Guid.Empty : own.Id, ClubId = _clubId, Name = Mine, ShortName = Mine };
        Task Save(Fleet fleet) => isNew ? service.SaveNew(fleet) : service.Update(fleet);
        var withClass = Fleet();
        withClass.BoatClasses = [new BoatClass { Id = _class.Id }];
        var withCompetitor = Fleet();
        withCompetitor.Competitors = [new Competitor { Id = _competitor.Id }];

        await RefusedAsync(() => Save(withClass));
        await RefusedAsync(() => Save(withCompetitor));

        Assert.False(await _context.Fleets.AnyAsync(f => f.Name == Mine, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ScoreCodeSave_CodeOfAnotherSystem_Refused()
    {
        var code = new Db.ScoreCode { Id = Guid.NewGuid(), ScoringSystemId = _scoringSystem.Id, Name = Theirs };
        _context.ScoreCodes.Add(code);
        await _context.SaveChangesAsync(TestContext.Current.CancellationToken);

        await RefusedAsync(() => new ScoringService(_context, _cache).SaveScoreCodeAsync(
            new ScoreCode { Id = code.Id, ScoringSystemId = OwnScoringSystemId, Name = Mine }));

        Assert.Equal(Theirs, code.Name);
        Assert.Equal(_scoringSystem.Id, code.ScoringSystemId);
    }

    [Fact]
    public async Task ScoreCodeGroupSave_GroupOfAnotherSystem_Refused()
    {
        var group = new Db.ScoreCodeGroup { Id = Guid.NewGuid(), ScoringSystemId = _scoringSystem.Id, Name = Theirs };
        _context.ScoreCodeGroups.Add(group);
        await _context.SaveChangesAsync(TestContext.Current.CancellationToken);

        await RefusedAsync(() => new ScoringService(_context, _cache).SaveScoreCodeGroupAsync(
            new ScoreCodeGroup { Id = group.Id, ScoringSystemId = OwnScoringSystemId, Name = Mine }));

        Assert.Equal(Theirs, group.Name);
    }

    private Guid OwnScoringSystemId => _context.ScoringSystems.First(s => s.ClubId == _clubId).Id;

    [Fact]
    public async Task HandicapSystemSave_OtherClubs_Refused()
    {
        await RefusedAsync(() => new HandicapService(_context).SaveHandicapSystemAsync(
            new HandicapSystem { Id = _handicapSystem.Id, ClubId = _clubId, Name = Mine }));

        Assert.Equal(Theirs, _handicapSystem.Name);
    }

    [Fact]
    public async Task HandicapRatingSave_RatingOfAnotherBoatOrClass_Refused()
    {
        var service = new HandicapService(_context);
        var classRating = new Db.ClassHandicap
        {
            Id = Guid.NewGuid(), BoatClassId = _class.Id, HandicapSystemId = _handicapSystem.Id, Value = 1
        };
        var boatRating = new Db.CompetitorHandicap
        {
            Id = Guid.NewGuid(), CompetitorId = _competitor.Id, HandicapSystemId = _handicapSystem.Id, Value = 1
        };
        _context.ClassHandicaps.Add(classRating);
        _context.CompetitorHandicaps.Add(boatRating);
        await _context.SaveChangesAsync(TestContext.Current.CancellationToken);

        await RefusedAsync(() => service.SaveClassHandicapAsync(new ClassHandicap
        {
            Id = classRating.Id, BoatClassId = _context.BoatClasses.First(c => c.ClubId == _clubId).Id,
            HandicapSystemId = _handicapSystem.Id, Value = 2
        }));
        await RefusedAsync(() => service.SaveCompetitorHandicapAsync(new CompetitorHandicap
        {
            Id = boatRating.Id, CompetitorId = OwnCompetitorId, HandicapSystemId = _handicapSystem.Id, Value = 2
        }));

        Assert.Equal(1, classRating.Value);
        Assert.Equal(1, boatRating.Value);
    }

    private Guid OwnCompetitorId => _context.Competitors.First(c => c.ClubId == _clubId).Id;

    [Fact]
    public async Task HandicapRatingSave_NewWithOtherClubsSystem_Refused()
    {
        var service = new HandicapService(_context);

        await RefusedAsync(() => service.SaveClassHandicapAsync(new ClassHandicap
        {
            BoatClassId = _context.BoatClasses.First(c => c.ClubId == _clubId).Id,
            HandicapSystemId = _handicapSystem.Id, Value = 2
        }));
        await RefusedAsync(() => service.SaveCompetitorHandicapAsync(new CompetitorHandicap
        {
            CompetitorId = OwnCompetitorId, HandicapSystemId = _handicapSystem.Id, Value = 2
        }));

        Assert.Empty(_context.ClassHandicaps);
        Assert.Empty(_context.CompetitorHandicaps);
    }

    [Fact]
    public async Task CompetitorFieldSave_OtherClubsFieldOrValue_Refused()
    {
        var service = new CompetitorFieldService(_context);
        var field = new Db.CompetitorFieldDefinition { Id = Guid.NewGuid(), ClubId = _otherClubId, Name = Theirs };
        var value = new Db.CompetitorFieldValue
        {
            Id = Guid.NewGuid(), CompetitorId = _competitor.Id, FieldDefinitionId = field.Id, Value = Theirs
        };
        _context.CompetitorFieldDefinitions.Add(field);
        _context.CompetitorFieldValues.Add(value);
        await _context.SaveChangesAsync(TestContext.Current.CancellationToken);

        await RefusedAsync(() => service.SaveFieldDefinitionAsync(
            new CompetitorFieldDefinition { Id = field.Id, ClubId = _clubId, Name = Mine }));
        // Another boat's value, and a new value in another club's field.
        await RefusedAsync(() => service.SaveValueAsync(new CompetitorFieldValue
        {
            Id = value.Id, CompetitorId = OwnCompetitorId, FieldDefinitionId = field.Id, Value = Mine
        }));
        await RefusedAsync(() => service.SaveValueAsync(new CompetitorFieldValue
        {
            CompetitorId = OwnCompetitorId, FieldDefinitionId = field.Id, Value = Mine
        }));

        Assert.Equal(Theirs, field.Name);
        Assert.Equal(Theirs, value.Value);
        Assert.Single(_context.CompetitorFieldValues);
    }

    [Fact]
    public async Task TemplateSelectionsSave_OtherClubsField_Refused()
    {
        var field = new Db.CompetitorFieldDefinition { Id = Guid.NewGuid(), ClubId = _otherClubId, Name = Theirs };
        var template = new Db.SeriesResultsTemplate { Id = Guid.NewGuid(), ClubId = _clubId, Name = Mine };
        _context.CompetitorFieldDefinitions.Add(field);
        _context.SeriesResultsTemplates.Add(template);
        await _context.SaveChangesAsync(TestContext.Current.CancellationToken);

        await RefusedAsync(() => new CompetitorFieldService(_context).SaveTemplateSelectionsAsync(
            template.Id, [new SeriesResultsTemplateCustomField { FieldDefinitionId = field.Id }]));

        Assert.Empty(_context.SeriesResultsTemplateCustomFields);
    }

    private RegattaService RegattaService() => new(
        Mock.Of<ISeriesService>(), Mock.Of<IForwarderService>(), _context,
        Mock.Of<ICompetitorService>(), new DbObjectBuilder(_context), _cache);

    [Fact]
    public async Task RegattaUpdate_OtherClubs_Refused()
    {
        await RefusedAsync(() => RegattaService().UpdateAsync(new Regatta
        {
            Id = _regatta.Id, ClubId = _clubId, Name = Mine, Season = new Season { Id = _season.Id }
        }));

        Assert.Equal(Theirs, _regatta.Name);
    }

    [Fact]
    public async Task RegattaAddRaceOrFleet_OtherClubsRegatta_Refused()
    {
        var fleetId = _context.Fleets.First(f => f.ClubId == _clubId).Id;

        await RefusedAsync(() => RegattaService().AddFleetToRegattaAsync(fleetId, _regatta.Id));
        await RefusedAsync(() => RegattaService().AddRaceToRegattaAsync(
            new Race { Id = Guid.NewGuid(), ClubId = _clubId, Fleet = new Fleet { Id = fleetId } }, _regatta.Id));

        Assert.False(_context.RegattaFleets.Any(rf => rf.RegattaId == _regatta.Id));
        Assert.False(_context.RegattaSeries.Any(rs => rs.RegattaId == _regatta.Id));
    }

    private SeriesService SeriesService() => new(
        Mock.Of<IScoringCalculatorFactory>(), Mock.Of<IScoringService>(), Mock.Of<IHandicapService>(),
        Mock.Of<IForwarderService>(), Mock.Of<IConversionService>(), new DbObjectBuilder(_context),
        _context, _cache, Mock.Of<IIndexNowService>());

    private Series NewSeries()
    {
        var season = _context.Seasons.First(s => s.ClubId == _clubId);
        return new Series
        {
            ClubId = _clubId, Name = Mine,
            Season = new Season { Id = season.Id, Name = season.Name, Start = season.Start, End = season.End }
        };
    }

    [Theory]
    [InlineData("summary")]
    [InlineData("fleet")]
    [InlineData("scoring system")]
    [InlineData("handicap system")]
    public async Task SeriesSaveNew_LinkToOtherClubs_Refused(string link)
    {
        var series = NewSeries();
        SetLink(series, link);

        await RefusedAsync(() => SeriesService().SaveNewSeries(series));

        Assert.False(_context.Series.Any(s => s.Name == Mine));
    }

    [Theory]
    [InlineData("race")]
    [InlineData("summary")]
    [InlineData("fleet")]
    [InlineData("scoring system")]
    [InlineData("handicap system")]
    public async Task SeriesUpdate_LinkToOtherClubs_Refused(string link)
    {
        var existing = _context.Series.First(s => s.ClubId == _clubId);
        var series = NewSeries();
        series.Id = existing.Id;
        SetLink(series, link);

        await RefusedAsync(() => SeriesService().Update(series));

        Assert.NotEqual(Mine, existing.Name);
    }

    private void SetLink(Series series, string link)
    {
        switch (link)
        {
            case "race": series.Races = [new Race { Id = _race.Id }]; break;
            case "summary": series.ParentSeriesIds = [_series.Id]; break;
            case "fleet": series.FleetId = _fleet.Id; break;
            case "scoring system": series.ScoringSystemId = _scoringSystem.Id; break;
            case "handicap system": series.HandicapSystemId = _handicapSystem.Id; break;
            default: throw new ArgumentOutOfRangeException(nameof(link));
        }
    }

    [Fact]
    public async Task ClubUpdate_OtherClubsScoringSystem_Refused()
    {
        var service = new ClubService(
            _context, _cache, Mock.Of<IScoringService>(), Mock.Of<ISeriesResultsTemplateService>());

        await RefusedAsync(() => service.UpdateClub(new Club
        {
            Id = _clubId, Name = Mine, Initials = "ZZZ", DefaultScoringSystemId = _scoringSystem.Id
        }));
    }
}
