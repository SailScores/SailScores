using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SailScores.Web.Authorization;
using SailScores.Web.Models.SailScores;
using SailScores.Web.Services.Interfaces;
using SailScores.Web.Mapping;
using IAuthorizationService = SailScores.Web.Services.Interfaces.IAuthorizationService;

namespace SailScores.Web.Controllers;

public class FleetController : Controller
{


    private readonly CoreServices.IClubService _clubService;
    private readonly IFleetService _fleetService;
    private readonly IAuthorizationService _authService;
    private readonly IRedirectHelper _redirectHelper;

    public FleetController(
        CoreServices.IClubService clubService,
        IFleetService fleetService,
        IAuthorizationService authService,
        IRedirectHelper redirectHelper)
    {
        _redirectHelper = redirectHelper;
        _clubService = clubService;
        _fleetService = fleetService;
        _authService = authService;
    }

    public async Task<ActionResult> Index(string clubInitials)
    {
        ViewData["ClubInitials"] = clubInitials;

        var fleet = await _fleetService.GetAllFleetSummary(clubInitials);

        return View(new ClubCollectionViewModel<FleetSummary>
        {
            List = fleet,
            ClubInitials = clubInitials
        });
    }

    public async Task<ActionResult> Details(
        string clubInitials,
        string id)
    {
        ViewData["ClubInitials"] = clubInitials;

        var fleet = await _fleetService.GetFleet(clubInitials, id); //id is fleet short name

        return View(new ClubItemViewModel<FleetSummary>
        {
            Item = fleet,
            ClubInitials = clubInitials
        });
    }

    // A club admin creates any fleet; a series scorekeeper, a fleet for one of the club's regattas.
    [Authorize(Policy = AuthorizationPolicies.SeriesScorekeeper)]
    public async Task<ActionResult> Create(
        string clubInitials,
        Guid? regattaId,
        string returnUrl = null)
    {
        if (!await CanCreateAsync(clubInitials, regattaId))
        {
            return Unauthorized();
        }
        ViewData["ReturnUrl"] = returnUrl;
        var vm = await _fleetService.GetBlankFleetWithOptionsAsync(
            clubInitials,
            regattaId);

        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = AuthorizationPolicies.SeriesScorekeeper)]
    public async Task<ActionResult> Create(
        string clubInitials,
        FleetWithOptionsViewModel model,
        string returnUrl = null)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (!await CanCreateAsync(clubInitials, model.RegattaId))
        {
            return Unauthorized();
        }
        ViewData["ReturnUrl"] = returnUrl;
        try
        {
            var clubId = await _clubService.GetClubId(clubInitials);
            model.ClubId = clubId;
            if (!ModelState.IsValid)
            {

                var vmOptions = await _fleetService.GetBlankFleetWithOptionsAsync(
                    clubInitials,
                    model.RegattaId);
                model.CopyOptionsFrom(vmOptions);

                return View(model);
            }
            await _fleetService.SaveNew(model);
            return _redirectHelper.SafeRedirect(Url, Request, returnUrl, "Index", "Admin");
        }
        catch
        {
            ModelState.AddModelError(String.Empty,
                "An error occurred creating this fleet. Is the fleet name already in use in the club?");
            var vm = await _fleetService.GetBlankFleetWithOptionsAsync(
                clubInitials,
                model.RegattaId);
            model.CopyOptionsFrom(vm);
            return View(model);
        }
    }

    [Authorize(Policy = AuthorizationPolicies.ClubAdmin)]
    public async Task<ActionResult> Edit(
        string clubInitials,
        Guid id,
        string returnUrl = null)
    {
        try
        {
            ViewData["ReturnUrl"] = returnUrl;

            var fleet =
                await _fleetService.GetFleet(id);
            if (fleet?.ClubId != await _clubService.GetClubId(clubInitials))
            {
                return Unauthorized();
            }
            var vmOptions = await _fleetService.GetBlankFleetWithOptionsAsync(
                clubInitials,
                null);
            var vm = fleet.ToWithOptionsViewModel();
            vm.CopyOptionsFrom(vmOptions);

            return View(vm);
        }
        catch
        {
            return RedirectToAction("Index", "Admin");
        }
    }

    [Authorize]
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = AuthorizationPolicies.ClubAdmin)]
    public async Task<ActionResult> Edit(
        string clubInitials,
        FleetWithOptionsViewModel model,
        string returnUrl = null)
    {
        try
        {
            model.ClubId = await _clubService.GetClubId(clubInitials);
            if (!ModelState.IsValid)
            {

                var vmOptions = await _fleetService.GetBlankFleetWithOptionsAsync(
                    clubInitials,
                    model.RegattaId);
                model.CopyOptionsFrom(vmOptions);

                return View(model);
            }
            await _fleetService.Update(model);

            return _redirectHelper.SafeRedirect(Url, Request, returnUrl, "Index", "Admin");
        }
        catch (UnauthorizedAccessException)
        {
            return Unauthorized();
        }
        catch
        {
            var vmOptions = await _fleetService.GetBlankFleetWithOptionsAsync(
                clubInitials,
                model.RegattaId);
            model.CopyOptionsFrom(vmOptions);
            return View(model);
        }
    }

    [Authorize(Policy = AuthorizationPolicies.ClubAdmin)]
    public async Task<ActionResult> Manage(string clubInitials)
    {
        ViewData["ClubInitials"] = clubInitials;

        var vm = await _fleetService.GetFleetManagementViewModel(clubInitials);
        vm.ClubInitials = clubInitials;

        return View(vm);
    }

    [Authorize(Policy = AuthorizationPolicies.ClubAdmin)]
    public async Task<ActionResult> Delete(string clubInitials, Guid id)
    {
        var fleet = await _fleetService.GetFleet(id);
        if (fleet == null || fleet.ClubId != await _clubService.GetClubId(clubInitials))
        {
            return Unauthorized();
        }
        return View(fleet);
    }

    [HttpPost]
    [ActionName("Delete")]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = AuthorizationPolicies.ClubAdmin)]
    public async Task<ActionResult> PostDelete(
        string clubInitials,
        Guid id,
        string returnUrl = null)
    {
        var fleet = await _fleetService.GetFleet(id);
        if (fleet == null || fleet.ClubId != await _clubService.GetClubId(clubInitials))
        {
            return Unauthorized();
        }
        try
        {
            await _fleetService.Delete(id);

            return _redirectHelper.SafeRedirect(Url, Request, returnUrl, "Index", "Admin");
        }
        catch
        {
            return View(fleet);
        }
    }

    private async Task<bool> CanCreateAsync(string clubInitials, Guid? regattaId)
    {
        var clubId = await _clubService.GetClubId(clubInitials);
        if (regattaId.HasValue && !await _fleetService.IsClubRegattaAsync(clubId, regattaId.Value))
        {
            return false;
        }
        return await _authService.IsUserClubAdministrator(User, clubId)
            || (regattaId.HasValue && await _authService.CanUserEditSeries(User, clubId));
    }
}
