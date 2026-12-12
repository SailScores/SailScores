using System.Collections.Generic;
using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Moq;
using SailScores.Core.Scoring.RaceSets;
using SailScores.Core.Services;
using SailScores.Identity.Entities;
using SailScores.Web.Controllers;
using SailScores.Web.Models.SailScores;
using SailScores.Web.Services.Interfaces;
using IAuthorizationService = SailScores.Web.Services.Interfaces.IAuthorizationService;
using Xunit;

namespace SailScores.Test.Unit.Web.Controllers;

public class RaceSetControllerTests
{
    private const string ClubInitials = "LHYC";
    private readonly Guid _seriesId = Guid.NewGuid();
    private readonly Guid _raceSetId = Guid.NewGuid();
    private readonly Mock<IRaceSetPageService> _pageService = new();
    private readonly Mock<IHeatDivisionPageService> _divisionPageService = new();
    private readonly RaceSetController _controller;

    public RaceSetControllerTests()
    {
        var userManager = new Mock<UserManager<ApplicationUser>>(
            Mock.Of<IUserStore<ApplicationUser>>(), null, null, null, null, null, null, null, null);
        userManager.Setup(m => m.GetUserAsync(It.IsAny<System.Security.Claims.ClaimsPrincipal>()))
            .ReturnsAsync(new ApplicationUser { FirstName = "Pat", LastName = "Scorer", Email = "pat@example.com" });
        var url = new Mock<IUrlHelper>();
        url.Setup(u => u.Action(It.IsAny<Microsoft.AspNetCore.Mvc.Routing.UrlActionContext>()))
            .Returns("/LHYC/RaceSet?seriesId=x");
        _controller = new RaceSetController(_pageService.Object, _divisionPageService.Object, userManager.Object,
            Mock.Of<IAuthorizationService>())
        {
            TempData = new TempDataDictionary(new DefaultHttpContext(), Mock.Of<ITempDataProvider>()),
            Url = url.Object
        };
    }

    [Fact]
    public async Task Index_NoSuchSeries_NotFound()
    {
        var result = await _controller.Index(ClubInitials, _seriesId);

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task Index_Series_ShowsItsRaceSets()
    {
        var model = new RaceSetIndexViewModel { SeriesId = _seriesId };
        _pageService.Setup(s => s.GetIndexAsync(ClubInitials, _seriesId)).ReturnsAsync(model);

        var result = await _controller.Index(ClubInitials, _seriesId);

        Assert.Same(model, Assert.IsType<ViewResult>(result).Model);
    }

    [Fact]
    public async Task Create_Saved_RedirectsToThePage()
    {
        var fleetId = Guid.NewGuid();
        var date = new DateTime(2026, 6, 6);

        var result = await _controller.Create(ClubInitials, _seriesId, 3, fleetId, date);

        _pageService.Verify(s => s.CreateAsync(ClubInitials, _seriesId, 3, fleetId, date, It.IsAny<string>()));
        _pageService.Verify(s => s.CreateFinalAsync(It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<IList<string>>(),
            It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<string>()), Times.Never);
        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(RaceSetController.Index), redirect.ActionName);
        Assert.Equal(_seriesId, redirect.RouteValues["seriesId"]);
        Assert.False(_controller.TempData.ContainsKey(RaceSetController.ErrorKey));
    }

