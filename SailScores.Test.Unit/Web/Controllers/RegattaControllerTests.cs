using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using AutoMapper;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Moq;
using SailScores.Core.Model;
using SailScores.Web.Controllers;
using SailScores.Web.Models.SailScores;
using SailScores.Web.Services;
using SailScores.Web.Services.Interfaces;
using Xunit;

namespace SailScores.Test.Unit.Web.Controllers;

public class RegattaControllerTests
{
    private const string ClubInitials = "LHYC";
    private readonly Guid _clubId = Guid.NewGuid();
    private readonly Mock<IRegattaService> _regattaService = new();
    private readonly Mock<IRaceSetPageService> _raceSetPageService = new();
    private readonly Regatta _regatta;
    private readonly RegattaController _controller;

    public RegattaControllerTests()
    {
        var clubService = ControllerTestUtilities.MakeCoreClubServiceMock();
        clubService.Setup(c => c.GetClubId(ClubInitials)).ReturnsAsync(_clubId);
        _regatta = new Regatta
        {
            Id = Guid.NewGuid(), ClubId = _clubId, ScoringSystemId = Guid.NewGuid(),
            Series = new List<Series> { new() { Id = Guid.NewGuid(), Name = "Nationals Lasers" } }
        };
        _regattaService.Setup(r => r.GetRegattaAsync(_regatta.Id)).ReturnsAsync(_regatta);
        _regattaService.Setup(r => r.GetBlankRegattaWithOptions(_clubId))
            .ReturnsAsync(new RegattaWithOptionsViewModel());
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string> { ["PreferredHost"] = "www.sailscores.com" })
            .Build();
        _controller = new RegattaController(
            _regattaService.Object,
            clubService.Object,
            ControllerTestUtilities.MakeForwarderServiceMock().Object,
            ControllerTestUtilities.MakeAuthServiceMock().Object,
            Mock.Of<IMapper>(),
            Mock.Of<ICustomViewService>(),
            Mock.Of<SailScores.Core.Services.Interfaces.ICompetitorFieldService>(),
            Mock.Of<IRegattaShareService>(),
            _raceSetPageService.Object,
            Mock.Of<ITeamPageService>(),
            new AppSettingsService(configuration));
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Scheme = "https";
        httpContext.Request.Host = new HostString("stage.sailscores.com");
        _controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
    }

    private Regatta ClubRegatta()
    {
        _regatta.Name = "Nationals";
        _regatta.UrlName = "nationals";
        _regatta.Season = new Season { UrlName = "2026" };
        _regatta.StartDate = new DateTime(2026, 7, 10);
        _regatta.EndDate = new DateTime(2026, 7, 12);
        return _regatta;
    }

    [Fact]
    public async Task QrCode_ClubRegatta_SvgImage()
    {
        var regatta = ClubRegatta();

        var result = await _controller.QrCode(ClubInitials, regatta.Id);

        var content = Assert.IsType<ContentResult>(result);
        Assert.Equal("image/svg+xml", content.ContentType);
        Assert.Contains("<svg", content.Content);
    }

    // On the preferred host, so a card printed from stage opens the public site.
    [Fact]
    public async Task QrCard_ClubRegatta_ForThePublicRegattaPage()
    {
        var regatta = ClubRegatta();

        var result = await _controller.QrCard(ClubInitials, regatta.Id);

        var model = Assert.IsType<RegattaQrCardViewModel>(Assert.IsType<ViewResult>(result).Model);
        Assert.Equal("https://www.sailscores.com/LHYC/Regatta/2026/nationals", model.Url);
        Assert.Equal("Nationals", model.RegattaName);
        Assert.Contains("<svg", model.QrCodeSvg);
    }

    [Fact]
    public async Task QrCode_AnotherClubsRegatta_NotFound()
    {
        var regatta = ClubRegatta();
        regatta.ClubId = Guid.NewGuid();

        Assert.IsType<NotFoundResult>(await _controller.QrCode(ClubInitials, regatta.Id));
        Assert.IsType<NotFoundResult>(await _controller.QrCard(ClubInitials, regatta.Id));
    }

    [Fact]
    public async Task QrCode_MissingRegatta_NotFound()
    {
        Assert.IsType<NotFoundResult>(await _controller.QrCode(ClubInitials, Guid.NewGuid()));
    }

    private RegattaWithOptionsViewModel ChangeScoring(bool heatsLost)
    {
        var model = new RegattaWithOptionsViewModel { Id = _regatta.Id, ScoringSystemId = Guid.NewGuid() };
        _raceSetPageService.Setup(s => s.GetRegattaHeatsAsRacesWarningAsync(_regatta, model.ScoringSystemId, model.SeasonId))
            .ReturnsAsync(heatsLost ? "Nationals Lasers has heats." : null);
        return model;
    }

    [Fact]
    public async Task Edit_ScoringChangeLosesHeats_AsksBeforeSaving()
    {
        var model = ChangeScoring(heatsLost: true);

        var result = await _controller.Edit(ClubInitials, model);

        var view = Assert.IsType<ViewResult>(result);
        Assert.Equal("Nationals Lasers has heats.", view.ViewData["HeatsAsRacesWarning"]);
        _regattaService.Verify(r => r.UpdateAsync(It.IsAny<RegattaWithOptionsViewModel>()), Times.Never);
    }

    [Fact]
    public async Task Edit_ScoringChangeConfirmed_Saves()
    {
        var model = ChangeScoring(heatsLost: true);
        model.ConfirmHeatsAsRaces = true;

        await _controller.Edit(ClubInitials, model);

        _regattaService.Verify(r => r.UpdateAsync(model), Times.Once);
    }

    [Fact]
    public async Task Edit_ScoringChangeKeepsHeats_Saves()
    {
        var model = ChangeScoring(heatsLost: false);

        await _controller.Edit(ClubInitials, model);

        _regattaService.Verify(r => r.UpdateAsync(model), Times.Once);
    }

    [Theory]
    [InlineData(false, true, "StartDate")]
    [InlineData(true, false, "EndDate")]
    [InlineData(false, false, "StartDate")]
    public async Task Create_MissingDate_ShowsFormWithoutSaving(bool hasStart, bool hasEnd, string invalidField)
    {
        var model = new RegattaWithOptionsViewModel
        {
            Name = "Nationals",
            StartDate = hasStart ? new DateTime(2027, 6, 1) : null,
            EndDate = hasEnd ? new DateTime(2027, 6, 3) : null
        };

        var result = await _controller.Create(ClubInitials, model);

        Assert.IsType<ViewResult>(result);
        Assert.True(_controller.ModelState[invalidField].Errors.Count > 0);
        _regattaService.Verify(r => r.SaveNewAsync(It.IsAny<RegattaWithOptionsViewModel>()), Times.Never);
    }
}
