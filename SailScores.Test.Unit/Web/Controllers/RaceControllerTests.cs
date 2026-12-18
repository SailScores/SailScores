using AutoMapper;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Moq;
using SailScores.Identity.Entities;
using SailScores.Web.Controllers;
using SailScores.Web.Models.SailScores;
using SailScores.Web.Services;
using SailScores.Web.Services.Interfaces;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Security.Claims;
using System.Threading.Tasks;
using Xunit;

namespace SailScores.Test.Unit.Web.Controllers;

public class RaceControllerTests
{
    private const string SiteHost = "sailscores.test";
    private const string PreferredHost = "www.sailscores.test";

    private readonly Guid _clubId = Guid.NewGuid();
    private readonly Mock<IRaceService> _raceServiceMock = new();
    private readonly Mock<IRaceSetPageService> _raceSetPageServiceMock = new();
    private readonly Mock<ITeamPageService> _teamPageServiceMock = new();
    private readonly Mock<UserManager<ApplicationUser>> _userManagerMock;
    private readonly RaceController _controller;

    public RaceControllerTests()
    {
        _userManagerMock = new Mock<UserManager<ApplicationUser>>(
            Mock.Of<IUserStore<ApplicationUser>>(),
            null, null, null, null, null, null, null, null);
        _userManagerMock
            .Setup(u => u.GetUserAsync(It.IsAny<ClaimsPrincipal>()))
            .ReturnsAsync(new ApplicationUser { FirstName = "Test", LastName = "User" });

        var clubServiceMock = ControllerTestUtilities.MakeCoreClubServiceMock();
        clubServiceMock.Setup(c => c.GetClubId(It.IsAny<string>())).ReturnsAsync(_clubId);

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string> { ["PreferredHost"] = PreferredHost })
            .Build();

        _controller = new RaceController(
            clubServiceMock.Object,
            _raceServiceMock.Object,
            Mock.Of<IAuthorizationService>(),
            Mock.Of<IAdminTipService>(),
            _userManagerMock.Object,
            Mock.Of<ISpeechService>(),
            Mock.Of<IMapper>(),
            new RedirectHelper(new AppSettingsService(configuration)),
            Mock.Of<ILogger<RaceController>>(),
            _raceSetPageServiceMock.Object,
            _teamPageServiceMock.Object);

        var httpContext = new DefaultHttpContext();
        httpContext.Request.Host = new HostString(SiteHost);
        _controller.ControllerContext = new ControllerContext { HttpContext = httpContext };

