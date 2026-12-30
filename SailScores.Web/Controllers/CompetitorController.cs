using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Cors;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using SailScores.Api.Enumerations;
using SailScores.Core.Model;
using SailScores.Core.Services;
using SailScores.Identity.Entities;
using SailScores.Web.Framing;
using SailScores.Web.Authorization;
using SailScores.Web.Models.SailScores;
using SailScores.Web.Services.Interfaces;
using IAuthorizationService = SailScores.Web.Services.Interfaces.IAuthorizationService;
using IClubService = SailScores.Core.Services.IClubService;
using ICompetitorFieldService = SailScores.Core.Services.Interfaces.ICompetitorFieldService;
using ICompetitorService = SailScores.Web.Services.Interfaces.ICompetitorService;
using IRegattaService = SailScores.Web.Services.Interfaces.IRegattaService;
using ICustomViewService = SailScores.Web.Services.Interfaces.ICustomViewService;
using IForwarderService = SailScores.Core.Services.IForwarderService;
using System.IO;
using SailScores.Core.Mapping;
using SailScores.Web.Mapping;

namespace SailScores.Web.Controllers;

[Authorize]
public class CompetitorController : Controller
{
    private readonly IClubService _clubService;
    private readonly ICompetitorService _competitorService;
    private readonly ICompetitorFieldService _competitorFieldService;
    private readonly IHandicapService _handicapService;
    private readonly IAuthorizationService _authService;
    private readonly ICsvService _csvService;
    private readonly IAdminTipService _adminTipService;
    private readonly IForwarderService _forwarderService;
    private readonly IRedirectHelper _redirectHelper;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IRegattaService _regattaService;
    private readonly ICustomViewService _customViewService;

    public CompetitorController(
        IClubService clubService,
        ICompetitorService competitorService,
        ICompetitorFieldService competitorFieldService,
        IForwarderService forwarderService,
        IHandicapService handicapService,
        IAuthorizationService authService,
        ICsvService csvService,
        IAdminTipService adminTipService,
        IRedirectHelper redirectHelper,
        UserManager<ApplicationUser> userManager,
        IRegattaService regattaService,
        ICustomViewService customViewService)
    {
        _clubService = clubService;
        _competitorService = competitorService;
        _competitorFieldService = competitorFieldService;
        _forwarderService = forwarderService;
        _handicapService = handicapService;
        _authService = authService;
        _csvService = csvService;
        _adminTipService = adminTipService;
        _redirectHelper = redirectHelper;
        _userManager = userManager;
        _regattaService = regattaService;
        _customViewService = customViewService;
    }

    [AllowAnonymous]
    [AllowFraming]
    // GET: Competitor
    public async Task<ActionResult> Index(
        string clubInitials,
        Guid? fleetId = null)
    {
        if (String.IsNullOrWhiteSpace(clubInitials))
        {
            return new NotFoundResult();
        }
        var canEdit = await _authService.CanUserEditRaces(User, clubInitials);
        var clubId = await _clubService.GetClubId(clubInitials);
        
        var competitors = await _competitorService
            .GetCompetitorsWithDeletableInfoAsync(clubInitials, canEdit, fleetId);
        
        var fleets = (await _clubService.GetAllFleets(clubId))
            .Where(f => f.FleetType == Api.Enumerations.FleetType.SelectedBoats 
                     || f.FleetType == Api.Enumerations.FleetType.SelectedClasses)
            .OrderBy(f => f.Name)
            .ToList();

        var club = await _clubService.GetMinimalClub(clubInitials);
        await PopulateHighlyVisibleCustomFieldValuesForIndexAsync(clubId, competitors);

        var vm = new ClubCollectionViewModel<CompetitorIndexViewModel>
        {
            ClubInitials = clubInitials,
            List = competitors,
            CanEdit = await _authService.CanUserEditRaces(User, clubInitials),
            FleetOptions = fleets.MapList(x => x.ToSummary()),
            SelectedFleetId = fleetId,
            UseAlternativeSailNumbers = club?.EnableAlternativeSailNumbers ?? false,
        };
        return View(vm);
    }

    [AllowAnonymous]
    [ResponseCache(Duration = 3600, Location = ResponseCacheLocation.Any, VaryByQueryKeys = new[] { EmbedMode.QueryKey })]
    [AllowFraming]
    // {clubInitials}/Competitor/{urlName}
    public async Task<ActionResult> Details(string clubInitials, string urlName)
    {
        var competitorStats = await _competitorService.GetCompetitorStatsAsync(
            clubInitials,
            urlName);

        if (competitorStats == null)
        {
            var forward = await _forwarderService.GetCompetitorForwarding(clubInitials, urlName);
            if (forward != null)
            {
                return Redirect($"/{Uri.EscapeDataString(forward.NewClubInitials)}/Competitor/{Uri.EscapeDataString(forward.NewUrlName)}");
            }
            return NotFound();
        }

        // Get club weather settings for wind speed units
        var clubId = await _clubService.GetClubId(clubInitials);
        var club = await _clubService.GetFullClubExceptScores(clubId);
        var windSpeedUnits = club?.WeatherSettings?.WindSpeedUnits ?? "kts";

        var vm = new ClubItemViewModel<CompetitorStatsViewModel>
        {
            ClubInitials = clubInitials.ToUpperInvariant(),
            Item = competitorStats,
            WindSpeedUnits = windSpeedUnits,
            CanEdit = await _authService.CanUserEditRaces(User, clubInitials)
        };
        return View(vm);
    }

    [AllowAnonymous]
    [ResponseCache(Duration = 3600, Location = ResponseCacheLocation.Any, VaryByQueryKeys = new[] { "competitorId", "seasonName" })]
    [EnableCors(EmbedMode.DataCorsPolicy)]
    public async Task<JsonResult> Chart(
        Guid competitorId,
        string seasonName)
    {
        var ranks = await _competitorService.GetCompetitorSeasonRanksAsync(
            competitorId,
            seasonName);
        if (ranks == null)
        {
            return Json(String.Empty);
        }
        return Json(ranks);
    }

