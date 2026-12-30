using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using SailScores.Web.Controllers;
using SailScores.Web.Models.SailScores;
using SailScores.Web.Services;
using SailScores.Web.Services.Interfaces;
using System;
using System.Threading.Tasks;
using Xunit;

namespace SailScores.Test.Unit.Web.Controllers;

public class FleetControllerTests
{
    private readonly FleetController _controller;
    private readonly Mock<SailScores.Core.Services.IClubService> _clubServiceMock;
    private readonly Mock<IFleetService> _fleetServiceMock;
    private readonly Mock<IAuthorizationService> _authServiceMock;

    private const string ClubInitials = "LHYC";
    private readonly Guid _clubId;
    private readonly Guid _fleetId = Guid.NewGuid();

    public FleetControllerTests()
    {
        _clubServiceMock = ControllerTestUtilities.MakeCoreClubServiceMock();
        _clubId = Guid.NewGuid();
        _clubServiceMock
            .Setup(c => c.GetClubId(ClubInitials))
            .ReturnsAsync(_clubId);
        _fleetServiceMock = new Mock<IFleetService>();
        _fleetServiceMock
            .Setup(s => s.GetFleet(_fleetId))
            .ReturnsAsync(new SailScores.Core.Model.Fleet { Id = _fleetId, ClubId = _clubId });
        _authServiceMock = ControllerTestUtilities.MakeAuthServiceMock();

        _controller = new FleetController(
            _clubServiceMock.Object,
            _fleetServiceMock.Object,
            _authServiceMock.Object,
            ControllerTestUtilities.MakeRedirectHelper());
        var urlHelperMock = new Mock<IUrlHelper>();
        urlHelperMock
            .Setup(u => u.IsLocalUrl(It.IsAny<string>()))
            .Returns<string>(url => url != null && url.StartsWith("/") && !url.StartsWith("//"));
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Scheme = "https";
        httpContext.Request.Host = new HostString("www.sailscores.com");
        _controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        _controller.Url = urlHelperMock.Object;
    }

    [Theory]
    [InlineData("https://evil.example/")]
    [InlineData("//evil.example/")]
    [InlineData("javascript:alert(1)")]
    [InlineData("https://www.sailscores.com:8443/LHYC/Admin")]
    [InlineData("https://www.sailscores.com//evil.example/")]
    public async Task PostDelete_ReturnUrlOffSite_RedirectsToAdmin(string returnUrl)
    {
        var result = await _controller.PostDelete(ClubInitials, _fleetId, returnUrl);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("Index", redirect.ActionName);
        Assert.Equal("Admin", redirect.ControllerName);
    }

    [Theory]
    [InlineData("/LHYC/Admin", "/LHYC/Admin")]
    [InlineData("https://www.sailscores.com/LHYC/Admin?x=1#fleets", "/LHYC/Admin?x=1#fleets")]
    [InlineData("http://www.sailscores.com/LHYC/Admin", "/LHYC/Admin")]
    public async Task PostDelete_ReturnUrlOnThisSite_RedirectsToLocalUrl(string returnUrl, string expected)
    {
        var result = await _controller.PostDelete(ClubInitials, _fleetId, returnUrl);

        var redirect = Assert.IsType<LocalRedirectResult>(result);
        Assert.Equal(expected, redirect.Url);
    }

    [Fact]
    public async Task PostDelete_FleetFromAnotherClub_ReturnsUnauthorizedAndDoesNotDelete()
    {
        var otherFleetId = Guid.NewGuid();
        _fleetServiceMock
            .Setup(s => s.GetFleet(otherFleetId))
            .ReturnsAsync(new SailScores.Core.Model.Fleet { Id = otherFleetId, ClubId = Guid.NewGuid() });

        var result = await _controller.PostDelete(ClubInitials, otherFleetId, "/LHYC/Admin");

        Assert.IsType<UnauthorizedResult>(result);
        _fleetServiceMock.Verify(s => s.Delete(It.IsAny<Guid>()), Times.Never);
    }

    [Fact]
    public async Task PostDelete_FleetMissing_ReturnsUnauthorizedAndDoesNotDelete()
    {
        var result = await _controller.PostDelete(ClubInitials, Guid.NewGuid(), null);

        Assert.IsType<UnauthorizedResult>(result);
        _fleetServiceMock.Verify(s => s.Delete(It.IsAny<Guid>()), Times.Never);
    }

