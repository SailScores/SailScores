using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using AutoMapper;
using Microsoft.AspNetCore.Mvc;
using Moq;
using SailScores.Core.Model;
using SailScores.Web.Controllers;
using SailScores.Web.Models.SailScores;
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
            Mock.Of<ITeamPageService>());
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
