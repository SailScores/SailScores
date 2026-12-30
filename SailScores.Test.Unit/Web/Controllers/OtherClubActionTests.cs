using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Moq;
using SailScores.Core.Model;
using SailScores.Core.Services;
using SailScores.Core.Services.Interfaces;
using SailScores.Identity.Entities;
using SailScores.Web.Controllers;
using SailScores.Web.Models.SailScores;
using SailScores.Web.Services.Interfaces;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Xunit;
using IWebBoatClassService = SailScores.Web.Services.Interfaces.IBoatClassService;
using IWebAdminService = SailScores.Web.Services.Interfaces.IAdminService;
using IWebCompetitorService = SailScores.Web.Services.Interfaces.ICompetitorService;
using IWebDocumentService = SailScores.Web.Services.Interfaces.IDocumentService;
using IWebSeriesService = SailScores.Web.Services.Interfaces.ISeriesService;

using IClubService = SailScores.Core.Services.IClubService;

namespace SailScores.Test.Unit.Web.Controllers;

// Actions that change or delete a record by id refuse one that belongs to another club. The
// saves that take a whole record are checked in the core services: see OtherClubEntityTests.
public class OtherClubActionTests
{
    private const string ClubInitials = "TST";
    private readonly Guid _clubId = Guid.NewGuid();
    private readonly Guid _otherClubId = Guid.NewGuid();
    private readonly Guid _id = Guid.NewGuid();
    private readonly Dictionary<Type, Mock> _mocks = [];

    public OtherClubActionTests()
    {
        MockOf<IClubService>().Setup(s => s.GetClubId(ClubInitials)).ReturnsAsync(_clubId);
        MockOf<SailScores.Web.Services.Interfaces.IClubService>().Setup(s => s.GetClubId(ClubInitials)).ReturnsAsync(_clubId);
    }

    private Mock<T> MockOf<T>() where T : class => (Mock<T>)MockOf(typeof(T));

    private Mock MockOf(Type type)
    {
        if (!_mocks.TryGetValue(type, out var mock))
        {
            mock = (Mock)Activator.CreateInstance(typeof(Mock<>).MakeGenericType(type));
            _mocks[type] = mock;
        }
        return mock;
    }