    [Fact]
    public async Task PostDelete_FleetInThisClub_DeletesFleet()
    {
        await _controller.PostDelete(ClubInitials, _fleetId, null);

        _fleetServiceMock.Verify(s => s.Delete(_fleetId), Times.Once);
    }

    [Fact]
    public async Task Delete_FleetFromAnotherClub_ReturnsUnauthorized()
    {
        var otherFleetId = Guid.NewGuid();
        _fleetServiceMock
            .Setup(s => s.GetFleet(otherFleetId))
            .ReturnsAsync(new SailScores.Core.Model.Fleet { Id = otherFleetId, ClubId = Guid.NewGuid() });

        var result = await _controller.Delete(ClubInitials, otherFleetId);

        Assert.IsType<UnauthorizedResult>(result);
    }

    [Fact]
    public async Task Manage_Always_ReturnsViewWithFleetManagementViewModel()
    {
        var vm = new FleetManagementViewModel();
        _fleetServiceMock
            .Setup(s => s.GetFleetManagementViewModel(ClubInitials))
            .ReturnsAsync(vm);

        var result = await _controller.Manage(ClubInitials);

        var viewResult = Assert.IsType<ViewResult>(result);
        var model = Assert.IsType<FleetManagementViewModel>(viewResult.Model);
        Assert.Equal(ClubInitials, model.ClubInitials);
        _fleetServiceMock.Verify(s => s.GetFleetManagementViewModel(ClubInitials), Times.Once);
    }

    // Create: a club admin creates any fleet; a series scorekeeper only a fleet for one of the
    // club's regattas.
    [Theory]
    [InlineData(true, false, true, true)]
    [InlineData(true, true, false, false)]
    [InlineData(false, true, true, true)]
    [InlineData(false, true, false, false)]
    [InlineData(false, false, true, false)]
    public async Task Create_ByPermissionAndRegatta_AllowedOnlyForAdminsOrScorekeepersOfAClubRegatta(
        bool isAdmin, bool canEditSeries, bool forClubRegatta, bool allowed)
    {
        var regattaId = Guid.NewGuid();
        _authServiceMock.Setup(a => a.IsUserClubAdministrator(It.IsAny<System.Security.Claims.ClaimsPrincipal>(), _clubId))
            .ReturnsAsync(isAdmin);
        _authServiceMock.Setup(a => a.CanUserEditSeries(It.IsAny<System.Security.Claims.ClaimsPrincipal>(), _clubId))
            .ReturnsAsync(canEditSeries);
        _fleetServiceMock.Setup(s => s.IsClubRegattaAsync(_clubId, regattaId)).ReturnsAsync(forClubRegatta);
        _fleetServiceMock.Setup(s => s.GetBlankFleetWithOptionsAsync(ClubInitials, It.IsAny<Guid?>()))
            .ReturnsAsync(new FleetWithOptionsViewModel());

        var result = await _controller.Create(ClubInitials, regattaId);
        var post = await _controller.Create(ClubInitials, new FleetWithOptionsViewModel { RegattaId = regattaId, Name = "Teams" });

        if (allowed)
        {
            Assert.IsType<ViewResult>(result);
            Assert.IsNotType<UnauthorizedResult>(post);
            _fleetServiceMock.Verify(s => s.SaveNew(It.IsAny<FleetWithOptionsViewModel>()), Times.Once);
        }
        else
        {
            Assert.IsType<UnauthorizedResult>(result);
            Assert.IsType<UnauthorizedResult>(post);
            _fleetServiceMock.Verify(s => s.SaveNew(It.IsAny<FleetWithOptionsViewModel>()), Times.Never);
        }
    }

    [Fact]
    public async Task Create_AdminWithoutARegatta_Saves()
    {
        _authServiceMock.Setup(a => a.IsUserClubAdministrator(It.IsAny<System.Security.Claims.ClaimsPrincipal>(), _clubId))
            .ReturnsAsync(true);

        await _controller.Create(ClubInitials, new FleetWithOptionsViewModel { Name = "Teams" });

        _fleetServiceMock.Verify(s => s.SaveNew(It.IsAny<FleetWithOptionsViewModel>()), Times.Once);
    }

    [Fact]
    public async Task Create_ScorekeeperWithoutARegatta_Unauthorized()
    {
        _authServiceMock.Setup(a => a.CanUserEditSeries(It.IsAny<System.Security.Claims.ClaimsPrincipal>(), _clubId))
            .ReturnsAsync(true);

        var result = await _controller.Create(ClubInitials, (Guid?)null);

        Assert.IsType<UnauthorizedResult>(result);
    }
}
