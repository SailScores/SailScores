using Microsoft.AspNetCore.Mvc;
using SailScores.Web.Framing;
using SailScores.Web.Models.SailScores;
using SailScores.Web.Services;
using SailScores.Web.Services.Interfaces;
using SailScores.Web.Mapping;

namespace SailScores.Web.Controllers;

public class ClubController : Controller
{
    private readonly IClubService _clubService;
    private readonly IAuthorizationService _authService;

    public ClubController(
        IClubService clubService,
        IAuthorizationService authService)
    {
        _clubService = clubService;
        _authService = authService;
    }

    // This is the main page for clubs: lives at the url: sailscores.com/{clubinitials}
    [AllowFraming]
    public async Task<ActionResult> Index(string clubInitials)
    {
        ViewData["ClubInitials"] = clubInitials;

        var club = await _clubService.GetClubForClubHome(clubInitials);
        var viewModel = club.ToSummaryViewModel();
        viewModel.CanEdit = await _authService.CanUserEdit(User, clubInitials);
        viewModel.IsClubAdmin = viewModel.CanEdit
            && (await _authService.IsUserClubAdministrator(User, club.Id)
                || await _authService.IsUserFullAdmin(User));
        return View(viewModel);
    }
}