        var urlHelperMock = new Mock<IUrlHelper>();
        urlHelperMock
            .Setup(u => u.IsLocalUrl(It.IsAny<string>()))
            .Returns((string url) => url != null && url.StartsWith('/') && !url.StartsWith("//"));
        _controller.Url = urlHelperMock.Object;
    }

    [Fact]
    public async Task Index_FiltersNotValidForSeason_ReturnsNotFound()
    {
        _raceServiceMock
            .Setup(r => r.GetAllRaceSummariesAsync("LHYC", "2026", "1999-01", null, true, true))
            .ReturnsAsync((RaceSummaryListViewModel)null);

        var result = await _controller.Index("lhyc", "2026", month: "1999-01");

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task Index_WithFilters_PassesThemToService()
    {
        var races = new RaceSummaryListViewModel();
        _raceServiceMock
            .Setup(r => r.GetAllRaceSummariesAsync("LHYC", "2026", "2026-07", "lasers", true, true))
            .ReturnsAsync(races);

        var result = await _controller.Index("lhyc", "2026", "2026-07", "lasers");

        var view = Assert.IsType<ViewResult>(result);
        var model = Assert.IsType<ClubItemViewModel<RaceSummaryListViewModel>>(view.Model);
        Assert.Same(races, model.Item);
    }

    [Fact]
    public async Task Create_Post_AddAnother_RedirectsToCreateWithSavedRace()
    {
        var savedRaceId = SetupSaveAssignsId();

        var result = await _controller.Create("TEST", new RaceWithOptionsViewModel(), addAnother: true);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(RaceController.Create), redirect.ActionName);
        Assert.Null(redirect.ControllerName);
        Assert.Equal("TEST", redirect.RouteValues["clubInitials"]);
        Assert.Equal(savedRaceId, redirect.RouteValues["previousRaceId"]);
    }

    [Fact]
    public async Task Create_Post_AddAnother_KeepsReturnUrlAndIncludeInactive()
    {
        SetupSaveAssignsId();

        var result = await _controller.Create(
            "TEST",
            new RaceWithOptionsViewModel(),
            addAnother: true,
            includeInactive: true,
            returnUrl: "/TEST/Series");

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.True(Assert.IsType<bool>(redirect.RouteValues["includeInactive"]));
        Assert.Equal("/TEST/Series", redirect.RouteValues["returnUrl"]);
    }

    [Fact]
    public async Task Create_Post_NoAddAnotherOrReturnUrl_RedirectsToAdmin()
    {
        SetupSaveAssignsId();

        var result = await _controller.Create("TEST", new RaceWithOptionsViewModel());

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("Index", redirect.ActionName);
        Assert.Equal("Admin", redirect.ControllerName);
    }

    [Fact]
    public async Task Create_Post_NoAddAnotherWithReturnUrl_RedirectsToReturnUrl()
    {
        SetupSaveAssignsId();

        var result = await _controller.Create(
            "TEST",
            new RaceWithOptionsViewModel(),
            returnUrl: "/TEST/Series");

        var redirect = Assert.IsType<LocalRedirectResult>(result);
        Assert.Equal("/TEST/Series", redirect.Url);
    }

    [Theory]
    [InlineData("https://elsewhere.example/phish")]
    [InlineData("//elsewhere.example/phish")]
    [InlineData("javascript:alert(1)")]
    [InlineData("https://sailscores.test@elsewhere.example/")]
    public async Task Create_Post_UnsafeReturnUrl_RedirectsToAdmin(string returnUrl)
    {
        SetupSaveAssignsId();

        var result = await _controller.Create("TEST", new RaceWithOptionsViewModel(), returnUrl: returnUrl);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("Admin", redirect.ControllerName);
    }

    // The race and club pages build their returnUrl with AppSettingsService.GetPreferredUri.
    [Theory]
    [InlineData("https://" + SiteHost + "/TEST/Race/2026")]
    [InlineData("https://" + PreferredHost + "/TEST/Race/2026")]
    public async Task Create_Post_AbsoluteUrlOnThisSite_RedirectsToItsLocalPart(string returnUrl)
    {
        SetupSaveAssignsId();

        var result = await _controller.Create("TEST", new RaceWithOptionsViewModel(), returnUrl: returnUrl);

        var redirect = Assert.IsType<LocalRedirectResult>(result);
        Assert.Equal("/TEST/Race/2026", redirect.Url);
    }

    [Fact]
    public async Task Create_Post_AddAnotherWithUnsafeReturnUrl_DropsReturnUrl()
    {
        SetupSaveAssignsId();

        var result = await _controller.Create(
            "TEST",
            new RaceWithOptionsViewModel(),
            addAnother: true,
            returnUrl: "https://elsewhere.example/phish");

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Null(redirect.RouteValues["returnUrl"]);
    }

    [Theory]
    [InlineData("javascript:alert(1)", null)]
    [InlineData("https://elsewhere.example/phish", null)]
    [InlineData("/TEST/Race", "/TEST/Race")]
    public async Task Create_Get_ReturnUrl_OnlyPassesSafeUrlToView(string returnUrl, string expected)
    {
        _raceServiceMock
            .Setup(r => r.GetBlankRaceWithOptions("TEST", null, null, null, false))
            .ReturnsAsync(new RaceWithOptionsViewModel());

        var result = await _controller.Create("TEST", null, null, returnUrl: returnUrl);

        var view = Assert.IsType<ViewResult>(result);
        Assert.Equal(expected, view.ViewData["ReturnUrl"]);
    }

    [Fact]
    public async Task Create_Post_SaveThrows_ReturnsFormWithEntriesAndError()
    {
        var race = new RaceWithOptionsViewModel();
        var fixedUpRace = new RaceWithOptionsViewModel();
        _raceServiceMock
            .Setup(r => r.SaveAsync(race))
            .ThrowsAsync(new InvalidOperationException("Database unavailable"));
        _raceServiceMock
            .Setup(r => r.FixupRaceWithOptions("TEST", race, false))
            .ReturnsAsync(fixedUpRace);

        var result = await _controller.Create("TEST", race, addAnother: true);

        var view = Assert.IsType<ViewResult>(result);
        Assert.Same(fixedUpRace, view.Model);
        Assert.False(_controller.ModelState.IsValid);
    }

    [Fact]
    public async Task Create_Post_InvalidModel_ReturnsFormWithoutSaving()
    {
        var race = new RaceWithOptionsViewModel();
        var fixedUpRace = new RaceWithOptionsViewModel();
        _controller.ModelState.AddModelError("StartTime", "Invalid");
        _raceServiceMock
            .Setup(r => r.FixupRaceWithOptions("TEST", race, false))
            .ReturnsAsync(fixedUpRace);

        var result = await _controller.Create("TEST", race, addAnother: true);

        var view = Assert.IsType<ViewResult>(result);
        Assert.Same(fixedUpRace, view.Model);
        _raceServiceMock.Verify(r => r.SaveAsync(It.IsAny<RaceWithOptionsViewModel>()), Times.Never);
    }

    private (Guid red, Guid blue) SetupTeamRace(Guid regattaId)
    {
        var red = Guid.NewGuid();
        var blue = Guid.NewGuid();
        _teamPageServiceMock
            .Setup(s => s.GetRaceEntryAsync(It.IsAny<Guid>(), regattaId, It.IsAny<Guid?>(), It.IsAny<Guid?>()))
            .ReturnsAsync(new TeamRaceEntryViewModel
            {
                RegattaId = regattaId,
                Teams = [new() { Id = red, Name = "Red" }, new() { Id = blue, Name = "Blue" }]
            });
        return (red, blue);
    }

    [Fact]
    public async Task Create_Post_TeamRaceSameTeamOnBothSides_ReturnsFormWithoutSaving()
    {
        var regattaId = Guid.NewGuid();
        var (red, _) = SetupTeamRace(regattaId);
        var race = new RaceWithOptionsViewModel { RegattaId = regattaId, PortTeamId = red, StarboardTeamId = red };
        _raceServiceMock
            .Setup(r => r.FixupRaceWithOptions("TEST", race, false))
            .ReturnsAsync(race);

        var result = await _controller.Create("TEST", race);

        var view = Assert.IsType<ViewResult>(result);
        Assert.NotNull(((RaceWithOptionsViewModel)view.Model).TeamRace);
        Assert.False(_controller.ModelState.IsValid);
        _raceServiceMock.Verify(r => r.SaveAsync(It.IsAny<RaceWithOptionsViewModel>()), Times.Never);
    }

    [Fact]
    public async Task Create_Post_TeamRace_SavesTheSidesAndFlight()
    {
        var regattaId = Guid.NewGuid();
        var (red, blue) = SetupTeamRace(regattaId);
        var savedRaceId = SetupSaveAssignsId();
        var race = new RaceWithOptionsViewModel
        {
            RegattaId = regattaId, PortTeamId = red, StarboardTeamId = blue, Flight = 2
        };

        await _controller.Create("TEST", race);

        _teamPageServiceMock.Verify(s => s.SaveRaceSidesAsync(savedRaceId, red, blue, 2, It.IsAny<string>()), Times.Once);
    }

    [Fact]
    public async Task Create_Post_NotATeamRace_DoesNotSetSides()
    {
        SetupSaveAssignsId();

        await _controller.Create("TEST", new RaceWithOptionsViewModel());

        _teamPageServiceMock.Verify(
            s => s.SaveRaceSidesAsync(It.IsAny<Guid>(), It.IsAny<Guid?>(), It.IsAny<Guid?>(), It.IsAny<int?>(), It.IsAny<string>()),
            Times.Never);
    }

    [Fact]
    public async Task Edit_Post_TeamRaceWithoutReturnUrl_RedirectsToTheRegatta()
    {
        var regattaId = Guid.NewGuid();
        var (red, blue) = SetupTeamRace(regattaId);
        var id = SetupExistingRace(_clubId, regattaId);
        _teamPageServiceMock
            .Setup(s => s.GetRegattaPathAsync("TEST", regattaId))
            .ReturnsAsync("/TEST/Regatta/2026/team-cup");

        var result = await _controller.Edit("TEST", id,
            new RaceWithOptionsViewModel { PortTeamId = red, StarboardTeamId = blue });

        var redirect = Assert.IsType<LocalRedirectResult>(result);
        Assert.Equal("/TEST/Regatta/2026/team-cup", redirect.Url);
    }

    [Fact]
    public async Task Edit_Post_TeamRaceWithReturnUrl_RedirectsThere()
    {
        var regattaId = Guid.NewGuid();
        var (red, blue) = SetupTeamRace(regattaId);
        var id = SetupExistingRace(_clubId, regattaId);

        var result = await _controller.Edit("TEST", id,
            new RaceWithOptionsViewModel { PortTeamId = red, StarboardTeamId = blue },
            returnUrl: "/TEST/2026/round-robin-1");

        var redirect = Assert.IsType<LocalRedirectResult>(result);
        Assert.Equal("/TEST/2026/round-robin-1", redirect.Url);
    }

    [Fact]
    public async Task Edit_Post_RaceFromAnotherClub_ReturnsUnauthorized()
    {
        var id = SetupExistingRace(Guid.NewGuid());

        var result = await _controller.Edit("TEST", id, new RaceWithOptionsViewModel { ClubId = _clubId });

        Assert.IsType<UnauthorizedResult>(result);
        _raceServiceMock.Verify(r => r.SaveAsync(It.IsAny<RaceWithOptionsViewModel>()), Times.Never);
    }

    [Fact]
    public async Task Edit_Post_UnknownRace_ReturnsNotFound()
    {
        var id = Guid.NewGuid();
        _raceServiceMock
            .Setup(r => r.GetSingleRaceDetailsAsync("TEST", id))
            .ReturnsAsync((RaceViewModel)null);

        var result = await _controller.Edit("TEST", id, new RaceWithOptionsViewModel());

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task Edit_Post_PostedIdsDifferFromRoute_SavesRouteRaceInThisClub()
    {
        var id = SetupExistingRace(_clubId);
        var race = new RaceWithOptionsViewModel { Id = Guid.NewGuid(), ClubId = Guid.NewGuid() };

        await _controller.Edit("TEST", id, race);

        _raceServiceMock.Verify(
            r => r.SaveAsync(It.Is<RaceWithOptionsViewModel>(v => v.Id == id && v.ClubId == _clubId)),
            Times.Once);
    }

    // A heat stays in its RaceSet and series whatever the form posts.
    [Fact]
    public async Task Edit_Post_Heat_KeepsItsRaceSetFromTheDatabase()
    {
        var id = Guid.NewGuid();
        var raceSetId = Guid.NewGuid();
        var seriesId = Guid.NewGuid();
        _raceServiceMock
            .Setup(r => r.GetSingleRaceDetailsAsync("TEST", id))
            .ReturnsAsync(new RaceViewModel
            {
                Id = id, ClubId = _clubId, RaceSetId = raceSetId, StartName = "B", StartRank = 2,
                Series = new List<SailScores.Core.Model.Series> { new() { Id = seriesId } }
            });

        await _controller.Edit("TEST", id, new RaceWithOptionsViewModel { RaceSetId = Guid.NewGuid(), SeriesIds = new List<Guid>() });

        _raceServiceMock.Verify(r => r.SaveAsync(It.Is<RaceWithOptionsViewModel>(v =>
            v.RaceSetId == raceSetId && v.StartName == "B" && v.StartRank == 2
            && v.SeriesIds.Contains(seriesId))), Times.Once);
    }

    [Fact]
    public async Task Edit_Post_HeatSaveFails_FormShowsTheHeat()
    {
        var id = Guid.NewGuid();
        var raceSetId = Guid.NewGuid();
        _raceServiceMock
            .Setup(r => r.GetSingleRaceDetailsAsync("TEST", id))
            .ReturnsAsync(new RaceViewModel { Id = id, ClubId = _clubId, RaceSetId = raceSetId });
        _raceServiceMock
            .Setup(r => r.SaveAsync(It.IsAny<RaceWithOptionsViewModel>()))
            .ThrowsAsync(new InvalidOperationException("Database unavailable"));
        _raceServiceMock
            .Setup(r => r.FixupRaceWithOptions("TEST", It.IsAny<RaceWithOptionsViewModel>(), false))
            .ReturnsAsync((string _, RaceWithOptionsViewModel r, bool _) => r);
        var heat = new HeatEntryViewModel { StartName = "B" };
        _raceSetPageServiceMock.Setup(s => s.GetHeatEntryAsync("TEST", raceSetId, id)).ReturnsAsync(heat);

        var result = await _controller.Edit("TEST", id, new RaceWithOptionsViewModel());

        var model = Assert.IsType<RaceWithOptionsViewModel>(Assert.IsType<ViewResult>(result).Model);
        Assert.Same(heat, model.Heat);
    }

    // The heat's series is added for the save only. The form shown again doesn't select it,
    // as the form first shown didn't (a regatta series isn't offered).
    [Fact]
    public async Task Edit_Post_HeatSaveFails_FormKeepsThePostedSeries()
    {
        var id = Guid.NewGuid();
        var regattaSeriesId = Guid.NewGuid();
        _raceServiceMock
            .Setup(r => r.GetSingleRaceDetailsAsync("TEST", id))
            .ReturnsAsync(new RaceViewModel
            {
                Id = id, ClubId = _clubId, RaceSetId = Guid.NewGuid(),
                Series = new List<SailScores.Core.Model.Series> { new() { Id = regattaSeriesId } }
            });
        List<Guid> savedSeriesIds = null;
        _raceServiceMock
            .Setup(r => r.SaveAsync(It.IsAny<RaceWithOptionsViewModel>()))
            .Callback((RaceWithOptionsViewModel r) => savedSeriesIds = r.SeriesIds?.ToList())
            .ThrowsAsync(new InvalidOperationException("Scoring failed"));
        List<Guid> fixupSeriesIds = null;
        _raceServiceMock
            .Setup(r => r.FixupRaceWithOptions("TEST", It.IsAny<RaceWithOptionsViewModel>(), false))
            .Callback((string _, RaceWithOptionsViewModel r, bool _) => fixupSeriesIds = r.SeriesIds?.ToList())
            .ReturnsAsync((string _, RaceWithOptionsViewModel r, bool _) => r);

        await _controller.Edit("TEST", id, new RaceWithOptionsViewModel { SeriesIds = new List<Guid>() });

        Assert.Equal(new[] { regattaSeriesId }, savedSeriesIds);
        Assert.NotNull(fixupSeriesIds);
        Assert.Empty(fixupSeriesIds);
    }

    [Fact]
    public async Task Edit_Post_SaveThrows_ReturnsFormWithEntriesAndError()
    {
        var id = SetupExistingRace(_clubId);
        var race = new RaceWithOptionsViewModel();
        var fixedUpRace = new RaceWithOptionsViewModel();
        _raceServiceMock
            .Setup(r => r.SaveAsync(race))
            .ThrowsAsync(new InvalidOperationException("Database unavailable"));
        _raceServiceMock
            .Setup(r => r.FixupRaceWithOptions("TEST", race, false))
            .ReturnsAsync(fixedUpRace);

        var result = await _controller.Edit("TEST", id, race);

        var view = Assert.IsType<ViewResult>(result);
        Assert.Same(fixedUpRace, view.Model);
        Assert.False(_controller.ModelState.IsValid);
    }

    [Fact]
    public async Task PostDelete_RaceFromAnotherClub_ReturnsUnauthorized()
    {
        var id = SetupExistingRace(Guid.NewGuid());

        var result = await _controller.PostDelete("TEST", id);

        Assert.IsType<UnauthorizedResult>(result);
        _raceServiceMock.Verify(r => r.Delete(It.IsAny<Guid>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task PostDelete_RaceFromThisClub_DeletesRace()
    {
        var id = SetupExistingRace(_clubId);

        await _controller.PostDelete("TEST", id);

        _raceServiceMock.Verify(r => r.Delete(id, It.IsAny<string>()), Times.Once);
    }

    [Fact]
    public async Task Create_Get_PreviousRace_ShowsNextRaceForm()
    {
        var previousRaceId = Guid.NewGuid();
        var nextRace = new RaceWithOptionsViewModel { PreviousRaceId = previousRaceId };
        _raceServiceMock
            .Setup(r => r.GetNextRaceWithOptions("TEST", previousRaceId, false))
            .ReturnsAsync(nextRace);

        var result = await _controller.Create("TEST", null, null, previousRaceId);

        var view = Assert.IsType<ViewResult>(result);
        Assert.Same(nextRace, view.Model);
        _raceServiceMock.Verify(
            r => r.GetBlankRaceWithOptions(
                It.IsAny<string>(),
                It.IsAny<Guid?>(),
                It.IsAny<Guid?>(),
                It.IsAny<Guid?>(),
                It.IsAny<bool>()),
            Times.Never);
    }

    [Fact]
    public async Task Create_Get_PreviousRaceNotUsable_ShowsBlankForm()
    {
        var previousRaceId = Guid.NewGuid();
        var blankRace = new RaceWithOptionsViewModel();
        _raceServiceMock
            .Setup(r => r.GetNextRaceWithOptions("TEST", previousRaceId, false))
            .ReturnsAsync((RaceWithOptionsViewModel)null);
        _raceServiceMock
            .Setup(r => r.GetBlankRaceWithOptions("TEST", null, null, null, false))
            .ReturnsAsync(blankRace);

        var result = await _controller.Create("TEST", null, null, previousRaceId);

        var view = Assert.IsType<ViewResult>(result);
        var model = Assert.IsType<RaceWithOptionsViewModel>(view.Model);
        Assert.Same(blankRace, model);
        Assert.Null(model.PreviousRaceId);
    }

    [Theory]
    [InlineData(nameof(RaceWithOptionsViewModel.PreviousRaceFleetId))]
    public void PreviousRaceDetails_FromClient_AreNotBound(string propertyName)
    {
        var property = typeof(RaceWithOptionsViewModel).GetProperty(propertyName);

        Assert.NotNull(property.GetCustomAttribute<BindNeverAttribute>());
    }

    [Fact]
    public async Task SameDayRace_NoRace_ReturnsNoBoats()
    {
        var result = await _controller.SameDayRace("TEST", Guid.NewGuid(), DateTime.Today);

        Assert.Empty(result.CompetitorIds);
        Assert.Equal(0, result.RaceNumber);
    }

    private Guid SetupExistingRace(Guid clubId, Guid? regattaId = null)
    {
        var id = Guid.NewGuid();
        _raceServiceMock
            .Setup(r => r.GetSingleRaceDetailsAsync("TEST", id))
            .ReturnsAsync(new RaceViewModel
            {
                Id = id,
                ClubId = clubId,
                Regatta = regattaId.HasValue ? new RegattaViewModel { Id = regattaId.Value } : null
            });
        return id;
    }

    private Guid SetupSaveAssignsId()
    {
        var savedRaceId = Guid.NewGuid();
        _raceServiceMock
            .Setup(r => r.SaveAsync(It.IsAny<RaceWithOptionsViewModel>()))
            .Callback<RaceWithOptionsViewModel>(r => r.Id = savedRaceId)
            .Returns(Task.CompletedTask);
        return savedRaceId;
    }
}
