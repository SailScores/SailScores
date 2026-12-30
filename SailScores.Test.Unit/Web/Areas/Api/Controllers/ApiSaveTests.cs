using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SailScores.Api.Dtos;
using SailScores.Core.Model;
using SailScores.Core.Services;
using SailScores.Identity.Entities;
using SailScores.Web.Areas.Api.Controllers;
using SailScores.Web.Models.AccountViewModels;
using System;
using System.Security.Claims;
using System.Threading.Tasks;
using Xunit;
using IOcrService = SailScores.Web.Services.Interfaces.IOcrService;
using IAuthorizationService = SailScores.Web.Services.Interfaces.IAuthorizationService;
using SignInResult = Microsoft.AspNetCore.Identity.SignInResult;

namespace SailScores.Test.Unit.Web.Areas.Api.Controllers;

// Who may save through the JWT API, and whose name the save is recorded under.
public class ApiSaveTests
{
    private readonly Guid _clubId = Guid.NewGuid();
    private readonly Mock<IAuthorizationService> _auth = new();
    private readonly Mock<UserManager<ApplicationUser>> _users = new(
        Mock.Of<IUserStore<ApplicationUser>>(), null, null, null, null, null, null, null, null);
    private readonly Mock<IRaceService> _races = new();
    private readonly Mock<ICompetitorService> _competitors = new();
    private readonly Mock<ISeriesService> _series = new();

    public ApiSaveTests()
    {
        _users.Setup(m => m.GetUserAsync(It.IsAny<ClaimsPrincipal>()))
            .ReturnsAsync(new ApplicationUser { FirstName = "Pat", LastName = "Sailor", Email = "pat@example.com" });
        _auth.Setup(a => a.CanUserEdit(It.IsAny<ClaimsPrincipal>(), _clubId)).ReturnsAsync(true);
    }

