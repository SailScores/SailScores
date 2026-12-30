using Microsoft.AspNetCore.Mvc;
using Moq;
using SailScores.Core.Model;
using SailScores.Core.Services;
using SailScores.Web.Controllers;
using SailScores.Web.Models.SailScores;
using System;
using System.Threading.Tasks;
using Xunit;
using IAuthorizationService = SailScores.Web.Services.Interfaces.IAuthorizationService;
using IHandicapSystemService = SailScores.Web.Services.Interfaces.IHandicapSystemService;

namespace SailScores.Test.Unit.Web.Controllers;

public class HandicapSystemControllerTests
{
    private const string ClubInitials = "TEST";
    private readonly Guid _clubId = Guid.NewGuid();
    private readonly Mock<IClubService> _clubServiceMock = new();
    private readonly Mock<IHandicapService> _handicapServiceMock = new();
    private readonly HandicapSystemController _controller;

    public HandicapSystemControllerTests()
    {
        _clubServiceMock.Setup(s => s.GetClubId(ClubInitials)).ReturnsAsync(_clubId);
        _controller = new HandicapSystemController(
            _clubServiceMock.Object,
            _handicapServiceMock.Object,
            new Mock<IHandicapSystemService>().Object,
            new Mock<IAuthorizationService>().Object);
    }

    [Fact]
    public async Task Edit_Get_PhrfTotSystem_ShowsAAndB()
    {
        var system = new HandicapSystem
        {
            Id = Guid.NewGuid(), ClubId = _clubId, Name = "PHRF", SystemType = HandicapSystemType.PhrfToT,
            PhrfTotA = 650m, PhrfTotB = 550m
        };
        _handicapServiceMock.Setup(s => s.GetHandicapSystemAsync(system.Id)).ReturnsAsync(system);

        var result = await _controller.Edit(ClubInitials, system.Id);

        var model = Assert.IsType<HandicapSystemViewModel>(Assert.IsType<ViewResult>(result).Model);
        Assert.Equal(650m, model.PhrfTotA);
        Assert.Equal(550m, model.PhrfTotB);
    }

    [Theory]
    [InlineData(HandicapSystemType.PhrfToT, 650, 550)]
    [InlineData(HandicapSystemType.Portsmouth, null, null)]
    public async Task Edit_Post_SavesAAndBOnlyForPhrfTot(
        HandicapSystemType systemType, int? expectedA, int? expectedB)
    {
        HandicapSystem saved = null;
        var id = Guid.NewGuid();
        _handicapServiceMock
            .Setup(s => s.GetHandicapSystemAsync(id))
            .ReturnsAsync(new HandicapSystem { Id = id, ClubId = _clubId });
        _handicapServiceMock
            .Setup(s => s.SaveHandicapSystemAsync(It.IsAny<HandicapSystem>()))
            .Callback<HandicapSystem>(h => saved = h)
            .ReturnsAsync((HandicapSystem h) => h);

        await _controller.Edit(ClubInitials, new HandicapSystemViewModel
        {
            Id = id, ClubId = _clubId, Name = "Club system", SystemType = systemType,
            PhrfTotA = 650m, PhrfTotB = 550m
        });

        Assert.NotNull(saved);
        Assert.Equal((decimal?)expectedA, saved.PhrfTotA);
        Assert.Equal((decimal?)expectedB, saved.PhrfTotB);
    }
}
