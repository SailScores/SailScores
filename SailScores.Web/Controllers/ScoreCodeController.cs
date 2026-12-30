using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SailScores.Core.Model;
using SailScores.Core.Scoring;
using SailScores.Core.Services;
using SailScores.Web.Authorization;
using SailScores.Web.Models.SailScores;
using SailScores.Web.Mapping;
using IRedirectHelper = SailScores.Web.Services.Interfaces.IRedirectHelper;
using IAuthorizationService = SailScores.Web.Services.Interfaces.IAuthorizationService;

namespace SailScores.Web.Controllers;

[Authorize(Policy = AuthorizationPolicies.ClubAdmin)]
public class ScoreCodeController : Controller
{
    private const string DnfFormulaMessage =
        "DNF can't be scored with PLC% or PLC+, directly or through Score Like: those formulas depend on the DNF score.";

    private readonly IClubService _clubService;
    private readonly IScoringService _scoringService;
    private readonly IAuthorizationService _authService;
    private readonly IRedirectHelper _redirectHelper;

    public ScoreCodeController(
        IClubService clubService,
        IScoringService scoringService,
        IAuthorizationService authService,
        IRedirectHelper redirectHelper)
    {
        _redirectHelper = redirectHelper;
        _clubService = clubService;
        _scoringService = scoringService;
        _authService = authService;
    }

    public async Task<ActionResult> Override(
        string clubInitials,
        Guid scoringSystemId,
        string code,
        string returnUrl = null)
    {

        var clubId = await _clubService.GetClubId(clubInitials);
        ViewData["ReturnUrl"] = returnUrl;


        var scoringSystem = await _scoringService.GetScoringSystemAsync(scoringSystemId);
        if (scoringSystem.ClubId != clubId)
        {
            return Unauthorized();
        }
        var vm = scoringSystem.InheritedScoreCodes
            .FirstOrDefault(sc => sc.Name == code).ToWithOptionsViewModel();
        vm.ClubId = clubId;
        vm.ScoringSystemId = scoringSystemId;
        vm.Name = code;
        vm.Id = Guid.Empty;
        return View(vm);
    }