    [AllowAnonymous]
    [ResponseCache(Duration = 3600, Location = ResponseCacheLocation.Any, VaryByQueryKeys = new[] { "competitorId", "seasonName" })]
    [EnableCors(EmbedMode.DataCorsPolicy)]
    public async Task<JsonResult> HandicapChart(
        Guid competitorId,
        string seasonName)
    {
        var ranks = await _competitorService.GetCompetitorHandicapSeasonRanksAsync(
            competitorId,
            seasonName);
        if (ranks == null || !ranks.Any())
        {
            return Json(String.Empty);
        }
        return Json(ranks);
    }

    [AllowAnonymous]
    [ResponseCache(Duration = 86400, Location = ResponseCacheLocation.Any, VaryByQueryKeys = new[] { "competitorId", "seasonName", "groupByDirection" })]
    [EnableCors(EmbedMode.DataCorsPolicy)]
    public async Task<JsonResult> WindStats(
        Guid competitorId,
        string seasonName = null,
        bool groupByDirection = false)
    {
        var stats = await _competitorService.GetCompetitorWindStatsAsync(
            competitorId,
            seasonName,
            groupByDirection);

        if (stats == null || !stats.Any())
        {
            return Json(Array.Empty<object>());
        }

        return Json(stats);
    }


    // GET: Competitor/Create
    [Authorize(Policy = AuthorizationPolicies.RaceScorekeeper)]
    public async Task<ActionResult> Create(
        string clubInitials,
        string returnUrl = null)
    {
        ViewData["ReturnUrl"] = returnUrl;
        var comp = new CompetitorWithOptionsViewModel();

        var clubId = await _clubService.GetClubId(clubInitials);

        comp.BoatClassOptions = (await _clubService.GetAllBoatClasses(clubId))
            .OrderBy(c => c.Name);
        var fleets = (await _clubService.GetAllFleets(clubId))
            .Where(f => f.FleetType == Api.Enumerations.FleetType.SelectedBoats)
            .OrderBy(f => f.Name);
        comp.FleetOptions = fleets.MapList(x => x.ToSummary());

        var errors = _adminTipService.GetCompetitorCreateErrors(comp);
        if (errors != null && errors.Count > 0)
        {
            return View("CreateErrors", errors);
        }

        var club = await _clubService.GetMinimalClub(clubId);
        if (club.EnableCustomCompetitorFields)
        {
            await PopulateCustomFieldValuesAsync(comp, clubId, Guid.Empty);
        }

        return View(comp);
    }

    // POST: Competitor/Create
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = AuthorizationPolicies.RaceScorekeeper)]
    public async Task<ActionResult> Create(
        string clubInitials,
        CompetitorWithOptionsViewModel competitor,
        string returnUrl = null)
#pragma warning restore CA1054 // Uri parameters should not be strings
    {
        ViewData["ReturnUrl"] = returnUrl;

        var clubId = await _clubService.GetClubId(clubInitials);
        competitor.ClubId = clubId;
        try
        {
            var fleets = (await _clubService.GetAllFleets(clubId))
                .Where(f => f.FleetType == Api.Enumerations.FleetType.SelectedBoats)
                .OrderBy(f => f.Name);

            var club = await _clubService.GetMinimalClub(clubId);
            if (club.EnableCustomCompetitorFields && competitor.CustomFieldValues != null)
            {
                await PopulatePostedCustomFieldDefinitionIdsAsync(competitor, clubId);
                ValidateCustomFieldValues(competitor, ModelState);
                EnsureCustomFieldValueRows(competitor);
            }

            if (!ModelState.IsValid)
            {
                competitor.FleetOptions = fleets.MapList(x => x.ToSummary());
                competitor.BoatClassOptions = (await _clubService.GetAllBoatClasses(clubId))
                    .OrderBy(c => c.Name);
                return View(competitor);
            }

            competitor.Fleets = new List<Fleet>();
            foreach (var fleetId in (competitor.FleetIds ?? new List<Guid>()))
            {
                var fleet = fleets.SingleOrDefault(f => f.Id == fleetId);
                if (fleet != null)
                {
                    competitor.Fleets.Add(fleet);
                }
            }
            await _competitorService.SaveAsync(competitor,
                await GetUserStringAsync());

            var saveClub = await _clubService.GetMinimalClub(clubId);
            if (saveClub.EnableCustomCompetitorFields)
            {
                await SaveCustomFieldValuesAsync(competitor.Id, competitor);
            }

            return _redirectHelper.SafeRedirect(Url, Request, returnUrl, "Index", "Competitor");
        }
        catch
        {

            competitor.BoatClassOptions = (await _clubService.GetAllBoatClasses(clubId))
                .OrderBy(c => c.Name);
            var fleets = (await _clubService.GetAllFleets(clubId))
                .Where(f => f.FleetType == Api.Enumerations.FleetType.SelectedBoats)
                .OrderBy(f => f.Name);
            competitor.FleetOptions = fleets.MapList(x => x.ToSummary());
            ModelState.AddModelError(String.Empty, "A problem occurred while saving.");

            return View(competitor);
        }
    }

    // GET: Competitor/CreateMultiple
    [Authorize(Policy = AuthorizationPolicies.RaceScorekeeper)]
    public async Task<ActionResult> CreateMultiple(
        string clubInitials,
        string returnUrl = null)
