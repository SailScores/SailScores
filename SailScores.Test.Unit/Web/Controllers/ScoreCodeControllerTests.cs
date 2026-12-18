using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using AutoMapper;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using SailScores.Core.Model;
using SailScores.Core.Services;
using SailScores.Web.Controllers;
using SailScores.Web.Services;
using Xunit;
using IAuthorizationService = SailScores.Web.Services.Interfaces.IAuthorizationService;

namespace SailScores.Test.Unit.Web.Controllers;

public class ScoreCodeControllerTests
{
    private const string ClubInitials = "TST";
    private readonly Guid _clubId = Guid.NewGuid();
    private readonly Guid _scoringSystemId = Guid.NewGuid();
    private readonly Guid _scoreCodeId = Guid.NewGuid();
    private readonly ScoreCodeController _controller;

    public ScoreCodeControllerTests()
    {
        var clubServiceMock = new Mock<IClubService>();
        clubServiceMock
            .Setup(s => s.GetClubId(ClubInitials))
            .ReturnsAsync(_clubId);
        var scoringServiceMock = new Mock<IScoringService>();
        scoringServiceMock
            .Setup(s => s.GetScoringSystemAsync(_scoringSystemId))
            .ReturnsAsync(new ScoringSystem
            {
                Id = _scoringSystemId,
                ClubId = _clubId,
                ScoreCodes = new List<ScoreCode> { new() { Id = _scoreCodeId } }
            });

        _controller = new ScoreCodeController(
            clubServiceMock.Object,
            scoringServiceMock.Object,
            new Mock<IAuthorizationService>().Object,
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

    [Theory]
    [InlineData(null)]
    [InlineData("https://evil.example/")]
    [InlineData("javascript:alert(1)")]
    public async Task PostDelete_ReturnUrlMissingOrOffSite_RedirectsToScoringSystem(string returnUrl)
    {
        var result = await _controller.PostDelete(ClubInitials, _scoreCodeId, _scoringSystemId, returnUrl);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("Edit", redirect.ActionName);
        Assert.Equal("ScoringSystem", redirect.ControllerName);
        Assert.Equal(_scoringSystemId, redirect.RouteValues["id"]);
    }

    [Fact]
    public async Task PostDelete_LocalReturnUrl_RedirectsToReturnUrl()
    {
        var returnUrl = $"/{ClubInitials}/ScoringSystem/Edit/{_scoringSystemId}";

        var result = await _controller.PostDelete(ClubInitials, _scoreCodeId, _scoringSystemId, returnUrl);

        var redirect = Assert.IsType<LocalRedirectResult>(result);
        Assert.Equal(returnUrl, redirect.Url);
    }
}