    [Authorize(Policy = AuthorizationPolicies.ClubAdmin)]
    public async Task<ActionResult> Create(
        string clubInitials,
        Guid scoringSystemId,
        string returnUrl = null)
    {
        var clubId = await _clubService.GetClubId(clubInitials);
        ViewData["ReturnUrl"] = returnUrl;

        var scoringSystem = await _scoringService.GetScoringSystemAsync(scoringSystemId);
        if (scoringSystem.ClubId != clubId)
        {
            return Unauthorized();
        }
        var vm = new ScoreCodeWithOptionsViewModel
        {
            ClubId = clubId,
            ScoringSystemId = scoringSystemId
        };
        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = AuthorizationPolicies.ClubAdmin)]
    public async Task<ActionResult> Create(
        string clubInitials,
        ScoreCodeWithOptionsViewModel model,
        string returnUrl)
    {

        var clubId = await _clubService.GetClubId(clubInitials);
        var scoreSystem = await _scoringService.GetScoringSystemAsync(model.ScoringSystemId);
        if (scoreSystem.ClubId != clubId)
        {
            throw new InvalidOperationException("Score code is not for the current club.");
        }

        var coreObj = model.ToModel();
        if (DnfFormulaCheck.MakesDnfDependOnItself(scoreSystem, coreObj))
        {
            ModelState.AddModelError(nameof(model.Formula), DnfFormulaMessage);
            ViewData["ReturnUrl"] = returnUrl;
            return View(model);
        }
        try
        {
            await _scoringService.SaveScoreCodeAsync(coreObj);
        }
        catch (UnauthorizedAccessException)
        {
            return Unauthorized();
        }

        var safeReturnUrl = _redirectHelper.GetSafeReturnUrl(Url, Request, returnUrl);
        if (safeReturnUrl != null)
        {
            return LocalRedirect(safeReturnUrl);
        }

        return View(model);
    }

    [Authorize(Policy = AuthorizationPolicies.ClubAdmin)]
    public async Task<ActionResult> Edit(
        string clubInitials,
        Guid id,
        string returnUrl = null)
    {
        var clubId = await _clubService.GetClubId(clubInitials);

        var scoreCode = await _scoringService.GetScoreCodeAsync(id);

        if (scoreCode == null)
        {
            return new NotFoundResult();
        }
        if ((await _scoringService.GetScoringSystemAsync(scoreCode.ScoringSystemId))?.ClubId != clubId)
        {
            return Unauthorized();
        }
        ViewData["ReturnUrl"] = returnUrl;

        var vm = scoreCode.ToWithOptionsViewModel();
        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = AuthorizationPolicies.ClubAdmin)]
    public async Task<ActionResult> Edit(
        string clubInitials,
        ScoreCodeWithOptionsViewModel model,
        string returnUrl = null)
    {
        var clubId = await _clubService.GetClubId(clubInitials);
        var scoreSystem = await _scoringService.GetScoringSystemAsync(model.ScoringSystemId);
        if (scoreSystem.ClubId != clubId)
        {
            throw new InvalidOperationException("Score code is not for current club.");
        }

        var coreObj = model.ToModel();
        if (DnfFormulaCheck.MakesDnfDependOnItself(scoreSystem, coreObj))
        {
            ModelState.AddModelError(nameof(model.Formula), DnfFormulaMessage);
            ViewData["ReturnUrl"] = returnUrl;
            // The Create page posts here too, with no id.
            return View(model.Id == Guid.Empty ? nameof(Create) : nameof(Edit), model);
        }
        try
        {
            await _scoringService.SaveScoreCodeAsync(coreObj);
        }
        catch (UnauthorizedAccessException)
        {
            return Unauthorized();
        }

        var safeReturnUrl = _redirectHelper.GetSafeReturnUrl(Url, Request, returnUrl);
        if (safeReturnUrl != null)
        {
            return LocalRedirect(safeReturnUrl);
        }

        return View(model);
    }

    [Authorize(Policy = AuthorizationPolicies.ClubAdmin)]
    public async Task<ActionResult> Delete(
        string clubInitials,
        Guid id,
        string returnUrl = null)
    {
        var clubId = await _clubService.GetClubId(clubInitials);

        var scoreCode = await _scoringService.GetScoreCodeAsync(id);

        if (scoreCode == null)
        {
            return new NotFoundResult();
        }
        if ((await _scoringService.GetScoringSystemAsync(scoreCode.ScoringSystemId))?.ClubId != clubId)
        {
            return Unauthorized();
        }
        ViewData["ReturnUrl"] = returnUrl;

        var vm = scoreCode.ToWithOptionsViewModel();
        return View(vm);
    }

    [HttpPost]
    [ActionName("Delete")]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = AuthorizationPolicies.ClubAdmin)]
    public async Task<ActionResult> PostDelete(
        string clubInitials,
        Guid id,
        Guid scoringSystemId,
        string returnUrl)
    {
        var clubId = await _clubService.GetClubId(clubInitials);
        var scoreSystem = await _scoringService.GetScoringSystemAsync(scoringSystemId);
        if (scoreSystem.ClubId != clubId)
        {
            throw new InvalidOperationException("Score code is not for current club.");
        }
        if (!(scoreSystem.ScoreCodes.Any(s => s.Id == id)))
        {
            throw new InvalidOperationException("Score code is not for current scoring system.");
        }
            
        await _scoringService.DeleteScoreCodeAsync(id);

        return _redirectHelper.SafeRedirect(Url, Request, returnUrl,
            "Edit", "ScoringSystem", new { clubInitials, id = scoringSystemId });
    }
}
