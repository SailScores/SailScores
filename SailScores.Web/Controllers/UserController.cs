using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using SailScores.Identity.Entities;
using SailScores.Web.Authorization;
using SailScores.Web.Models.SailScores;
using SailScores.Web.Services;
using SailScores.Web.Services.Interfaces;
using IAuthorizationService = SailScores.Web.Services.Interfaces.IAuthorizationService;

namespace SailScores.Web.Controllers;

[Authorize(Policy = AuthorizationPolicies.ClubAdmin)]
public class UserController : Controller
{
    private readonly IClubService _clubService;
    private readonly IPermissionService _permissionService;
    private readonly IAuthorizationService _authService;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IRedirectHelper _redirectHelper;

    public UserController(
        IClubService clubService,
        IPermissionService permissionService,
        IAuthorizationService authService,
        UserManager<ApplicationUser> userManager,
        IRedirectHelper redirectHelper)
    {
        _clubService = clubService;
        _permissionService = permissionService;
        _authService = authService;
        _userManager = userManager;
        _redirectHelper = redirectHelper;
    }

    public async Task<ActionResult> Add(
        string clubInitials,
        string returnUrl = null)
    {
        ViewData["ReturnUrl"] = returnUrl;
        ViewData["ClubInitials"] = clubInitials.ToUpperInvariant();
        return View();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<ActionResult> Add(
        string clubInitials,
        UserViewModel model,
        string returnUrl = null)
    {
        ViewData["ReturnUrl"] = returnUrl;
        try
        {
            var clubId = await _clubService.GetClubId(clubInitials);
            if (!ModelState.IsValid)
            {
                return View(model);
            }

            var currentUser = await _userManager.GetUserAsync(User);
            if (string.Equals(currentUser.Email, model.EmailAddress, StringComparison.OrdinalIgnoreCase))
            {
                ModelState.AddModelError(string.Empty, "You cannot modify your own permissions.");
                return View(model);
            }

            model.Id = Guid.Empty;
            model.CreatedBy = await GetUserStringAsync();
            model.Created = DateTime.UtcNow;
            await _permissionService.UpdatePermission(clubId, model);

            return _redirectHelper.SafeRedirect(Url, Request, returnUrl, "Edit", "Admin", null, "scorekeepers");

        }
        catch
        {
            ModelState.AddModelError(String.Empty, "An error has occurred.");
            return View(model);
        }
    }

    public async Task<ActionResult> Delete(string clubInitials, Guid id)
    {
        if (!await _permissionService.IsClubPermissionAsync(await _clubService.GetClubId(clubInitials), id))
        {
            return NotFound();
        }
        var user = await _userManager.GetUserAsync(User);
        if (!(await _permissionService.CanDelete(user.Email, id)))
        {
            return RedirectToAction("Error", "User");
        }
        var permission = await _permissionService.GetUserAsync(id);
        return View(permission);
    }

    [HttpPost]
    [ActionName("Delete")]
    [ValidateAntiForgeryToken]
    public async Task<ActionResult> PostDelete(
        string clubInitials,
        Guid id,
        string returnUrl = null)
    {
        if (!await _permissionService.IsClubPermissionAsync(await _clubService.GetClubId(clubInitials), id))
        {
            return NotFound();
        }
        try
        {
            await _permissionService.Delete(id);

            return _redirectHelper.SafeRedirect(Url, Request, returnUrl, "Edit", "Admin", null, "scorekeepers");
        }
        catch
        {
            var permission = await _permissionService.GetUserAsync(id);
            return View(permission);
        }
    }
    public async Task<ActionResult> Edit(string clubInitials, Guid id, string returnUrl = null)
    {
        ViewData["ReturnUrl"] = returnUrl;
        ViewData["ClubInitials"] = clubInitials.ToUpperInvariant();

        if (!await _permissionService.IsClubPermissionAsync(await _clubService.GetClubId(clubInitials), id))
        {
            return NotFound();
        }
        var permission = await _permissionService.GetUserAsync(id);
        if (permission == null)
        {
            return NotFound();
        }

        return View(permission);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<ActionResult> Edit(string clubInitials, UserViewModel model, string returnUrl = null)
    {
        ViewData["ReturnUrl"] = returnUrl;
        ViewData["ClubInitials"] = clubInitials.ToUpperInvariant();

        if (model.Id != Guid.Empty
            && !await _permissionService.IsClubPermissionAsync(await _clubService.GetClubId(clubInitials), model.Id))
        {
            return NotFound();
        }

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        try
        {
            var user = await _userManager.GetUserAsync(User);
            if (model.Id != Guid.Empty)
            {
                var existingUser = await _permissionService.GetUserAsync(model.Id);
                if (existingUser != null && string.Equals(existingUser.EmailAddress, user.Email, StringComparison.OrdinalIgnoreCase))
                {
                    ModelState.AddModelError(string.Empty, "You cannot modify your own permissions.");
                    return View(model);
                }
            }
            else if (string.Equals(model.EmailAddress, user.Email, StringComparison.OrdinalIgnoreCase))
            {
                ModelState.AddModelError(string.Empty, "You cannot modify your own permissions.");
                return View(model);
            }

            var clubId = await _clubService.GetClubId(clubInitials);
            await _permissionService.UpdatePermission(clubId, model);

            return _redirectHelper.SafeRedirect(Url, Request, returnUrl, "Edit", "Admin", null, "scorekeepers");
        }
        catch
        {
            ModelState.AddModelError(String.Empty, "An error has occurred.");
            return View(model);
        }
    }

    public async Task<ActionResult> Error(string clubInitials)
    {
        return View();
    }

    private async Task<string> GetUserStringAsync()
    {
        var user = await _userManager.GetUserAsync(User);
        return user.GetDisplayName();
    }
}
