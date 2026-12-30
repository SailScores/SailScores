using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Cors;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using SailScores.Core.Scoring.RaceSets;
using SailScores.Identity.Entities;
using SailScores.Web.Authorization;
using SailScores.Web.Framing;
using SailScores.Web.Models.SailScores;
using SailScores.Web.Services.Interfaces;
using IAuthorizationService = SailScores.Web.Services.Interfaces.IAuthorizationService;

namespace SailScores.Web.Controllers;

// The scorer's page for a heats series (HMS): add RaceSets and heats, set how a RaceSet's heats
// are scored, and enter each heat's results through the race pages.
[Authorize(Policy = AuthorizationPolicies.RaceScorekeeper)]
public class RaceSetController : Controller
{
    public const string ErrorKey = "RaceSetError";
    public const string MessageKey = "RaceSetMessage";

    private readonly IRaceSetPageService _pageService;
    private readonly IHeatDivisionPageService _divisionPageService;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IAuthorizationService _authService;

    public RaceSetController(
        IRaceSetPageService pageService,
        IHeatDivisionPageService divisionPageService,
        UserManager<ApplicationUser> userManager,
        IAuthorizationService authService)
    {
        _pageService = pageService;
        _divisionPageService = divisionPageService;
        _userManager = userManager;
        _authService = authService;
    }

    // Public: each heat's finishing order and the race result.
    [AllowAnonymous]
    [AllowFraming]
    public async Task<ActionResult> Details(string clubInitials, Guid id)
    {
        var model = await _pageService.GetDetailsAsync(clubInitials, id);
        if (model == null)
        {
            return NotFound();
        }
        if (User?.Identity?.IsAuthenticated ?? false)
        {
            model.CanEdit = await _authService.CanUserEdit(User, clubInitials);
        }
        if (model.CanEdit)
        {
            model.Checks = await _pageService.GetChecksAsync(clubInitials, model.SeriesId, id);
        }
        return View(model);
    }

    // The race's Preliminary heats become Raced. Verify's checks are shown beside the button but
    // don't stop it.
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<ActionResult> MakeFinal(string clubInitials, Guid id)
    {
        await RunAsync(async () =>
            await _pageService.MakeFinalAsync(clubInitials, id, await GetUserStringAsync()));
        return RedirectToAction(nameof(Details), new { clubInitials, id });
    }

    // The same for every ready race on the scorer's page; SHRS: its qualifying or finals races.
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<ActionResult> MakeAllFinal(string clubInitials, Guid seriesId, bool? finals)
    {
        try
        {
            var titles = await _pageService.MakeAllFinalAsync(clubInitials, seriesId, finals,
                await GetUserStringAsync());
            if (titles.Count > 0)
            {
                TempData[MessageKey] =
                    $"{RaceSetIndexViewModel.Names(titles)} {(titles.Count == 1 ? "is" : "are")} no longer preliminary.";
            }
        }
        catch (UnauthorizedAccessException)
        {
            return NotFound();
        }
        return RedirectToIndex(clubInitials, seriesId);
    }

    // Public: the fleet board for a heats series. Its contents refresh from BoardContent.
    [AllowAnonymous]
    [AllowFraming]
    public async Task<ActionResult> Board(string clubInitials, Guid id, bool display = false)
    {
        var model = await _pageService.GetFleetBoardAsync(clubInitials, id);
        if (model == null)
        {
            return NotFound();
        }
        NoCache();
        model.Display = display;
        return View(model);
    }

    // Public: the board's contents, or 304 when the ETag from the last fetch still matches.
    [AllowAnonymous]
    [EnableCors(EmbedMode.DataCorsPolicy)]
    public async Task<ActionResult> BoardContent(string clubInitials, Guid id, bool display = false)
    {
        var model = await _pageService.GetFleetBoardAsync(clubInitials, id);
        if (model == null)
        {
            return NotFound();
        }
        NoCache();
        model.Display = display;
        var etag = $"\"{model.Version}\"";
        Response.Headers.ETag = etag;
        if (Request.Headers.IfNoneMatch.Contains(etag))
        {
            return StatusCode(StatusCodes.Status304NotModified);
        }
        return PartialView("_FleetBoardContent", model);
    }

    private void NoCache() => Response.Headers.CacheControl = "no-cache";

    public async Task<ActionResult> Index(string clubInitials, Guid seriesId)
    {
        var model = await _pageService.GetIndexAsync(clubInitials, seriesId);
        if (model == null)
        {
            return NotFound();
        }
        return View(model);
    }

