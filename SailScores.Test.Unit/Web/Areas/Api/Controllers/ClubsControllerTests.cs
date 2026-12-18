using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using SailScores.Core.Model.Summary;
using SailScores.Test.Unit.Utilities;
using SailScores.Web.Areas.Api.Controllers;
using SailScores.Web.Services.Interfaces;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Xunit;

namespace SailScores.Test.Unit.Web.Areas.Api.Controllers;

public class ClubsControllerTests
{
    private readonly Mock<SailScores.Core.Services.IClubService> _clubServiceMock = new();
    private readonly Mock<IAuthorizationService> _authServiceMock = new();
    private readonly ClubsController _controller;

    public ClubsControllerTests()
    {
        _controller = new ClubsController(
            _clubServiceMock.Object,
            _authServiceMock.Object,
            MapperBuilder.GetSailScoresMapper())
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal() }
            }
        };
    }

    [Fact]
    public async Task Get_UserCanEditOneClub_ReturnsThatClub()
    {
        var editable = new ClubSummary
        {
            Id = Guid.NewGuid(),
            Name = "Lake Harriet Yacht Club",
            Initials = "LHYC",
            Description = "Sailing on Lake Harriet",
            IsHidden = true
        };
        var other = new ClubSummary { Id = Guid.NewGuid(), Name = "Other", Initials = "OTH" };
        _clubServiceMock.Setup(s => s.GetClubs(true)).ReturnsAsync(new List<ClubSummary> { editable, other });
        _authServiceMock.Setup(s => s.CanUserEdit(It.IsAny<ClaimsPrincipal>(), editable.Id)).ReturnsAsync(true);

        var result = (await _controller.Get()).ToList();

        var club = Assert.Single(result);
        Assert.Equal(editable.Id, club.Id);
        Assert.Equal("Lake Harriet Yacht Club", club.Name);
        Assert.Equal("LHYC", club.Initials);
        Assert.Equal("Sailing on Lake Harriet", club.Description);
        Assert.True(club.IsHidden);
        Assert.Empty(club.FleetIds);
        Assert.Empty(club.ScoringSystemIds);
    }

    [Fact]
    public async Task Get_UserCanEditNoClubs_ReturnsEmptyList()
    {
        _clubServiceMock.Setup(s => s.GetClubs(true)).ReturnsAsync(new List<ClubSummary>
        {
            new() { Id = Guid.NewGuid(), Name = "Other", Initials = "OTH" }
        });

        var result = await _controller.Get();

        Assert.Empty(result);
    }
}