#pragma warning restore CA1054 // Uri parameters should not be strings
    {
        ViewData["ReturnUrl"] = returnUrl;
        var vm = new MultipleCompetitorsWithOptionsViewModel();
        var clubId = await _clubService.GetClubId(clubInitials);
        vm.BoatClassOptions = (await _clubService.GetAllBoatClasses(clubId))
            .OrderBy(c => c.Name);
        var fleets = (await _clubService.GetAllFleets(clubId))
            .Where(f => f.FleetType == Api.Enumerations.FleetType.SelectedBoats)
            .OrderBy(f => f.Name);
        vm.FleetOptions = fleets.MapList(x => x.ToSummary());

        var errors = _adminTipService.GetMultipleCompetitorsCreateErrors(vm);
        if (errors != null && errors.Count > 0)
        {
            return View("CreateErrors", errors);
        }

        await PopulateHighlyVisibleCreateMultipleFieldsAsync(vm, clubId);

        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = AuthorizationPolicies.RaceScorekeeper)]
    public async Task<ActionResult> CreateMultiple(
        string clubInitials,
        MultipleCompetitorsWithOptionsViewModel competitorsVm,
        string returnUrl = null)
    {
        ViewData["ReturnUrl"] = returnUrl;
        var clubId = await _clubService.GetClubId(clubInitials);
        try
        {
            await PopulateHighlyVisibleCreateMultipleFieldsAsync(competitorsVm, clubId);

            // we check for errors against previously saved competitors
            // but we don't check for errors against other competitors
            // currently being saved.
            int i = 0;
            foreach (var comp in competitorsVm.Competitors)
            {
                var compModel = comp.ToModel();
                compModel.BoatClassId = competitorsVm.BoatClassId;
                compModel.ClubId = clubId;
                IEnumerable<KeyValuePair<string, string>> errors =
                    await _competitorService.GetSaveErrors(compModel);
                if (errors != null)
                {
                    foreach (var error in errors)
                    {
                        if (String.IsNullOrWhiteSpace(error.Key))
                        {
                            ModelState.AddModelError(string.Empty, error.Value);
                        }
                        else
                        {
                            ModelState.AddModelError($"Competitors[{i}].{error.Key}", error.Value);
                        }
                    }
                }

                i++;
            }

            if (!ModelState.IsValid)
            {
                var fleets = (await _clubService.GetAllFleets(clubId))
                    .Where(f => f.FleetType == Api.Enumerations.FleetType.SelectedBoats)
                    .OrderBy(f => f.Name);
                competitorsVm.FleetOptions = fleets.MapList(x => x.ToSummary());

                competitorsVm.BoatClassOptions = (await _clubService.GetAllBoatClasses(clubId))
                    .OrderBy(c => c.Name);
                return View(competitorsVm);
            }

            string username = await GetUserStringAsync();
            await _competitorService.SaveAsync(competitorsVm, clubId, username);

            return _redirectHelper.SafeRedirect(Url, Request, returnUrl, "Index", "Competitor");
        }
        catch
        {
            var fleets = (await _clubService.GetAllFleets(clubId))
                .Where(f => f.FleetType == Api.Enumerations.FleetType.SelectedBoats)
                .OrderBy(f => f.Name);
            competitorsVm.FleetOptions = fleets.MapList(x => x.ToSummary());

            competitorsVm.BoatClassOptions = (await _clubService.GetAllBoatClasses(clubId))
                .OrderBy(c => c.Name);
            return View(competitorsVm);
        }
    }

    // GET: Competitor/Edit/5
    [Authorize(Policy = AuthorizationPolicies.RaceScorekeeper)]
    public async Task<ActionResult> Edit(string clubInitials, Guid id, string returnUrl = null)
    {
        ViewData["ReturnUrl"] = returnUrl;

        var clubId = await _clubService.GetClubId(clubInitials);

        var compWithOptions = await _competitorService.GetCompetitorWithHistoryAsync(id);
        if (compWithOptions == null)
        {
            return NotFound();
        }
        if (compWithOptions.ClubId != clubId)
        {
            return Unauthorized();
        }

        compWithOptions.BoatClassOptions =
            (await _clubService.GetAllBoatClasses(clubId))
            .OrderBy(c => c.Name);
        var fleets = (await _clubService.GetAllFleets(clubId))
            .Where(f => f.FleetType == Api.Enumerations.FleetType.SelectedBoats)
            .OrderBy(f => f.Name);
        compWithOptions.FleetOptions = fleets.MapList(x => x.ToSummary());

        var club = await _clubService.GetMinimalClub(clubId);
        if (club.EnableHandicapScoring)
        {
            compWithOptions.HandicapRatings = await _handicapService.GetCompetitorHandicapsAsync(id);
            if (compWithOptions.BoatClassId != Guid.Empty)
            {
                compWithOptions.ClassHandicapRatings =
                    await _handicapService.GetClassHandicapsAsync(compWithOptions.BoatClassId);
            }
        }

        if (club.EnableCustomCompetitorFields)
        {
            await PopulateCustomFieldValuesAsync(compWithOptions, clubId, id);
        }

        return View(compWithOptions);
    }

    // POST: Competitor/Edit/5
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = AuthorizationPolicies.RaceScorekeeper)]
    public async Task<ActionResult> Edit(
        string clubInitials,
        Guid id,
        CompetitorWithOptionsViewModel competitor,
        string returnUrl = null)
    {
        ViewData["ReturnUrl"] = returnUrl;

        // The policy only covers the club in the URL, so don't trust the form's.
        competitor.ClubId = await _clubService.GetClubId(clubInitials);

        try
        {
            await AddSaveErrorsToModelStateAsync(competitor);

            var club = await _clubService.GetMinimalClub(competitor.ClubId);
            await ValidateEditCustomFieldValuesAsync(competitor, club.EnableCustomCompetitorFields);

            if (!ModelState.IsValid)
            {
                AddModelStateValidationSummary();
                await PopulateEditOptionsAsync(competitor);
                return View(competitor);
            }

            await _competitorService.SaveAsync(competitor, await GetUserStringAsync());

            if (club.EnableCustomCompetitorFields)
            {
                await SaveCustomFieldValuesAsync(competitor.Id, competitor);
            }

            return _redirectHelper.SafeRedirect(Url, Request, returnUrl, "Index", "Competitor");
        }
        catch (Exception ex)
        {
            ModelState.AddModelError(string.Empty, "An error occurred editing this competitor.");
            if (!string.IsNullOrWhiteSpace(ex.Message))
            {
                ModelState.AddModelError(string.Empty, ex.Message);
            }

            await PopulateEditOptionsAsync(competitor);
            return View(competitor);
        }
    }

    private async Task AddSaveErrorsToModelStateAsync(CompetitorWithOptionsViewModel competitor)
    {
        var errors = await _competitorService.GetSaveErrors(competitor);
        if (errors == null)
        {
            return;
        }

        foreach (var error in errors)
        {
            ModelState.AddModelError(error.Key, error.Value);
        }
    }

    private async Task ValidateEditCustomFieldValuesAsync(
        CompetitorWithOptionsViewModel competitor,
        bool enableCustomCompetitorFields)
    {
        if (!enableCustomCompetitorFields || competitor.CustomFieldValues == null)
        {
            return;
        }

        await PopulatePostedCustomFieldDefinitionIdsAsync(competitor, competitor.ClubId);
        ValidateCustomFieldValues(competitor, ModelState);
        EnsureCustomFieldValueRows(competitor);
    }

    private void AddModelStateValidationSummary()
    {
        var modelStateErrors = ModelState
            .Where(kvp => kvp.Value?.Errors != null && kvp.Value.Errors.Count > 0)
            .SelectMany(kvp => kvp.Value.Errors.Select(error => $"{kvp.Key}: {error.ErrorMessage}"))
            .ToList();

        foreach (var modelError in modelStateErrors)
        {
            Console.WriteLine($"ModelState error: {modelError}");
        }

        if (modelStateErrors.Any())
        {
            ModelState.AddModelError(string.Empty, "Validation failed: " + string.Join(" | ", modelStateErrors));
        }
    }

    private async Task PopulateEditOptionsAsync(CompetitorWithOptionsViewModel competitor)
    {
        competitor.BoatClassOptions =
            (await _clubService.GetAllBoatClasses(competitor.ClubId))
            .OrderBy(c => c.Name);

        var fleets =
            (await _clubService.GetAllFleets(competitor.ClubId))
            .Where(f => f.FleetType == Api.Enumerations.FleetType.SelectedBoats)
            .OrderBy(f => f.Name);

        competitor.FleetOptions = fleets.MapList(x => x.ToSummary());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = AuthorizationPolicies.RaceScorekeeper)]
    public async Task<IActionResult> SaveNote(string clubInitials, CompetitorWithOptionsViewModel model)
    {
        if ((await _competitorService.GetCompetitorAsync(model.Id))?.ClubId != await _clubService.GetClubId(clubInitials))
        {
            return Unauthorized();
        }

        if (string.IsNullOrWhiteSpace(model.NewNote))
        {
            ModelState.AddModelError("NewNote", "Note cannot be empty.");
            // Reload the edit page with validation error
            return RedirectToAction("Edit", new { id = model.Id });
        }

        await _competitorService.AddCompetitorNote(model.Id, model.NewNote, await GetUserStringAsync());

        // Redirect back to the edit page
        return RedirectToAction("Edit", new { id = model.Id });
    }

    [HttpGet]
    // GET: Competitor/Delete/5
    [Authorize(Policy = AuthorizationPolicies.RaceScorekeeper)]
    public async Task<ActionResult> Delete(
        string clubInitials,
        Guid id)
    {
        var clubId = await _clubService.GetClubId(clubInitials);
        var competitor = await _competitorService.GetCompetitorAsync(id);
        if (competitor == null)
        {
            return NotFound();
        }
        if (competitor.ClubId != clubId)
        {
            return Unauthorized();
        }
        return View(competitor);
    }

    // POST: Competitor/Delete/5
    [HttpPost]
    [ActionName("Delete")]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = AuthorizationPolicies.RaceScorekeeper)]
    public async Task<ActionResult> PostDelete(string clubInitials, Guid id)
    {
        try
        {
            var clubId = await _clubService.GetClubId(clubInitials);
            var competitor = await _competitorService.GetCompetitorAsync(id);
            if (competitor.ClubId != clubId)
            {
                return Unauthorized();
            }
            await _competitorService.DeleteCompetitorAsync(id);

            return RedirectToAction("Index", "Competitor");
        }
        catch
        {
            ModelState.AddModelError(String.Empty,
                "An error occurred deleting this competitor. Are they assigned scores in existing races?");
            var competitor = await _competitorService.GetCompetitorAsync(id);
            return View(competitor);
        }
    }

    [HttpGet]
    [Authorize(Policy = AuthorizationPolicies.ClubAdmin)]
    // GET: Competitor/InactivateMultiple
    public async Task<ActionResult> InactivateMultiple(string clubInitials)
    {
        return View();
    }

    // POST: Competitor/InactivateAll
    [HttpPost]
    [ActionName("InactivateAll")]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = AuthorizationPolicies.ClubAdmin)]
    public async Task<ActionResult> PostInactivateMultiple(
        string clubInitials,
        [FromForm] DateTime sinceDate)
    {
        var clubId = await _clubService.GetClubId(clubInitials);
        if (!await _authService.CanUserEditRaces(User, clubId))
        {
            return Unauthorized();
        }
        await _competitorService.InactivateSince(clubId, sinceDate);

        return RedirectToAction("Index", "Competitor");
    }

	[HttpGet]
    [Authorize(Policy = AuthorizationPolicies.SeriesScorekeeper)]
    // GET: Competitor/ClearAltNumbers
    public async Task<ActionResult> ClearAltNumbers(string clubInitials)
	{
		return View();
	}

	// POST: Competitor/ClearAltNumbers
	[HttpPost]
	[ActionName("ClearAltNumbers")]
	[ValidateAntiForgeryToken]
    [Authorize(Policy = AuthorizationPolicies.SeriesScorekeeper)]
    public async Task<ActionResult> PostClearAltNumbers(string clubInitials)
	{
        var clubId = await _clubService.GetClubId(clubInitials);

        await _competitorService.ClearAltNumbers(clubId);

		return RedirectToAction("Index", "Competitor");
	}

    [HttpPost]
    [ActionName("SetAlternativeSailNumber")]
    [ValidateAntiForgeryToken]
    public async Task<ActionResult> PostSetAlternativeSailNumber(
        string clubInitials,
        CompetitorAlternativeSailNumberUpdateViewModel model)
    {
        if (!ModelState.IsValid)
        {
            return BadRequest(ModelState);
        }

        var competitor = await _competitorService.GetCompetitorAsync(model.CompetitorId);
        if (competitor == null)
        {
            return NotFound();
        }

        var canEdit = await _authService.CanUserEditRaces(User, competitor.ClubId)
            || await _authService.CanUserEditSeries(User, competitor.ClubId)
            || await _authService.IsUserClubAdministrator(User, competitor.ClubId)
            || await _authService.IsUserFullAdmin(User);

        if (!canEdit)
        {
            return Unauthorized();
        }

        await _competitorService.SetAlternativeSailNumber(
            model.CompetitorId,
            model.AlternativeSailNumber,
            model.ConflictResolution,
            await GetUserStringAsync());

        var normalizedAlt = string.IsNullOrWhiteSpace(model.AlternativeSailNumber)
            ? null
            : model.AlternativeSailNumber.Trim();

        return new JsonResult(new
        {
            competitorId = model.CompetitorId,
            alternativeSailNumber = normalizedAlt
        });
    }

    [HttpPost]
    [ActionName("SetCompActive")]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = AuthorizationPolicies.RaceScorekeeper)]
    public async Task<ActionResult> PostCompActive(
        string clubInitials,
        CompetitorActivateViewModel compActivate)
    {
        var clubId = await _clubService.GetClubId(clubInitials);

        await _competitorService.SetCompetitorActive(clubId, 
            compActivate.CompetitorId,
            compActivate.Active,
            await GetUserStringAsync());
        return new JsonResult(new object()); ;

    }

	[HttpGet]
    [Authorize(Policy = AuthorizationPolicies.RaceScorekeeper)]
    public async Task<ActionResult> Utilities(
        		string clubInitials,
                		string returnUrl = null)
    {
        ViewData["ReturnUrl"] = returnUrl;
		var clubId = await _clubService.GetClubId(clubInitials);

		var competitors = await _competitorService
			.GetCompetitorsAsync(clubInitials, true);
        var compVm = competitors.MapList(x => x.ToIndexViewModel());
		var vm = new ClubCollectionViewModel<CompetitorIndexViewModel>
        {
			ClubInitials = clubInitials,
			List = compVm,
			CanEdit = await _authService.CanUserEditRaces(User, clubInitials)
		};
		return View(vm);
	}

    public async Task<ActionResult> ExportCsv(
        string clubInitials,
        string fleetId = default,
        string regattaId = default,
        bool includeInactive = false)
    {
        var clubId = await _clubService.GetClubId(clubInitials);
        IDictionary<string, IEnumerable<Competitor>> competitors = null;
        SeriesResultsTemplate template = null;
        Dictionary<Guid, CompetitorFieldDefinition> customFieldDefinitions = new();

        try
        {
            if (fleetId != default)
            {
                competitors = await _competitorService.GetCompetitorsForFleetAsync(clubId, new Guid(fleetId), includeInactive);
            }
            else if (regattaId != default)
            {
                competitors = await _competitorService.GetCompetitorsForRegattaAsync(clubId, new Guid(regattaId), includeInactive);
                // Load the regatta's template if available
                var regatta = await _regattaService.GetRegattaAsync(new Guid(regattaId));
                if (regatta?.Series.FirstOrDefault() is { } firstSeries)
                {
                    template = firstSeries.SeriesResultsTemplate;
                }
            }
            else
            {
                var allCompetitors = await _competitorService.GetCompetitorsAsync(clubId, includeInactive);
                competitors = new Dictionary<string, IEnumerable<Competitor>>
                {
                    { clubInitials, allCompetitors }
                };
            }
        }
        catch (InvalidOperationException)
        {
            competitors = null;
        }
        if (competitors == null)
        {
            return new NotFoundResult();
        }

        // Load custom field definitions if template specifies them
        if (template?.CustomFields?.Any() == true)
        {
            var definitions = await _competitorFieldService.GetFieldDefinitionsAsync(clubId);
            customFieldDefinitions = definitions.ToDictionary(d => d.Id, d => d);
        }

        var filename = competitors.Count != 1 ? "competitors.csv" : $"{competitors.First().Key}.csv";

        Stream csv;
        if (customFieldDefinitions.Any())
        {
            var customFields = _customViewService.GetVisibleCustomFields(template);
            csv = _csvService.GetCsv(competitors, template, customFieldDefinitions);
        }
        else
        {
            csv = _csvService.GetCsv(competitors);
        }

        return File(csv, "text/csv", filename);
    }

    public async Task<ActionResult> ExportHtml(
        string clubInitials,
        string fleetId = default,
        string regattaId = default,
        bool includeInactive = false)
    {
        var clubId = await _clubService.GetClubId(clubInitials);
        IDictionary<string, IEnumerable<Competitor>> competitors = null;
        SeriesResultsTemplate template = null;
        Dictionary<Guid, CompetitorFieldDefinition> customFieldDefinitions = new();

        try
        {
            if (fleetId != default)
            {
                competitors = await _competitorService.GetCompetitorsForFleetAsync(clubId, new Guid(fleetId), includeInactive);
            }
            else if (regattaId != default)
            {
                competitors = await _competitorService.GetCompetitorsForRegattaAsync(clubId, new Guid(regattaId), includeInactive);
                // Load the regatta's template if available
                var regatta = await _regattaService.GetRegattaAsync(new Guid(regattaId));
                if (regatta?.Series.FirstOrDefault() is { } firstSeries)
                {
                    template = firstSeries.SeriesResultsTemplate;
                }
            }
            else
            {
                var allCompetitors = await _competitorService.GetCompetitorsAsync(clubId, includeInactive);
                competitors = new Dictionary<string, IEnumerable<Competitor>>
                {
                    { clubInitials, allCompetitors }
                };
            }
        }
        catch (InvalidOperationException)
        {
            competitors = null;
        }
        if (competitors == null)
        {
            return new NotFoundResult();
        }

        // Load custom field definitions if template specifies them
        if (template?.CustomFields?.Any() == true)
        {
            var definitions = await _competitorFieldService.GetFieldDefinitionsAsync(clubId);
            customFieldDefinitions = definitions.ToDictionary(d => d.Id, d => d);
        }

        var filename = competitors.Count != 1 ? "competitors.html" : $"{competitors.First().Key}.html";
        var disposition = $"attachment; filename=\"{filename}\"; filename*=UTF-8''{filename}";
        Response.Headers.Append("content-disposition", disposition);

        var vm = new CompetitorExportViewModel
        {
            Competitors = competitors,
            Template = template,
            CustomFieldDefinitions = customFieldDefinitions
        };

        return View(vm);
    }

    [HttpGet]
    [Authorize(Policy = AuthorizationPolicies.RaceScorekeeper)]
    public async Task<ActionResult> AddHandicap(string clubInitials, Guid competitorId)
    {
        var clubId = await _clubService.GetClubId(clubInitials);
        var competitor = await _competitorService.GetCompetitorAsync(competitorId);
        if (competitor == null || competitor.ClubId != clubId)
            return NotFound();

        var handicapSystems = await _handicapService.GetHandicapSystemsAsync(clubId);

        var vm = new CompetitorHandicapViewModel
        {
            CompetitorId = competitorId,
            CompetitorName = competitor.Name,
            ClubInitials = clubInitials,
            HandicapSystemOptions = handicapSystems,
            HandicapSystemId = handicapSystems.Count == 1 ? handicapSystems[0].Id : Guid.Empty
        };
        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = AuthorizationPolicies.RaceScorekeeper)]
    public async Task<ActionResult> AddHandicap(string clubInitials, CompetitorHandicapViewModel model)
    {
        var clubId = await _clubService.GetClubId(clubInitials);
        if ((await _competitorService.GetCompetitorAsync(model.CompetitorId))?.ClubId != clubId)
        {
            return Unauthorized();
        }
        if (!ModelState.IsValid)
        {
            model.ClubInitials = clubInitials;
            model.HandicapSystemOptions = await _handicapService.GetHandicapSystemsAsync(clubId);
            if (model.HandicapSystemId == Guid.Empty && model.HandicapSystemOptions.Count == 1)
            {
                model.HandicapSystemId = model.HandicapSystemOptions[0].Id;
            }
            var competitor = await _competitorService.GetCompetitorAsync(model.CompetitorId);
            model.CompetitorName = competitor?.Name;
            return View(model);
        }

        var handicap = new CompetitorHandicap
        {
            Id = Guid.Empty,
            CompetitorId = model.CompetitorId,
            HandicapSystemId = model.HandicapSystemId,
            Value = model.Value,
            EffectiveFrom = model.EffectiveFrom,
            EffectiveTo = model.EffectiveTo,
            Notes = model.Notes
        };

        try
        {
            await _handicapService.SaveCompetitorHandicapAsync(handicap);
        }
        catch (UnauthorizedAccessException)
        {
            return Unauthorized();
        }
        catch (Exception ex)
        {
            ModelState.AddModelError(string.Empty, ex.Message);
            model.ClubInitials = clubInitials;
            model.HandicapSystemOptions = await _handicapService.GetHandicapSystemsAsync(clubId);
            var competitor = await _competitorService.GetCompetitorAsync(model.CompetitorId);
            model.CompetitorName = competitor?.Name;
            return View(model);
        }

        return RedirectToAction("Edit", new { clubInitials, id = model.CompetitorId });
    }

    [HttpGet]
    [Authorize(Policy = AuthorizationPolicies.RaceScorekeeper)]
    public async Task<ActionResult> EditHandicapEntry(string clubInitials, Guid competitorId, Guid handicapId)
    {
        var clubId = await _clubService.GetClubId(clubInitials);
        var competitor = await _competitorService.GetCompetitorAsync(competitorId);
        if (competitor == null || competitor.ClubId != clubId)
            return NotFound();

        var handicaps = await _handicapService.GetCompetitorHandicapsAsync(competitorId);
        var handicap = handicaps.FirstOrDefault(h => h.Id == handicapId);
        if (handicap == null)
            return NotFound();

        var vm = new CompetitorHandicapViewModel
        {
            Id = handicap.Id,
            CompetitorId = competitorId,
            HandicapSystemId = handicap.HandicapSystemId,
            Value = handicap.Value,
            EffectiveFrom = handicap.EffectiveFrom,
            EffectiveTo = handicap.EffectiveTo,
            Notes = handicap.Notes,
            CompetitorName = competitor.Name,
            ClubInitials = clubInitials,
            HandicapSystemOptions = await _handicapService.GetHandicapSystemsAsync(clubId)
        };

        if (vm.HandicapSystemId == Guid.Empty && vm.HandicapSystemOptions.Count == 1)
        {
            vm.HandicapSystemId = vm.HandicapSystemOptions[0].Id;
        }

        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = AuthorizationPolicies.RaceScorekeeper)]
    public async Task<ActionResult> EditHandicapEntry(string clubInitials, CompetitorHandicapViewModel model)
    {
        var clubId = await _clubService.GetClubId(clubInitials);
        if ((await _competitorService.GetCompetitorAsync(model.CompetitorId))?.ClubId != clubId)
        {
            return Unauthorized();
        }
        if (!ModelState.IsValid)
        {
            model.ClubInitials = clubInitials;
            model.HandicapSystemOptions = await _handicapService.GetHandicapSystemsAsync(clubId);
            if (model.HandicapSystemId == Guid.Empty && model.HandicapSystemOptions.Count == 1)
            {
                model.HandicapSystemId = model.HandicapSystemOptions[0].Id;
            }
            var competitor = await _competitorService.GetCompetitorAsync(model.CompetitorId);
            model.CompetitorName = competitor?.Name;
            return View(model);
        }

        var handicap = new CompetitorHandicap
        {
            Id = model.Id,
            CompetitorId = model.CompetitorId,
            HandicapSystemId = model.HandicapSystemId,
            Value = model.Value,
            EffectiveFrom = model.EffectiveFrom,
            EffectiveTo = model.EffectiveTo,
            Notes = model.Notes
        };

        try
        {
            await _handicapService.SaveCompetitorHandicapAsync(handicap);
        }
        catch (UnauthorizedAccessException)
        {
            return Unauthorized();
        }
        catch (Exception ex)
        {
            ModelState.AddModelError(string.Empty, ex.Message);
            model.ClubInitials = clubInitials;
            model.HandicapSystemOptions = await _handicapService.GetHandicapSystemsAsync(clubId);
            if (model.HandicapSystemId == Guid.Empty && model.HandicapSystemOptions.Count == 1)
            {
                model.HandicapSystemId = model.HandicapSystemOptions[0].Id;
            }
            var competitor = await _competitorService.GetCompetitorAsync(model.CompetitorId);
            model.CompetitorName = competitor?.Name;
            return View(model);
        }

        return RedirectToAction("Edit", new { clubInitials, id = model.CompetitorId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = AuthorizationPolicies.RaceScorekeeper)]
    public async Task<ActionResult> DeleteHandicap(string clubInitials, Guid handicapId, Guid competitorId)
    {
        if ((await _competitorService.GetCompetitorAsync(competitorId))?.ClubId != await _clubService.GetClubId(clubInitials))
        {
            return Unauthorized();
        }
        if (!(await _handicapService.GetCompetitorHandicapsAsync(competitorId)).Any(h => h.Id == handicapId))
        {
            return NotFound();
        }
        try
        {
            await _handicapService.DeleteCompetitorHandicapAsync(handicapId);
        }
        catch
        {
            // non-critical: redirect regardless
        }
        return RedirectToAction("Edit", new { clubInitials, id = competitorId });
    }

    private async Task PopulateHighlyVisibleCustomFieldValuesForIndexAsync(
        Guid clubId,
        IList<CompetitorIndexViewModel> competitors)
    {
        if (competitors == null || competitors.Count == 0)
        {
            return;
        }

        var club = await _clubService.GetMinimalClub(clubId);
        if (!club.EnableCustomCompetitorFields)
        {
            foreach (var competitor in competitors)
            {
                competitor.HighlyVisibleCustomFieldValues = new List<CompetitorIndexCustomFieldValueViewModel>();
            }

            return;
        }

        var visibleDefinitions = (await _competitorFieldService.GetFieldDefinitionsAsync(clubId))
            .Where(d => d.HighlyVisible == true)
            .OrderBy(d => d.DisplayOrder)
            .ThenBy(d => d.Name)
            .ToList();

        foreach (var competitor in competitors)
        {
            var values = await _competitorFieldService.GetValuesForCompetitorAsync(competitor.Id);
            competitor.HighlyVisibleCustomFieldValues = visibleDefinitions
                .Select(definition => new CompetitorIndexCustomFieldValueViewModel
                {
                    Label = string.IsNullOrWhiteSpace(definition.DisplayHeader)
                        ? definition.Name
                        : definition.DisplayHeader,
                    Value = ResolveCurrentCustomFieldValue(values, definition.Id)
                })
                .ToList();
        }
    }

    private static string ResolveCurrentCustomFieldValue(
        IList<Core.Model.CompetitorFieldValue> values,
        Guid fieldDefinitionId)
    {
        var fieldValues = (values ?? new List<Core.Model.CompetitorFieldValue>())
            .Where(v => v.FieldDefinitionId == fieldDefinitionId)
            .Where(v => !string.IsNullOrWhiteSpace(v.Value))
            .ToList();

        if (!fieldValues.Any())
        {
            return "—";
        }

        var undated = fieldValues.FirstOrDefault(v => !v.EffectiveFrom.HasValue && !v.EffectiveTo.HasValue);
        if (undated != null)
        {
            return undated.Value;
        }

        var today = DateTime.UtcNow.Date;
        var currentValue = fieldValues
            .Where(v => (!v.EffectiveFrom.HasValue || v.EffectiveFrom.Value.Date <= today)
                && (!v.EffectiveTo.HasValue || v.EffectiveTo.Value.Date >= today))
            .OrderByDescending(v => v.EffectiveFrom ?? DateTime.MinValue)
            .ThenByDescending(v => v.EffectiveTo ?? DateTime.MaxValue)
            .FirstOrDefault();

        if (currentValue != null)
        {
            return currentValue.Value;
        }

        var mostRecent = fieldValues
            .OrderByDescending(v => v.EffectiveFrom ?? DateTime.MinValue)
            .ThenByDescending(v => v.EffectiveTo ?? DateTime.MaxValue)
            .First();

        return mostRecent?.Value ?? "—";
    }

    private async Task PopulateHighlyVisibleCreateMultipleFieldsAsync(
        MultipleCompetitorsWithOptionsViewModel model,
        Guid clubId)
    {
        var club = await _clubService.GetMinimalClub(clubId);
        if (!club.EnableCustomCompetitorFields)
        {
            model.HighlyVisibleFieldDefinitions = new List<CompetitorFieldDefinition>();
            return;
        }

        var visibleDefinitions = (await _competitorFieldService.GetFieldDefinitionsAsync(clubId))
            .Where(d => d.HighlyVisible == true)
            .OrderBy(d => d.DisplayOrder)
            .ThenBy(d => d.Name)
            .ToList();

        model.HighlyVisibleFieldDefinitions = visibleDefinitions;

        if (model.Competitors == null)
        {
            model.Competitors = new List<CompetitorViewModel>();
            return;
        }

        foreach (var competitor in model.Competitors.Where(c => c != null))
        {
            var existingByField = (competitor.CustomFieldValues ?? new List<CompetitorCustomFieldInputViewModel>())
                .Where(v => v != null)
                .GroupBy(v => v.FieldDefinitionId)
                .ToDictionary(g => g.Key, g => g.First());

            competitor.CustomFieldValues = visibleDefinitions
                .Select(definition =>
                {
                    existingByField.TryGetValue(definition.Id, out var existingValue);
                    return new CompetitorCustomFieldInputViewModel
                    {
                        FieldDefinitionId = definition.Id,
                        Name = definition.Name,
                        DisplayHeader = definition.DisplayHeader,
                        DataType = definition.DataType,
                        Value = existingValue?.Value
                    };
                })
                .ToList();
        }
    }

    private async Task PopulateCustomFieldValuesAsync(CompetitorWithOptionsViewModel model, Guid clubId, Guid competitorId)
    {
        var club = await _clubService.GetMinimalClub(clubId);
        if (!club.EnableCustomCompetitorFields)
        {
            model.CustomFieldValues = new List<CompetitorCustomFieldViewModel>();
            return;
        }

        var definitions = await _competitorFieldService.GetFieldDefinitionsAsync(clubId);
        var values = competitorId != Guid.Empty
            ? await _competitorFieldService.GetValuesForCompetitorAsync(competitorId)
            : new List<Core.Model.CompetitorFieldValue>();

        var valuesByDefinition = values
            .GroupBy(v => v.FieldDefinitionId)
            .ToDictionary(g => g.Key, g => g.ToList());

        model.CustomFieldValues = definitions
            .Select(definition =>
            {
                var existingValues = valuesByDefinition.TryGetValue(definition.Id, out var rows) && rows.Any()
                    ? rows
                    : new List<Core.Model.CompetitorFieldValue>();

                return new CompetitorCustomFieldViewModel
                {
                    FieldDefinitionId = definition.Id,
                    Name = definition.Name,
                    DisplayHeader = definition.DisplayHeader,
                    DataType = definition.DataType,
                    Values = existingValues
                        .Select(v => new CompetitorCustomFieldValueViewModel
                        {
                            Id = v.Id,
                            Value = v.Value,
                            EffectiveFrom = v.EffectiveFrom,
                            EffectiveTo = v.EffectiveTo
                        })
                        .ToList(),
                    ShowDates = true,
                    IsHighlyVisible = definition.HighlyVisible == true
                };
            })
            .ToList();

        EnsureCustomFieldValueRows(model);
    }

    private async Task PopulatePostedCustomFieldDefinitionIdsAsync(CompetitorWithOptionsViewModel model, Guid clubId)
    {
        if (model.CustomFieldValues == null || !model.CustomFieldValues.Any())
        {
            return;
        }

        var definitions = await _competitorFieldService.GetFieldDefinitionsAsync(clubId);
        var definitionsByIndex = definitions.ToList();

        for (var i = 0; i < model.CustomFieldValues.Count; i++)
        {
            var field = model.CustomFieldValues[i];
            if (field == null)
            {
                continue;
            }

            if (i < definitionsByIndex.Count)
            {
                if (field.FieldDefinitionId == Guid.Empty)
                {
                    field.FieldDefinitionId = definitionsByIndex[i].Id;
                }

                field.ShowDates = true;
                field.IsHighlyVisible = definitionsByIndex[i].HighlyVisible == true;
            }
        }
    }

    private void EnsureCustomFieldValueRows(CompetitorWithOptionsViewModel model)
    {
        if (model.CustomFieldValues == null)
        {
            model.CustomFieldValues = new List<CompetitorCustomFieldViewModel>();
            return;
        }

        foreach (var field in model.CustomFieldValues.Where(f => f != null))
        {
            if (field.Values == null)
            {
                field.Values = new List<CompetitorCustomFieldValueViewModel>();
            }

            if (!field.Values.Any())
            {
                field.Values.Add(new CompetitorCustomFieldValueViewModel());
            }
        }
    }

    private void ValidateCustomFieldValues(CompetitorWithOptionsViewModel competitor, ModelStateDictionary modelState)
    {
        if (competitor.CustomFieldValues == null)
        {
            return;
        }

        foreach (var field in competitor.CustomFieldValues.Where(f => f != null))
        {
            var rows = (field.Values ?? new List<CompetitorCustomFieldValueViewModel>())
                .Where(v => v != null)
                .Where(v => !string.IsNullOrWhiteSpace(v.Value)
                    || v.EffectiveFrom.HasValue
                    || v.EffectiveTo.HasValue)
                .ToList();

            for (var i = 0; i < rows.Count; i++)
            {
                if (rows[i].EffectiveFrom.HasValue && rows[i].EffectiveTo.HasValue && rows[i].EffectiveFrom > rows[i].EffectiveTo)
                {
                    modelState.AddModelError(string.Empty, $"The start date for '{field.Name}' must be on or before the end date.");
                    continue;
                }

                for (var j = i + 1; j < rows.Count; j++)
                {
                    if (RangesOverlap(rows[i].EffectiveFrom, rows[i].EffectiveTo, rows[j].EffectiveFrom, rows[j].EffectiveTo))
                    {
                        modelState.AddModelError(string.Empty, $"Date ranges for '{field.Name}' must not overlap.");
                    }
                }
            }
        }
    }

    private static bool RangesOverlap(DateTime? effectiveFrom1, DateTime? effectiveTo1, DateTime? effectiveFrom2, DateTime? effectiveTo2)
    {
        var start1 = effectiveFrom1 ?? DateTime.MinValue.Date;
        var end1 = effectiveTo1 ?? DateTime.MaxValue.Date;
        var start2 = effectiveFrom2 ?? DateTime.MinValue.Date;
        var end2 = effectiveTo2 ?? DateTime.MaxValue.Date;

        return start1 <= end2 && start2 <= end1;
    }

    private async Task SaveCustomFieldValuesAsync(Guid competitorId, CompetitorWithOptionsViewModel competitor)
    {
        if (competitor.CustomFieldValues == null)
        {
            return;
        }

        var club = await _clubService.GetMinimalClub(competitor.ClubId);
        if (!club.EnableCustomCompetitorFields)
        {
            return;
        }

        var existingValues = await _competitorFieldService.GetValuesForCompetitorAsync(competitorId);

        foreach (var field in competitor.CustomFieldValues.Where(f => f != null))
        {
            var submittedRows = (field.Values ?? new List<CompetitorCustomFieldValueViewModel>())
                .Where(v => v != null)
                .Where(v => !string.IsNullOrWhiteSpace(v.Value)
                    || v.EffectiveFrom.HasValue
                    || v.EffectiveTo.HasValue)
                .ToList();

            var submittedValueIds = new HashSet<Guid>(submittedRows
                .Where(v => v.Id.HasValue)
                .Select(v => v.Id.Value));

            foreach (var submittedRow in submittedRows)
            {
                var existingValue = submittedRow.Id.HasValue
                    ? existingValues.FirstOrDefault(v => v.Id == submittedRow.Id.Value)
                    : null;

                var modelValue = new Core.Model.CompetitorFieldValue
                {
                    Id = submittedRow.Id ?? Guid.Empty,
                    CompetitorId = competitorId,
                    FieldDefinitionId = field.FieldDefinitionId,
                    Value = submittedRow.Value,
                    EffectiveFrom = submittedRow.EffectiveFrom,
                    EffectiveTo = submittedRow.EffectiveTo
                };

                if (existingValue != null)
                {
                    modelValue.Id = existingValue.Id;
                }

                await _competitorFieldService.SaveValueAsync(modelValue);
            }

            var existingFieldValues = existingValues
                .Where(v => v.FieldDefinitionId == field.FieldDefinitionId)
                .ToList();

            foreach (var existingFieldValue in existingFieldValues.Where(v => !submittedValueIds.Contains(v.Id)))
            {
                await _competitorFieldService.DeleteValueAsync(existingFieldValue.Id);
            }
        }
    }

    private async Task<string> GetUserStringAsync()
    {
        var user = await _userManager.GetUserAsync(User);
        return user.GetDisplayName();
    }

}
