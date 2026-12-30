using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Moq;
using SailScores.Core.Model;
using SailScores.Identity.Entities;
using SailScores.Web.Controllers;
using SailScores.Web.Models.SailScores;
using SailScores.Web.Services;
using SailScores.Web.Services.Interfaces;
using Xunit;
using ISeriesService = SailScores.Web.Services.Interfaces.ISeriesService;

namespace SailScores.Test.Unit.Web.Controllers;

public class SeriesControllerTests
{
    private const string ClubInitials = "LSC";
    private const string SeasonName = "2026";
    private const string SeriesName = "ilca4";

    private readonly Mock<ISeriesService> _seriesService = new();
    private readonly Mock<SailScores.Core.Services.IClubService> _clubService =
        ControllerTestUtilities.MakeCoreClubServiceMock();
    private readonly Mock<ISeriesShareService> _shareService = new();
    private readonly Mock<IRaceSetPageService> _raceSetPageService = new();
    private readonly SeriesController _controller;

    public SeriesControllerTests()
    {
        _seriesService.Setup(s => s.GetSeriesAsync(ClubInitials, SeasonName, SeriesName))
            .ReturnsAsync(new Series { Name = "ILCA 4" });
        _clubService.Setup(c => c.GetMinimalClub(ClubInitials))
            .ReturnsAsync(new Club { Id = Guid.NewGuid(), Name = "Lake Sailing Club" });

        _shareService.Setup(s => s.GetLinkPreview(It.IsAny<Series>(), It.IsAny<Club>()))
            .Returns(new SeriesLinkPreview("Title", "Description", "Meta description"));

        _controller = new SeriesController(
            _seriesService.Object,
            _clubService.Object,
            ControllerTestUtilities.MakeAuthServiceMock().Object,
            ControllerTestUtilities.MakeAdminTipServiceMock().Object,
            Mock.Of<ICsvService>(),
            ControllerTestUtilities.MakeForwarderServiceMock().Object,
            Mock.Of<SailScores.Core.Services.IFleetService>(),
            Mock.Of<SailScores.Core.Services.Interfaces.ISeriesResultsTemplateService>(),
            Mock.Of<SailScores.Core.Services.Interfaces.ICompetitorFieldService>(),
            new Mock<UserManager<ApplicationUser>>(
                Mock.Of<IUserStore<ApplicationUser>>(),
                null, null, null, null, null, null, null, null).Object,
            Mock.Of<IRedirectHelper>(),
            _shareService.Object,
            _raceSetPageService.Object,
            Mock.Of<ITeamPageService>(),
            Mock.Of<IWhatIfService>());
    }

