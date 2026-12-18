using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using SailScores.Core.Model;
using SailScores.Test.Unit.Utilities;
using SailScores.Web.Controllers;
using SailScores.Web.Models.SailScores;
using SailScores.Web.Services;
using SailScores.Web.Services.Interfaces;
using System;
using System.Collections.Generic;
using System.Security.Claims;
using System.Threading.Tasks;
using Xunit;

namespace SailScores.Test.Unit.Web.Controllers;

public class AdminControllerTests
{
    private const string ClubInitials = "LHYC";
    private readonly Mock<IAdminService> _adminServiceMock = new();
    private readonly AdminController _controller;

    public AdminControllerTests()
    {
        _controller = new AdminController(
            _adminServiceMock.Object,
            new Mock<IAuthorizationService>().Object,
            new Mock<IAdminTipService>().Object,
            MapperBuilder.GetSailScoresMapper())
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal() }
            }
        };
    }

    private static AdminViewModel MakeClub() => new()
    {
        Id = Guid.NewGuid(),
        Name = "Lake Harriet Yacht Club",
        Initials = ClubInitials,
        Latitude = 44.92m,
        Longitude = -93.3053m,
        TemperatureUnits = "Fahrenheit",
        SpeedUnits = "knots",
        BoatClasses = new List<BoatClassDeleteViewModel>
        {
            new() { Id = Guid.NewGuid(), Name = "MC", IsDeletable = true },
            new() { Id = Guid.NewGuid(), Name = "ILCA", IsDeletable = false, PreventDeleteReason = "Fleet has races assigned." }
        },
        Seasons = new List<SeasonDeleteViewModel>
        {
            new() { Id = Guid.NewGuid(), Name = "2026", IsDeletable = true }
        },
        ScoringSystems = new List<ScoringSystemDeleteViewModel>
        {
            new() { Id = Guid.NewGuid(), Name = "Club system", IsDeletable = true }
        }
    };

    [Fact]
    public async Task Edit_Get_KeepsDeleteFlags()
    {
        _adminServiceMock.Setup(s => s.GetClubForEdit(ClubInitials)).ReturnsAsync(MakeClub());

        var result = await _controller.Edit(ClubInitials);

        var model = Assert.IsType<AdminEditViewModel>(Assert.IsType<ViewResult>(result).Model);
        Assert.True(model.BoatClasses[0].IsDeletable);
        Assert.False(model.BoatClasses[1].IsDeletable);
        Assert.Equal("Fleet has races assigned.", model.BoatClasses[1].PreventDeleteReason);
        Assert.True(model.Seasons[0].IsDeletable);
        Assert.True(model.ScoringSystems[0].IsDeletable);
    }

    [Fact]
    public async Task SetCustomCompetitorFieldsEnabled_KeepsWeatherSettings()
    {
        _adminServiceMock.Setup(s => s.GetClubForEdit(ClubInitials)).ReturnsAsync(MakeClub());
        Club saved = null;
        _adminServiceMock.Setup(s => s.UpdateClub(It.IsAny<Club>()))
            .Callback<Club>(c => saved = c)
            .Returns(Task.CompletedTask);

        await _controller.SetCustomCompetitorFieldsEnabled(ClubInitials, true);

        Assert.NotNull(saved);
        Assert.True(saved.EnableCustomCompetitorFields);
        Assert.Equal(44.92m, saved.WeatherSettings.Latitude);
        Assert.Equal(-93.3053m, saved.WeatherSettings.Longitude);
        Assert.Equal("Fahrenheit", saved.WeatherSettings.TemperatureUnits);
        Assert.Equal("knots", saved.WeatherSettings.WindSpeedUnits);
    }
}