    // SHRS: Final chosen in the Add box makes a finals race of the ticked fleets; the heat count
    // posted with it is ignored.
    [Fact]
    public async Task Create_Final_CreatesTheFinalsRace()
    {
        var fleets = new List<string> { "Gold", "Silver", "Bronze" };
        var fleetId = Guid.NewGuid();

        await _controller.Create(ClubInitials, _seriesId, 2, fleetId, DateTime.Today, final: true, fleets: fleets);

        _pageService.Verify(s => s.CreateFinalAsync(ClubInitials, _seriesId, fleets, fleetId, DateTime.Today,
            It.IsAny<string>()));
        _pageService.Verify(s => s.CreateAsync(It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<int>(),
            It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task Create_FinalRefused_ShowsTheReasonOnTheIndex()
    {
        var fleets = new List<string> { "Gold" };
        _pageService.Setup(s => s.CreateFinalAsync(ClubInitials, _seriesId, fleets, It.IsAny<Guid>(),
                It.IsAny<DateTime>(), It.IsAny<string>()))
            .ThrowsAsync(new RaceSetRuleException("Tick the fleets that sail this finals race."));

        var result = await _controller.Create(ClubInitials, _seriesId, 2, Guid.NewGuid(), DateTime.Today,
            final: true, fleets: fleets);

        Assert.Equal(nameof(RaceSetController.Index), Assert.IsType<RedirectToActionResult>(result).ActionName);
        Assert.Equal("Tick the fleets that sail this finals race.", _controller.TempData[RaceSetController.ErrorKey]);
    }

    [Fact]
    public async Task Delete_Refused_ShowsTheReason()
    {
        _pageService.Setup(s => s.DeleteAsync(ClubInitials, _raceSetId, It.IsAny<string>()))
            .ThrowsAsync(new RaceSetRuleException("Race 1 has results."));

        var result = await _controller.Delete(ClubInitials, _raceSetId, _seriesId);

        Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("Race 1 has results.", _controller.TempData[RaceSetController.ErrorKey]);
    }

    [Fact]
    public async Task Settings_AnotherClubsRaceSet_NotFoundMessage()
    {
        _pageService.Setup(s => s.UpdateSettingsAsync(ClubInitials, _raceSetId, HeatScoring.RunOn, 3, It.IsAny<string>()))
            .ThrowsAsync(new UnauthorizedAccessException());

        await _controller.Settings(ClubInitials, _raceSetId, _seriesId, HeatScoring.RunOn, 3);

        Assert.Equal("That race wasn't found.", _controller.TempData[RaceSetController.ErrorKey]);
    }

    // Other errors aren't the scorer's to read.
    [Fact]
    public async Task AddHeat_UnexpectedError_NotShown()
    {
        _pageService.Setup(s => s.AddHeatAsync(ClubInitials, _raceSetId, It.IsAny<string>()))
            .ThrowsAsync(new InvalidOperationException("internal"));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _controller.AddHeat(ClubInitials, _raceSetId, _seriesId));
    }
    [Fact]
    public async Task Details_NoSuchRaceSet_NotFound()
    {
        Assert.IsType<NotFoundResult>(await _controller.Details(ClubInitials, _raceSetId));
    }

    // Public: no sign-in needed, and no edit link without one.
    [Fact]
    public async Task Details_SignedOut_ShowsThePageWithoutEdit()
    {
        var model = new RaceSetDetailsViewModel { Id = _raceSetId };
        _pageService.Setup(s => s.GetDetailsAsync(ClubInitials, _raceSetId)).ReturnsAsync(model);
        _controller.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() };

        var result = await _controller.Details(ClubInitials, _raceSetId);

        Assert.Same(model, Assert.IsType<ViewResult>(result).Model);
        Assert.False(model.CanEdit);
        Assert.NotNull(typeof(RaceSetController).GetMethod(nameof(RaceSetController.Details))
            .GetCustomAttributes(typeof(Microsoft.AspNetCore.Authorization.AllowAnonymousAttribute), false)
            .SingleOrDefault());
    }
    [Fact]
    public async Task Divide_OtherClubsSeries_NotFound()
    {
        var result = await _controller.Divide(ClubInitials, _seriesId, new HeatDivisionQuery());

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task DividePost_Confirmed_RedirectsToTheRace()
    {
        _divisionPageService.Setup(s => s.ConfirmAsync(ClubInitials, _seriesId, It.IsAny<HeatDivisionForm>(), It.IsAny<string>()))
            .ReturnsAsync(3);

        var result = await _controller.DividePost(ClubInitials, _seriesId, new HeatDivisionForm());

        var redirect = Assert.IsType<RedirectResult>(result);
        Assert.EndsWith("#raceset-3", redirect.Url);
        Assert.True(_controller.TempData.ContainsKey(RaceSetController.MessageKey));
    }

    // The page comes back with the reason, built from the posted form so the scorer's heats are kept.
    [Fact]
    public async Task DividePost_Refused_ShowsThePageFromThePostedForm()
    {
        var form = new HeatDivisionForm { Placement = [$"0:{Guid.NewGuid()}"] };
        _divisionPageService.Setup(s => s.ConfirmAsync(ClubInitials, _seriesId, form, It.IsAny<string>()))
            .ThrowsAsync(new RaceSetRuleException("Every heat needs at least one boat."));
        _divisionPageService.Setup(s => s.GetAsync(ClubInitials, _seriesId, form))
            .ReturnsAsync(new HeatDivisionViewModel());

        var result = await _controller.DividePost(ClubInitials, _seriesId, form);

        var view = Assert.IsType<ViewResult>(result);
        Assert.Equal(nameof(RaceSetController.Divide), view.ViewName);
        var model = Assert.IsType<HeatDivisionViewModel>(view.Model);
        Assert.Equal("Every heat needs at least one boat.", model.Error);
    }
    [Fact]
    public async Task BoardContent_EtagMatches_NotModified()
    {
        _controller.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() };
        _pageService.Setup(s => s.GetFleetBoardAsync(ClubInitials, _seriesId))
            .ReturnsAsync(new FleetBoardViewModel { Version = "abc" });
        _controller.Request.Headers.IfNoneMatch = "\"abc\"";

        var result = await _controller.BoardContent(ClubInitials, _seriesId);

        Assert.Equal(304, Assert.IsType<StatusCodeResult>(result).StatusCode);
        Assert.Equal("\"abc\"", _controller.Response.Headers.ETag.ToString());
    }

    [Fact]
    public async Task BoardContent_Changed_ThePartial()
    {
        _controller.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() };
        _pageService.Setup(s => s.GetFleetBoardAsync(ClubInitials, _seriesId))
            .ReturnsAsync(new FleetBoardViewModel { Version = "new" });
        _controller.Request.Headers.IfNoneMatch = "\"old\"";

        var result = await _controller.BoardContent(ClubInitials, _seriesId);

        Assert.Equal("_FleetBoardContent", Assert.IsType<PartialViewResult>(result).ViewName);
        Assert.Equal("no-cache", _controller.Response.Headers.CacheControl.ToString());
    }