    [Theory]
    [InlineData("current", null, SeriesListFilter.All)]
    [InlineData(null, "MC", SeriesListFilter.All)]
    [InlineData(null, null, SeriesListFilter.Summary)]
    public async Task Index_SeasonFleetOrFilter_ShowsSeasonList(string season, string fleet, SeriesListFilter show)
    {
        _seriesService.Setup(s => s.GetSeasonSeriesListAsync(ClubInitials, season, fleet, show))
            .ReturnsAsync(new SeriesListViewModel { IsFiltered = true, SeasonName = SeasonName });

        var result = await _controller.Index(ClubInitials, season, fleet, show);

        var model = Assert.IsType<SeriesListViewModel>(Assert.IsType<ViewResult>(result).Model);
        Assert.True(model.IsFiltered);
        Assert.Equal(ClubInitials, model.ClubInitials);
        _seriesService.Verify(s => s.GetNonRegattaSeriesSummariesAsync(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task Index_NoFilter_ShowsAllNonRegattaSeries()
    {
        _seriesService.Setup(s => s.GetNonRegattaSeriesSummariesAsync(ClubInitials))
            .ReturnsAsync(new[] { new SeriesSummary { Name = SeriesName } });

        var result = await _controller.Index(ClubInitials);

        var model = Assert.IsType<SeriesListViewModel>(Assert.IsType<ViewResult>(result).Model);
        Assert.False(model.IsFiltered);
        Assert.Equal(SeriesName, Assert.Single(model.List).Name);
    }

    [Fact]
    public async Task Details_SeriesFound_PassesClubNameToView()
    {
        var result = await _controller.Details(ClubInitials, SeasonName, SeriesName);

        var view = Assert.IsType<ViewResult>(result);
        var model = Assert.IsType<ClubItemViewModel<Series>>(view.Model);
        Assert.Equal("Lake Sailing Club", model.ClubName);
    }

    [Fact]
    public async Task Details_SeriesFound_SetsMetaDescriptionFromShareService()
    {
        var result = await _controller.Details(ClubInitials, SeasonName, SeriesName);

        var view = Assert.IsType<ViewResult>(result);
        Assert.Equal("Meta description", view.ViewData["MetaDescription"]);
    }

    [Fact]
    public async Task Details_ImagesOn_PassesTallImageAndCaptionToShareMenu()
    {
        _shareService.Setup(s => s.GetLinkPreview(It.IsAny<Series>(), It.IsAny<Club>()))
            .Returns(new SeriesLinkPreview("Title", "Description", "Meta description")
            {
                ImageVersion = "abc123",
                ImageFileName = "LSC-2026-ilca4-results.png"
            });

        var result = await _controller.Details(ClubInitials, SeasonName, SeriesName);

        var view = Assert.IsType<ViewResult>(result);
        Assert.Equal("/LSC/2026/ilca4/share/abc123/tall.png", view.ViewData["ShareImagePath"]);
        Assert.Equal("LSC-2026-ilca4-results.png", view.ViewData["ShareImageFileName"]);
        Assert.Equal("Title\nDescription", view.ViewData["ShareCaption"]);
    }

    [Fact]
    public async Task Details_ImagesOff_GivesShareMenuNoImage()
    {
        var result = await _controller.Details(ClubInitials, SeasonName, SeriesName);

        var view = Assert.IsType<ViewResult>(result);
        Assert.Null(view.ViewData["ShareImagePath"]);
        Assert.Null(view.ViewData["ogImagePath"]);
        Assert.Equal("Title\nDescription", view.ViewData["ShareCaption"]);
    }

    private (Series Existing, SeriesWithOptionsViewModel Model) HeatsSeriesEdit(SeriesType type)
    {
        var existing = new Series { Id = Guid.NewGuid(), Name = "Nationals", Type = type, ScoringSystemId = Guid.NewGuid() };
        _seriesService.Setup(s => s.GetSeriesAsync(existing.Id)).ReturnsAsync(existing);
        _seriesService.Setup(s => s.GetBlankVmForCreate(ClubInitials)).ReturnsAsync(new SeriesWithOptionsViewModel());
        var model = new SeriesWithOptionsViewModel { Id = existing.Id, Type = type, ScoringSystemId = Guid.NewGuid() };
        _raceSetPageService.Setup(s => s.GetSeriesHeatsAsRacesWarningAsync(existing, model.ScoringSystemId))
            .ReturnsAsync("Nationals has heats.");
        return (existing, model);
    }

    [Fact]
    public async Task Edit_ScoringChangeLosesHeats_AsksBeforeSaving()
    {
        var (_, model) = HeatsSeriesEdit(SeriesType.Standard);

        var result = await _controller.Edit(ClubInitials, model);

        var view = Assert.IsType<ViewResult>(result);
        Assert.Equal("Nationals has heats.", view.ViewData["HeatsAsRacesWarning"]);
        _seriesService.Verify(s => s.Update(It.IsAny<SeriesWithOptionsViewModel>()), Times.Never);
    }

    [Fact]
    public async Task Edit_ScoringChangeConfirmed_DoesNotAskAgain()
    {
        var (_, model) = HeatsSeriesEdit(SeriesType.Standard);
        model.ConfirmHeatsAsRaces = true;

        await _controller.Edit(ClubInitials, model);

        _raceSetPageService.Verify(s => s.GetSeriesHeatsAsRacesWarningAsync(
            It.IsAny<Series>(), It.IsAny<Guid?>()), Times.Never);
    }

    [Fact]
    public async Task Edit_RegattaSeriesLosesHeats_AsksToo()
    {
        // A regatta fleet's own scoring system scores it.
        var (_, model) = HeatsSeriesEdit(SeriesType.Regatta);

        var result = await _controller.Edit(ClubInitials, model);

        Assert.Equal("Nationals has heats.", Assert.IsType<ViewResult>(result).ViewData["HeatsAsRacesWarning"]);
    }
}