    private static T WithContext<T>(T controller) where T : ControllerBase
    {
        controller.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() };
        return controller;
    }

    private RacesController Races => WithContext(new RacesController(_races.Object, _auth.Object, _users.Object));

    private CompetitorsController Competitors =>
        WithContext(new CompetitorsController(_competitors.Object, _auth.Object, _users.Object));

    private SeriesController Series =>
        WithContext(new SeriesController(_series.Object, Mock.Of<ISeasonService>(), _auth.Object, _users.Object));

    [Fact]
    public async Task RacePost_CallerSetsUpdatedBy_RecordsSignedInUser()
    {
        await Races.Post(new RaceDto { ClubId = _clubId, UpdatedBy = "Someone Else" });

        _races.Verify(s => s.SaveAsync(It.Is<RaceDto>(r => r.UpdatedBy == "Pat Sailor")), Times.Once);
    }

    [Fact]
    public async Task RacePost_TokenUserIdIsEmail_FindsUserByEmail()
    {
        _users.Setup(m => m.GetUserAsync(It.IsAny<ClaimsPrincipal>())).ReturnsAsync((ApplicationUser)null);
        _auth.Setup(a => a.GetUserEmailOrName(It.IsAny<ClaimsPrincipal>())).Returns("pat@example.com");
        _users.Setup(m => m.FindByEmailAsync("pat@example.com"))
            .ReturnsAsync(new ApplicationUser { FirstName = "Pat", LastName = "Sailor" });

        await Races.Post(new RaceDto { ClubId = _clubId });

        _races.Verify(s => s.SaveAsync(It.Is<RaceDto>(r => r.UpdatedBy == "Pat Sailor")), Times.Once);
    }

    [Fact]
    public async Task RacePost_OtherClubsRace_ReturnsUnauthorized()
    {
        _races.Setup(s => s.SaveAsync(It.IsAny<RaceDto>())).ThrowsAsync(new UnauthorizedAccessException());

        var result = await Races.Post(new RaceDto { ClubId = _clubId, Id = Guid.NewGuid() });

        Assert.IsType<UnauthorizedResult>(result.Result);
    }

    [Fact]
    public async Task CompetitorPost_OtherClubsCompetitor_ReturnsUnauthorized()
    {
        _competitors.Setup(s => s.SaveAsync(It.IsAny<CompetitorDto>(), It.IsAny<string>()))
            .ThrowsAsync(new UnauthorizedAccessException());

        var result = await Competitors.Post(new CompetitorDto { ClubId = _clubId, Id = Guid.NewGuid() });

        Assert.IsType<UnauthorizedResult>(result.Result);
    }

    [Fact]
    public async Task CompetitorPut_OtherClubsCompetitor_ReturnsUnauthorized()
    {
        _competitors.Setup(s => s.SaveAsync(It.IsAny<Competitor>(), It.IsAny<string>()))
            .ThrowsAsync(new UnauthorizedAccessException());

        var result = await Competitors.Put(Guid.NewGuid(), new CompetitorDto { ClubId = _clubId });

        Assert.IsType<UnauthorizedResult>(result);
    }

    [Fact]
    public async Task CompetitorPut_OwnCompetitor_RecordsSignedInUser()
    {
        var id = Guid.NewGuid();

        var result = await Competitors.Put(id, new CompetitorDto { ClubId = _clubId });

        Assert.IsType<OkResult>(result);
        _competitors.Verify(s => s.SaveAsync(It.Is<Competitor>(c => c.Id == id), "Pat Sailor"), Times.Once);
    }

    [Fact]
    public async Task SeriesPost_RaceScorekeeper_ReturnsUnauthorized()
    {
        // CanUserEdit passes for every permission level; CanUserEditSeries doesn't.
        var result = await Series.Post(new SeriesDto { ClubId = _clubId, Name = "New" });

        Assert.IsType<UnauthorizedResult>(result.Result);
        _series.Verify(s => s.SaveNewSeries(It.IsAny<Series>()), Times.Never);
    }

    [Fact]
    public async Task SeriesPost_SeriesScorekeeper_SavesUnderSignedInUser()
    {
        var seasonId = Guid.NewGuid();
        _auth.Setup(a => a.CanUserEditSeries(It.IsAny<ClaimsPrincipal>(), _clubId)).ReturnsAsync(true);
        _series.Setup(s => s.GetAllSeriesAsync(_clubId, null, true, true))
            .ReturnsAsync([new Series { Id = Guid.NewGuid(), Name = "New", Season = new Season { Id = seasonId } }]);

        var result = await Series.Post(new SeriesDto
        {
            ClubId = _clubId, Name = "New", SeasonId = seasonId, UpdatedBy = "Someone Else"
        });

        Assert.IsType<OkObjectResult>(result.Result);
        _series.Verify(s => s.SaveNewSeries(It.Is<Series>(x => x.UpdatedBy == "Pat Sailor")), Times.Once);
    }

    // The site lets only a club admin add these (a full admin counts as one).
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FleetSeasonAndClassPost_SavedOnlyForClubAdmin(bool isClubAdmin)
    {
        var clubs = new Mock<IClubService>();
        var classes = new Mock<IBoatClassService>();
        _auth.Setup(a => a.CanUserEditSeries(It.IsAny<ClaimsPrincipal>(), _clubId)).ReturnsAsync(true);
        _auth.Setup(a => a.IsUserClubAdministrator(It.IsAny<ClaimsPrincipal>(), _clubId)).ReturnsAsync(isClubAdmin);
        clubs.Setup(s => s.GetAllFleets(_clubId)).ReturnsAsync([new Fleet { Name = "New" }]);
        clubs.Setup(s => s.GetFullClubExceptScores(_clubId)).ReturnsAsync(new Club
        {
            Seasons = [new Season { Name = "New" }], BoatClasses = [new BoatClass { Name = "New" }]
        });

        var fleet = await WithContext(new FleetsController(
            clubs.Object, Mock.Of<IFleetService>(), _competitors.Object, _auth.Object))
            .Post(new FleetDto { ClubId = _clubId, Name = "New" });
        var season = await WithContext(new SeasonsController(clubs.Object, _auth.Object))
            .Post(new SeasonDto { ClubId = _clubId, Name = "New" });
        var boatClass = await WithContext(new BoatClassesController(clubs.Object, classes.Object, _auth.Object))
            .Post(new BoatClassDto { ClubId = _clubId, Name = "New" });

        var expected = isClubAdmin ? typeof(OkObjectResult) : typeof(UnauthorizedResult);
        Assert.All([fleet, season, boatClass], r => Assert.IsType(expected, r.Result));
        var saves = isClubAdmin ? Times.Once() : Times.Never();
        clubs.Verify(s => s.SaveNewFleet(It.IsAny<Fleet>()), saves);
        clubs.Verify(s => s.SaveNewSeason(It.IsAny<Season>()), saves);
        classes.Verify(s => s.SaveNew(It.IsAny<BoatClass>()), saves);
    }

    [Fact]
    public async Task OcrAnalyze_WithoutAClubTheUserScoresFor_ReturnsUnauthorized()
    {
        var ocr = new Mock<IOcrService>();
        _auth.Setup(a => a.CanUserEditRaces(It.IsAny<ClaimsPrincipal>(), _clubId)).ReturnsAsync(true);
        var controller = WithContext(new OcrController(_auth.Object, ocr.Object, NullLogger<OcrController>.Instance));

        Assert.IsType<UnauthorizedResult>(await controller.AnalyzeImage(null));
        Assert.IsType<UnauthorizedResult>(await controller.AnalyzeImage(null, Guid.NewGuid()));
        Assert.IsType<OkObjectResult>(await controller.AnalyzeImage(null, _clubId));
        ocr.Verify(s => s.AnalyzeImageAsync(It.IsAny<IFormFile>(), _clubId, null, null), Times.Once);
    }

    [Fact]
    public async Task GetJwtToken_WrongPassword_CountsTowardLockout()
    {
        var signIn = new Mock<SignInManager<ApplicationUser>>(
            _users.Object, Mock.Of<IHttpContextAccessor>(),
            Mock.Of<IUserClaimsPrincipalFactory<ApplicationUser>>(), null, null, null, null);
        signIn.Setup(m => m.PasswordSignInAsync("pat@example.com", "wrong", false, It.IsAny<bool>()))
            .ReturnsAsync(SignInResult.Failed);
        var controller = new AuthController(_users.Object, signIn.Object, new ConfigurationBuilder().Build());

        await Assert.ThrowsAsync<ApplicationException>(() => controller.GetJwtToken(
            new LoginViewModel { Email = "pat@example.com", Password = "wrong" }));

        signIn.Verify(m => m.PasswordSignInAsync("pat@example.com", "wrong", false, true), Times.Once);
    }
}