    private T Make<T>() where T : Controller
    {
        var args = typeof(T).GetConstructors().Single().GetParameters()
            .Select(p => p.ParameterType == typeof(UserManager<ApplicationUser>)
                ? null
                : MockOf(p.ParameterType).Object)
            .ToArray();
        var controller = (T)Activator.CreateInstance(typeof(T), args);
        controller.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() };
        return controller;
    }

    private static void AssertRefused(IActionResult result) =>
        Assert.True(result is UnauthorizedResult or NotFoundResult, $"Got {result?.GetType().Name}");

    [Fact]
    public async Task CompetitorField_OtherClubs_Refused()
    {
        var fields = MockOf<ICompetitorFieldService>();
        fields.Setup(s => s.GetFieldDefinitionAsync(_id))
            .ReturnsAsync(new CompetitorFieldDefinition { Id = _id, ClubId = _otherClubId });
        var controller = Make<CompetitorFieldController>();

        AssertRefused(await controller.Edit(ClubInitials, _id));
        AssertRefused(await controller.Edit(ClubInitials, _id, new CompetitorFieldDefinition()));
        AssertRefused(await controller.Delete(ClubInitials, _id));
        AssertRefused(await controller.Inactivate(ClubInitials, _id));
        AssertRefused(await controller.Reactivate(ClubInitials, _id));
        AssertRefused(await controller.DeletePermanent(ClubInitials, _id));

        fields.Verify(s => s.SetFieldActiveStateAsync(It.IsAny<Guid>(), It.IsAny<bool>()), Times.Never);
        fields.Verify(s => s.DeleteFieldDefinitionPermanentlyAsync(It.IsAny<Guid>()), Times.Never);
    }

    [Fact]
    public async Task CompetitorField_OwnField_Deleted()
    {
        var fields = MockOf<ICompetitorFieldService>();
        fields.Setup(s => s.GetFieldDefinitionAsync(_id))
            .ReturnsAsync(new CompetitorFieldDefinition { Id = _id, ClubId = _clubId });

        await Make<CompetitorFieldController>().DeletePermanent(ClubInitials, _id);

        fields.Verify(s => s.DeleteFieldDefinitionPermanentlyAsync(_id));
    }

    [Fact]
    public async Task User_OtherClubsPermission_Refused()
    {
        var permissions = MockOf<IPermissionService>();
        permissions.Setup(s => s.IsClubPermissionAsync(_clubId, _id)).ReturnsAsync(false);
        var controller = Make<UserController>();

        AssertRefused(await controller.Delete(ClubInitials, _id));
        AssertRefused(await controller.PostDelete(ClubInitials, _id));
        AssertRefused(await controller.Edit(ClubInitials, _id));
        AssertRefused(await controller.Edit(ClubInitials, new UserViewModel { Id = _id }));

        permissions.Verify(s => s.Delete(It.IsAny<Guid>()), Times.Never);
        permissions.Verify(s => s.UpdatePermission(It.IsAny<Guid>(), It.IsAny<UserViewModel>()), Times.Never);
    }

    [Fact]
    public async Task User_OwnClubsPermission_Deleted()
    {
        var permissions = MockOf<IPermissionService>();
        permissions.Setup(s => s.IsClubPermissionAsync(_clubId, _id)).ReturnsAsync(true);

        await Make<UserController>().PostDelete(ClubInitials, _id);

        permissions.Verify(s => s.Delete(_id));
    }

    [Fact]
    public async Task Document_OtherClubs_Refused()
    {
        var documents = MockOf<IWebDocumentService>();
        documents.Setup(s => s.GetSkinnyDocument(_id)).ReturnsAsync(new Document { Id = _id, ClubId = _otherClubId });
        var controller = Make<DocumentController>();

        AssertRefused(await controller.Update(ClubInitials, _id));
        AssertRefused(await controller.Delete(ClubInitials, _id));
        AssertRefused(await controller.PostDelete(ClubInitials, _id));

        documents.Verify(s => s.Delete(It.IsAny<Guid>()), Times.Never);
    }

    [Fact]
    public async Task Series_OtherClubs_Refused()
    {
        var series = MockOf<IWebSeriesService>();
        series.Setup(s => s.GetSeriesAsync(_id)).ReturnsAsync(new Series { Id = _id, ClubId = _otherClubId });
        var controller = Make<SeriesController>();

        AssertRefused(await controller.Edit(ClubInitials, _id));
        AssertRefused(await controller.Delete(ClubInitials, _id));
        AssertRefused(await controller.PostDelete(ClubInitials, _id));

        series.Verify(s => s.DeleteAsync(It.IsAny<Guid>()), Times.Never);
    }

    [Fact]
    public async Task CompetitorNoteAndRatings_OtherClubs_Refused()
    {
        var competitors = MockOf<IWebCompetitorService>();
        var handicaps = MockOf<IHandicapService>();
        competitors.Setup(s => s.GetCompetitorAsync(_id)).ReturnsAsync(new Competitor { Id = _id, ClubId = _otherClubId });
        var controller = Make<CompetitorController>();
        var rating = new CompetitorHandicapViewModel { CompetitorId = _id };

        AssertRefused(await controller.SaveNote(ClubInitials,
            new CompetitorWithOptionsViewModel { Id = _id, NewNote = "Note" }));
        AssertRefused(await controller.AddHandicap(ClubInitials, rating));
        AssertRefused(await controller.EditHandicapEntry(ClubInitials, rating));
        AssertRefused(await controller.DeleteHandicap(ClubInitials, Guid.NewGuid(), _id));

        competitors.Verify(s => s.AddCompetitorNote(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        handicaps.Verify(s => s.SaveCompetitorHandicapAsync(It.IsAny<CompetitorHandicap>()), Times.Never);
        handicaps.Verify(s => s.DeleteCompetitorHandicapAsync(It.IsAny<Guid>()), Times.Never);
    }

    // The competitor is the club's, but the rating is someone else's.
    [Fact]
    public async Task DeleteHandicap_RatingOfAnotherCompetitor_Refused()
    {
        var handicaps = MockOf<IHandicapService>();
        MockOf<IWebCompetitorService>().Setup(s => s.GetCompetitorAsync(_id))
            .ReturnsAsync(new Competitor { Id = _id, ClubId = _clubId });
        handicaps.Setup(s => s.GetCompetitorHandicapsAsync(_id)).ReturnsAsync([]);

        AssertRefused(await Make<CompetitorController>().DeleteHandicap(ClubInitials, Guid.NewGuid(), _id));

        handicaps.Verify(s => s.DeleteCompetitorHandicapAsync(It.IsAny<Guid>()), Times.Never);
    }

    [Fact]
    public async Task ClassRatings_OtherClubs_Refused()
    {
        var handicaps = MockOf<IHandicapService>();
        MockOf<IWebBoatClassService>().Setup(s => s.GetClass(_id))
            .ReturnsAsync(new BoatClass { Id = _id, ClubId = _otherClubId });
        var controller = Make<BoatClassController>();
        var rating = new ClassHandicapViewModel { BoatClassId = _id };

        AssertRefused(await controller.Edit(ClubInitials, _id));
        AssertRefused(await controller.AddHandicap(ClubInitials, _id));
        AssertRefused(await controller.AddHandicap(ClubInitials, rating));
        AssertRefused(await controller.EditHandicapEntry(ClubInitials, rating));
        AssertRefused(await controller.DeleteHandicap(ClubInitials, Guid.NewGuid(), _id));

        handicaps.Verify(s => s.SaveClassHandicapAsync(It.IsAny<ClassHandicap>()), Times.Never);
        handicaps.Verify(s => s.DeleteClassHandicapAsync(It.IsAny<Guid>()), Times.Never);
    }

    [Fact]
    public async Task ResetClub_AnotherClubPosted_ResetsUrlClub()
    {
        var admin = MockOf<IWebAdminService>();
        admin.Setup(s => s.GetClub(ClubInitials)).ReturnsAsync(new AdminViewModel { Id = _clubId, Initials = ClubInitials });
        var controller = Make<AdminController>();
        controller.TempData = Mock.Of<Microsoft.AspNetCore.Mvc.ViewFeatures.ITempDataDictionary>();

        await controller.ResetClub(ClubInitials,
            new ResetClubViewModel { ClubId = _otherClubId, ResetLevel = ResetLevel.FullReset });

        admin.Verify(s => s.ResetClubAsync(_clubId, ResetLevel.FullReset), Times.Once);
        admin.Verify(s => s.ResetClubAsync(_otherClubId, It.IsAny<ResetLevel>()), Times.Never);
    }

    [Fact]
    public async Task AdminEdit_AnotherClubPosted_SavesUrlClub()
    {
        var admin = MockOf<IWebAdminService>();
        admin.Setup(s => s.GetClubForEdit(ClubInitials)).ReturnsAsync(new AdminViewModel { Id = _clubId });

        await Make<AdminController>().Edit(ClubInitials, new AdminEditViewModel { Id = _otherClubId });

        admin.Verify(s => s.UpdateClub(It.Is<Club>(c => c.Id == _clubId)), Times.Once);
    }

    [Fact]
    public async Task Fleet_CreateForOtherClubsRegatta_RefusedForAdmin()
    {
        MockOf<IAuthorizationService>()
            .Setup(s => s.IsUserClubAdministrator(It.IsAny<System.Security.Claims.ClaimsPrincipal>(), _clubId))
            .ReturnsAsync(true);

        AssertRefused(await Make<FleetController>().Create(ClubInitials, new FleetWithOptionsViewModel { RegattaId = _id }));
    }
}