    // The next RaceSet with startCount heats; SHRS with final: the next finals race, a heat for
    // each ticked fleet.
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<ActionResult> Create(
        string clubInitials,
        Guid seriesId,
        int startCount,
        Guid fleetId,
        DateTime date,
        bool final = false,
        List<string> fleets = null)
    {
        await RunAsync(async () =>
        {
            var updatedBy = await GetUserStringAsync();
            if (final)
            {
                await _pageService.CreateFinalAsync(clubInitials, seriesId, fleets, fleetId, date, updatedBy);
            }
            else
            {
                await _pageService.CreateAsync(clubInitials, seriesId, startCount, fleetId, date, updatedBy);
            }
            return seriesId;
        });
        return RedirectToIndex(clubInitials, seriesId);
    }

    // From a regatta fleet's section: its heats page, or dividing the fleet for its next race.
    // The fleet's series is created first when no race has been saved yet.
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<ActionResult> RegattaFleet(
        string clubInitials,
        Guid regattaId,
        Guid fleetId,
        bool divide = false)
    {
        Guid seriesId;
        try
        {
            seriesId = await _pageService.EnsureRegattaFleetSeriesAsync(clubInitials, regattaId, fleetId,
                await GetUserStringAsync());
        }
        // Only the refusals: another club's regatta, or a fleet without heats. Anything else is
        // a real error and shouldn't look like a missing page.
        catch (Exception ex) when (ex is UnauthorizedAccessException or Core.Services.RaceSetRuleException)
        {
            return NotFound();
        }
        return divide
            ? RedirectToAction(nameof(Divide), new { clubInitials, seriesId })
            : RedirectToIndex(clubInitials, seriesId);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<ActionResult> AddHeat(string clubInitials, Guid id, Guid seriesId)
    {
        await RunAsync(async () =>
            await _pageService.AddHeatAsync(clubInitials, id, await GetUserStringAsync()));
        return RedirectToIndex(clubInitials, seriesId);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<ActionResult> Delete(string clubInitials, Guid id, Guid seriesId)
    {
        await RunAsync(async () =>
            await _pageService.DeleteAsync(clubInitials, id, await GetUserStringAsync()));
        return RedirectToIndex(clubInitials, seriesId);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<ActionResult> Settings(
        string clubInitials,
        Guid id,
        Guid seriesId,
        HeatScoring heatScoring,
        int? promoteCount)
    {
        await RunAsync(async () =>
            await _pageService.UpdateSettingsAsync(clubInitials, id, heatScoring, promoteCount,
                await GetUserStringAsync()));
        return RedirectToIndex(clubInitials, seriesId);
    }

    // HMS heat division: the proposal for the next race, redrawn from the choices.
    [HttpGet]
    public async Task<ActionResult> Divide(string clubInitials, Guid seriesId, HeatDivisionQuery query)
    {
        var model = await _divisionPageService.GetAsync(clubInitials, seriesId, query);
        if (model == null)
        {
            return NotFound();
        }
        return View(model);
    }

    // Stores the heats as posted. A refusal shows the page again with the scorer's heats kept
    // (GetAsync shows a posted form's placements).
    [HttpPost]
    [ValidateAntiForgeryToken]
    [ActionName(nameof(Divide))]
    public async Task<ActionResult> DividePost(string clubInitials, Guid seriesId, HeatDivisionForm form)
    {
        try
        {
            var number = await _divisionPageService.ConfirmAsync(clubInitials, seriesId, form,
                await GetUserStringAsync());
            TempData[MessageKey] = "The heats are set. Enter each heat's results as it finishes.";
            return Redirect(Url.Action(nameof(Index), new { clubInitials, seriesId }) + $"#raceset-{number}");
        }
        catch (Core.Services.RaceSetRuleException ex)
        {
            var model = await _divisionPageService.GetAsync(clubInitials, seriesId, form);
            if (model == null)
            {
                return NotFound();
            }
            model.Error = ex.Message;
            return View(nameof(Divide), model);
        }
        catch (UnauthorizedAccessException)
        {
            return NotFound();
        }
    }

    // A refused change shows its message on the page; another club's series isn't found.
    private async Task RunAsync(Func<Task<Guid>> action)
    {
        try
        {
            await action();
        }
        catch (Core.Services.RaceSetRuleException ex)
        {
            TempData[ErrorKey] = ex.Message;
        }
        catch (UnauthorizedAccessException)
        {
            TempData[ErrorKey] = "That race wasn't found.";
        }
    }

    private RedirectToActionResult RedirectToIndex(string clubInitials, Guid seriesId) =>
        RedirectToAction(nameof(Index), new { clubInitials, seriesId });

    private async Task<string> GetUserStringAsync()
    {
        var user = await _userManager.GetUserAsync(User);
        return user.GetDisplayName();
    }
}