    [Fact]
    public async Task Board_NotAHeatsSeries_NotFound()
    {
        Assert.IsType<NotFoundResult>(await _controller.Board(ClubInitials, _seriesId));
    }

    [Theory]
    [InlineData(false, "Index")]
    [InlineData(true, "Divide")]
    public async Task RegattaFleet_HeatsFleet_RedirectsToItsSeriesPage(bool divide, string action)
    {
        var regattaId = Guid.NewGuid();
        var fleetId = Guid.NewGuid();
        _pageService.Setup(s => s.EnsureRegattaFleetSeriesAsync(ClubInitials, regattaId, fleetId, It.IsAny<string>()))
            .ReturnsAsync(_seriesId);

        var result = Assert.IsType<RedirectToActionResult>(
            await _controller.RegattaFleet(ClubInitials, regattaId, fleetId, divide));

        Assert.Equal(action, result.ActionName);
        Assert.Equal(_seriesId, result.RouteValues["seriesId"]);
    }

    [Fact]
    public async Task RegattaFleet_FleetWithoutHeats_NotFound()
    {
        _pageService.Setup(s => s.EnsureRegattaFleetSeriesAsync(ClubInitials, It.IsAny<Guid>(), It.IsAny<Guid>(),
                It.IsAny<string>()))
            .ThrowsAsync(new SailScores.Core.Services.RaceSetRuleException("The fleet's races in this regatta aren't heats."));

        var result = await _controller.RegattaFleet(ClubInitials, Guid.NewGuid(), Guid.NewGuid());

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task RegattaFleet_UnexpectedError_IsNotHiddenAsNotFound()
    {
        _pageService.Setup(s => s.EnsureRegattaFleetSeriesAsync(ClubInitials, It.IsAny<Guid>(), It.IsAny<Guid>(),
                It.IsAny<string>()))
            .ThrowsAsync(new InvalidOperationException("A query failed."));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _controller.RegattaFleet(ClubInitials, Guid.NewGuid(), Guid.NewGuid()));
    }
}
