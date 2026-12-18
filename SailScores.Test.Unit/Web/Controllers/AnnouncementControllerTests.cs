using System;
using System.Threading.Tasks;
using AutoMapper;
using Ganss.Xss;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Moq;
using SailScores.Core.Model;
using SailScores.Identity.Entities;
using SailScores.Web.Controllers;
using SailScores.Web.Services;
using SailScores.Web.Services.Interfaces;
using Xunit;
using IAuthorizationService = SailScores.Web.Services.Interfaces.IAuthorizationService;

namespace SailScores.Test.Unit.Web.Controllers;

public class AnnouncementControllerTests
{
    private const string ClubInitials = "LHYC";
    private readonly Guid _clubId = Guid.NewGuid();
    private readonly Guid _announcementId = Guid.NewGuid();
    private readonly Guid _otherClubAnnouncementId = Guid.NewGuid();
    private readonly Mock<IAnnouncementService> _announcementServiceMock;
    private readonly AnnouncementController _controller;

    public AnnouncementControllerTests()
    {
        var clubServiceMock = new Mock<SailScores.Core.Services.IClubService>();
        clubServiceMock
            .Setup(c => c.GetClubId(ClubInitials))
            .ReturnsAsync(_clubId);

        _announcementServiceMock = new Mock<IAnnouncementService>();
        _announcementServiceMock
            .Setup(s => s.GetAnnouncement(_announcementId))
            .ReturnsAsync(new Announcement { Id = _announcementId, ClubId = _clubId });
        _announcementServiceMock
            .Setup(s => s.GetAnnouncement(_otherClubAnnouncementId))
            .ReturnsAsync(new Announcement { Id = _otherClubAnnouncementId, ClubId = Guid.NewGuid() });
        // The core service uses SingleAsync, which throws when the announcement doesn't exist.
        _announcementServiceMock
            .Setup(s => s.GetAnnouncement(It.Is<Guid>(id =>
                id != _announcementId && id != _otherClubAnnouncementId)))
            .ThrowsAsync(new InvalidOperationException("Sequence contains no elements"));

        var userManagerMock = new Mock<UserManager<ApplicationUser>>(
            new Mock<IUserStore<ApplicationUser>>().Object,
            null, null, null, null, null, null, null, null);

        _controller = new AnnouncementController(
            clubServiceMock.Object,
            _announcementServiceMock.Object,
            new Mock<IAuthorizationService>().Object,
            userManagerMock.Object,
            new Mock<IHtmlSanitizer>().Object,
            new Mock<IMapper>().Object,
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

    [Fact]
    public async Task PostDelete_AnnouncementFromAnotherClub_ReturnsUnauthorizedAndDoesNotDelete()
    {
        var result = await _controller.PostDelete(ClubInitials, _otherClubAnnouncementId, "/LHYC/Admin");

        Assert.IsType<UnauthorizedResult>(result);
        _announcementServiceMock.Verify(s => s.Delete(It.IsAny<Guid>()), Times.Never);
    }

    [Fact]
    public async Task PostDelete_AnnouncementMissing_ReturnsUnauthorizedAndDoesNotDelete()
    {
        var result = await _controller.PostDelete(ClubInitials, Guid.NewGuid(), null);

        Assert.IsType<UnauthorizedResult>(result);
        _announcementServiceMock.Verify(s => s.Delete(It.IsAny<Guid>()), Times.Never);
    }

    [Theory]
    [InlineData("https://evil.example/")]
    [InlineData("javascript:alert(1)")]
    public async Task PostDelete_ReturnUrlOffSite_DeletesAndRedirectsToAdmin(string returnUrl)
    {
        var result = await _controller.PostDelete(ClubInitials, _announcementId, returnUrl);

        _announcementServiceMock.Verify(s => s.Delete(_announcementId), Times.Once);
        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("Index", redirect.ActionName);
        Assert.Equal("Admin", redirect.ControllerName);
    }

    [Fact]
    public async Task PostDelete_LocalReturnUrl_RedirectsToReturnUrl()
    {
        var result = await _controller.PostDelete(ClubInitials, _announcementId, "/LHYC/Regatta/2026/spring");

        var redirect = Assert.IsType<LocalRedirectResult>(result);
        Assert.Equal("/LHYC/Regatta/2026/spring", redirect.Url);
    }

    [Fact]
    public async Task Delete_AnnouncementFromAnotherClub_ReturnsUnauthorized()
    {
        var result = await _controller.Delete(ClubInitials, _otherClubAnnouncementId);

        Assert.IsType<UnauthorizedResult>(result);
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("https://evil.example/")]
    public async Task Delete_ReturnUrlOffSite_LeavesCancelLinkUnset(string returnUrl)
    {
        var result = await _controller.Delete(ClubInitials, _announcementId, returnUrl);

        var view = Assert.IsType<ViewResult>(result);
        Assert.Null(view.ViewData["ReturnUrl"]);
    }

    [Fact]
    public async Task Delete_LocalReturnUrl_KeepsCancelLink()
    {
        var result = await _controller.Delete(ClubInitials, _announcementId, "/LHYC/Regatta/2026/spring");

        var view = Assert.IsType<ViewResult>(result);
        Assert.Equal("/LHYC/Regatta/2026/spring", view.ViewData["ReturnUrl"]);
    }
}
