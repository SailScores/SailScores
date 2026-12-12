using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using SailScores.Identity.Entities;
using SailScores.Core.Services;
using SailScores.Web.Authorization;
using SailScores.Web.Models.SailScores;
using SailScores.Web.Services.Interfaces;

namespace SailScores.Web.Controllers;

// A team racing regatta's teams and their boats (docs/Features-EventFormats-Teams.md). Each
// race's two teams are set on the race form.
[Authorize(Policy = AuthorizationPolicies.SeriesScorekeeper)]
public class TeamRacingController : Controller
{
    public const string ErrorKey = "TeamError";
    public const string MessageKey = "TeamMessage";

    private readonly ITeamPageService _pageService;
    private readonly UserManager<ApplicationUser> _userManager;

    public TeamRacingController(ITeamPageService pageService, UserManager<ApplicationUser> userManager)
    {
        _pageService = pageService;
        _userManager = userManager;
    }

    public async Task<ActionResult> Index(string clubInitials, Guid regattaId)
    {
        var model = await _pageService.GetIndexAsync(clubInitials, regattaId);
        if (model == null)
        {
            return NotFound();
        }
        return View(model);
    }

    public async Task<ActionResult> Edit(string clubInitials, Guid regattaId, Guid? id = null)
    {
        var model = await _pageService.GetEditAsync(clubInitials, regattaId, id);
        if (model == null)
        {
            return NotFound();
        }
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<ActionResult> Edit(string clubInitials, TeamEditViewModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (ModelState.IsValid)
        {
            try
            {
                await _pageService.SaveAsync(clubInitials, model);
                TempData[MessageKey] = $"Saved {model.Name.Trim()}.";
                return RedirectToAction(nameof(Index), new { clubInitials, regattaId = model.RegattaId });
            }
            catch (TeamRuleException ex)
            {
                ModelState.AddModelError(string.Empty, ex.Message);
            }
            catch (UnauthorizedAccessException)
            {
                return NotFound();
            }
        }
        try
        {
            await _pageService.FillEditOptionsAsync(clubInitials, model);
        }
        catch (UnauthorizedAccessException)
        {
            return NotFound();
        }
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<ActionResult> Delete(string clubInitials, Guid id, Guid regattaId)
    {
        try
        {
            regattaId = await _pageService.DeleteAsync(clubInitials, id);
            TempData[MessageKey] = "Deleted the team.";
        }
        catch (TeamRuleException ex)
        {
            TempData[ErrorKey] = ex.Message;
        }
        catch (UnauthorizedAccessException)
        {
            return NotFound();
        }
        return RedirectToAction(nameof(Index), new { clubInitials, regattaId });
    }

    // A new stage's settings page: its name, and what it carries forward.
    public async Task<ActionResult> NewStage(string clubInitials, Guid regattaId)
    {
        var model = await _pageService.GetNewStageAsync(clubInitials, regattaId);
        if (model == null)
        {
            return NotFound();
        }
        return View(nameof(Stage), model);
    }

    // Adds a stage (a series of the regatta, like a final four or a best of five), then goes
    // back to the Team Racing page. From "Suggest a round robin" (the regatta's first stage),
    // goes back there instead.
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<ActionResult> AddStage(string clubInitials, TeamStageSettingsViewModel model,
        bool toSchedule = false)
    {
        ArgumentNullException.ThrowIfNull(model);
        var regattaId = model.RegattaId;
        if (!ModelState.IsValid)
        {
            TempData[ErrorKey] = $"Give the stage a name of up to {TeamService.MaxStageNameLength} characters.";
            return RedirectToAction(toSchedule ? nameof(Schedule) : nameof(NewStage), new { clubInitials, regattaId });
        }
        try
        {
            var user = await _userManager.GetUserAsync(User);
            await _pageService.CreateStageAsync(clubInitials, model, user?.GetDisplayName());
            if (toSchedule)
            {
                return RedirectToAction(nameof(Schedule), new { clubInitials, regattaId });
            }
            TempData[MessageKey] = "Added the stage.";
            return RedirectToAction(nameof(Index), new { clubInitials, regattaId });
        }
        catch (TeamRuleException ex)
        {
            TempData[ErrorKey] = ex.Message;
        }
        catch (UnauthorizedAccessException)
        {
            return NotFound();
        }
        return RedirectToAction(toSchedule ? nameof(Schedule) : nameof(NewStage), new { clubInitials, regattaId });
    }

    // A stage's settings: completed (the 80% rule), carrying results forward, and penalties.
    public async Task<ActionResult> Stage(string clubInitials, Guid regattaId, Guid seriesId)
    {
        var model = await _pageService.GetStageSettingsAsync(clubInitials, regattaId, seriesId);
        if (model == null)
        {
            return NotFound();
        }
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [ActionName(nameof(Stage))]
    public async Task<ActionResult> StagePost(string clubInitials, TeamStageSettingsViewModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        // Saved settings go back to the Team Racing page; a refused change stays to be fixed.
        return await StageChange(clubInitials, model.RegattaId, model.SeriesId, "Saved the stage's settings.",
            user => _pageService.SaveStageSettingsAsync(clubInitials, model, user), toIndex: true);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<ActionResult> AddPenalty(string clubInitials, TeamStageSettingsViewModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (!ModelState.IsValid)
        {
            TempData[ErrorKey] = "Deduct more than 0 race wins, with a reason of up to "
                + $"{Core.Services.TeamService.MaxPenaltyReasonLength} characters.";
            return RedirectToAction(nameof(Stage), new { clubInitials, regattaId = model.RegattaId, seriesId = model.SeriesId });
        }
        return await StageChange(clubInitials, model.RegattaId, model.SeriesId, "Added the penalty.",
            user => _pageService.AddPenaltyAsync(clubInitials, model, user));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<ActionResult> DeletePenalty(string clubInitials, Guid regattaId, Guid seriesId, Guid penaltyId)
    {
        return await StageChange(clubInitials, regattaId, seriesId, "Removed the penalty.",
            user => _pageService.DeletePenaltyAsync(clubInitials, regattaId, seriesId, penaltyId, user));
    }

    // Only a stage without races: the page disables the button for one with races.
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<ActionResult> DeleteStage(string clubInitials, Guid regattaId, Guid seriesId)
    {
        try
        {
            await _pageService.DeleteStageAsync(clubInitials, regattaId, seriesId);
            TempData[MessageKey] = "Deleted the stage.";
        }
        catch (TeamRuleException ex)
        {
            TempData[ErrorKey] = ex.Message;
        }
        catch (UnauthorizedAccessException)
        {
            return NotFound();
        }
        return RedirectToAction(nameof(Index), new { clubInitials, regattaId });
    }

    private async Task<ActionResult> StageChange(string clubInitials, Guid regattaId, Guid seriesId,
        string message, Func<string, Task> change, bool toIndex = false)
    {
        try
        {
            var user = await _userManager.GetUserAsync(User);
            await change(user?.GetDisplayName());
            TempData[MessageKey] = message;
            if (toIndex)
            {
                return RedirectToAction(nameof(Index), new { clubInitials, regattaId });
            }
        }
        catch (TeamRuleException ex)
        {
            TempData[ErrorKey] = ex.Message;
        }
        catch (UnauthorizedAccessException)
        {
            return NotFound();
        }
        return RedirectToAction(nameof(Stage), new { clubInitials, regattaId, seriesId });
    }

    // A suggested round-robin schedule: the form submits by GET to redo the suggestion, and
    // posts to create its races.
    public async Task<ActionResult> Schedule(string clubInitials, TeamScheduleViewModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        // Out-of-range numbers fall back to the defaults rather than failing the page.
        if (!ModelState.IsValid)
        {
            model.RoundRobins = null;
            model.RacesAtOnce = null;
            model.FirstFlight = null;
            ModelState.Clear();
        }
        var filled = await _pageService.GetScheduleAsync(clubInitials, model);
        if (filled == null)
        {
            return NotFound();
        }
        return View(filled);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [ActionName(nameof(Schedule))]
    public async Task<ActionResult> SchedulePost(string clubInitials, TeamScheduleViewModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (ModelState.IsValid)
        {
            try
            {
                var user = await _userManager.GetUserAsync(User);
                var (_, seriesPath) = await _pageService.CreateScheduleAsync(clubInitials, model,
                    user?.GetDisplayName());
                return LocalRedirect(seriesPath);
            }
            catch (TeamRuleException ex)
            {
                ModelState.AddModelError(string.Empty, ex.Message);
            }
            catch (UnauthorizedAccessException)
            {
                return NotFound();
            }
        }
        var filled = await _pageService.GetScheduleAsync(clubInitials, model);
        if (filled == null)
        {
            return NotFound();
        }
        return View(nameof(Schedule), filled);
    }
}
