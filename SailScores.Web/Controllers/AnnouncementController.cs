using Ganss.Xss;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using SailScores.Identity.Entities;
using SailScores.Web.Authorization;
using SailScores.Web.Models.SailScores;
using SailScores.Web.Services.Interfaces;
using IAuthorizationService = SailScores.Web.Services.Interfaces.IAuthorizationService;

namespace SailScores.Web.Controllers;

public class AnnouncementController : Controller
{


    private readonly CoreServices.IClubService _clubService;
    private readonly IAnnouncementService _announcementService;
    private readonly IAuthorizationService _authService;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IHtmlSanitizer _sanitizer;
    private readonly IRedirectHelper _redirectHelper;

    public AnnouncementController(
        CoreServices.IClubService clubService,
        IAnnouncementService announcementService,
        IAuthorizationService authService,
        UserManager<ApplicationUser> userManager,
        IHtmlSanitizer sanitizer,
        IRedirectHelper redirectHelper)
    {
        _redirectHelper = redirectHelper;
        _clubService = clubService;
        _announcementService = announcementService;
        _authService = authService;
        _userManager = userManager;
        _sanitizer = sanitizer;
    }

    [Authorize(Policy = AuthorizationPolicies.SeriesScorekeeper)]
    public async Task<ActionResult> Create(
        string clubInitials,
        Guid regattaId,
        string returnUrl = null)
    {

        ViewData["ReturnUrl"] = returnUrl;
        var vm = await _announcementService.GetBlankAnnouncementForRegatta(
            clubInitials,
            regattaId);

        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = AuthorizationPolicies.SeriesScorekeeper)]
    public async Task<ActionResult> Create(
        string clubInitials,
        AnnouncementWithOptions model,
        string returnUrl = null)
    {
        ViewData["ReturnUrl"] = returnUrl;
        try
        {
            var clubId = await _clubService.GetClubId(clubInitials);

            model.ClubId = clubId;
            if (!ModelState.IsValid)
            {
                return View(model);
            }

            model.Content = _sanitizer.Sanitize(model.Content);
            model.CreatedBy = await GetUserStringAsync();
            model.CreatedDate = DateTime.UtcNow;
            model.CreatedLocalDate = DateTime.UtcNow.AddMinutes(0 - model.TimeOffset);
            await _announcementService.SaveNew(model);
            return _redirectHelper.SafeRedirect(Url, Request, returnUrl, "Index", "Admin");
        }
        catch (UnauthorizedAccessException)
        {
            return Unauthorized();
        }
        catch
        {
            AnnouncementWithOptions vm;
            if (model.RegattaId.HasValue)
            {
                vm = await _announcementService.GetBlankAnnouncementForRegatta(
                    clubInitials,
                    model.RegattaId.Value);
                
            } else
            {
                vm = model;
            }
            return View(vm);
        }
    }

    [Authorize]
    [Authorize(Policy = AuthorizationPolicies.SeriesScorekeeper)]
    public async Task<ActionResult> Edit(
        string clubInitials,
        Guid id,
        string returnUrl = null)
    {
        try
        {
            ViewData["ReturnUrl"] = returnUrl;

            var announcement =
                await GetClubAnnouncementAsync(clubInitials, id);
            if (announcement == null)
            {
                return Unauthorized();
            }
            return View(announcement);
        }
        catch
        {
            return RedirectToAction("Index", "Admin");
        }
    }

    [Authorize]
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = AuthorizationPolicies.SeriesScorekeeper)]
    public async Task<ActionResult> Edit(
        string clubInitials,
        AnnouncementWithOptions model,
        string returnUrl = null)
    {
        try
        {
            model.ClubId = await _clubService.GetClubId(clubInitials);
            if (!ModelState.IsValid)
            {
                return View(model);
            }

            model.Content = _sanitizer.Sanitize(model.Content);
            model.UpdatedBy = await GetUserStringAsync();
            model.UpdatedDate = DateTime.UtcNow;
            model.UpdatedLocalDate = DateTime.UtcNow.AddMinutes(0 - model.TimeOffset);
            await _announcementService.Update(model);

            return _redirectHelper.SafeRedirect(Url, Request, returnUrl, "Index", "Admin");
        }
        catch (UnauthorizedAccessException)
        {
            return Unauthorized();
        }
        catch
        {
            return View(model);
        }
    }

    [Authorize(Policy = AuthorizationPolicies.SeriesScorekeeper)]
    public async Task<ActionResult> Delete(
        string clubInitials,
        Guid id,
        string returnUrl = null)
    {
        var announcement = await GetClubAnnouncementAsync(clubInitials, id);
        if (announcement == null)
        {
            return Unauthorized();
        }
        ViewData["ReturnUrl"] = _redirectHelper.GetSafeReturnUrl(Url, Request, returnUrl);
        return View(announcement);
    }

    [HttpPost]
    [ActionName("Delete")]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = AuthorizationPolicies.SeriesScorekeeper)]
    public async Task<ActionResult> PostDelete(
        string clubInitials,
        Guid id,
        string returnUrl = null)
    {
        var announcement = await GetClubAnnouncementAsync(clubInitials, id);
        if (announcement == null)
        {
            return Unauthorized();
        }
        try
        {
            await _announcementService.Delete(id);

            return _redirectHelper.SafeRedirect(Url, Request, returnUrl, "Index", "Admin");
        }
        catch
        {
            ViewData["ReturnUrl"] = _redirectHelper.GetSafeReturnUrl(Url, Request, returnUrl);
            return View(announcement);
        }
    }

    // Returns null when the announcement doesn't exist or belongs to another club.
    private async Task<Core.Model.Announcement> GetClubAnnouncementAsync(string clubInitials, Guid id)
    {
        Core.Model.Announcement announcement;
        try
        {
            announcement = await _announcementService.GetAnnouncement(id);
        }
        catch (InvalidOperationException)
        {
            return null;
        }
        return announcement?.ClubId == await _clubService.GetClubId(clubInitials)
            ? announcement
            : null;
    }

    private async Task<string> GetUserStringAsync()
    {
        var user = await _userManager.GetUserAsync(User);
        return user.GetDisplayName();
    }
}
