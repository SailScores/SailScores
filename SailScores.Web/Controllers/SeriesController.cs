using System.Text;
using System.Web;
using System.IO;
using System.Net.Http;
using AspNetCoreGeneratedDocument;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Cors;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using SailScores.Core.Model;
using SailScores.Core.Services;
using SailScores.Identity.Entities;
using SailScores.Web.Framing;
using SailScores.Web.Authorization;
using SailScores.Web.Models.SailScores;
using SailScores.Web.Services;
using SailScores.Web.Services.Interfaces;
using SailScores.Web.Mapping;
using IAuthorizationService = SailScores.Web.Services.Interfaces.IAuthorizationService;
using ISeriesService = SailScores.Web.Services.Interfaces.ISeriesService;

namespace SailScores.Web.Controllers;

public class SeriesController : Controller
{

    private readonly ISeriesService _seriesService;
    private readonly Core.Services.IClubService _clubService;
    private readonly IAuthorizationService _authService;
    private readonly IAdminTipService _adminTipService;
    private readonly ICsvService _csvService;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IForwarderService _forwarderService;
    private readonly Core.Services.IFleetService _fleetService;
    private readonly Core.Services.Interfaces.ISeriesResultsTemplateService _templateService;
    private readonly Core.Services.Interfaces.ICompetitorFieldService _competitorFieldService;
    private readonly IRedirectHelper _redirectHelper;
    private readonly ISeriesShareService _seriesShareService;
    private readonly IRaceSetPageService _raceSetPageService;
    private readonly ITeamPageService _teamPageService;
    private readonly IWhatIfService _whatIfService;

    public SeriesController(
        ISeriesService seriesService,
        Core.Services.IClubService clubService,
        IAuthorizationService authService,
        IAdminTipService adminTipService,
        ICsvService csvService,
        IForwarderService forwarderService,
        Core.Services.IFleetService fleetService,
        Core.Services.Interfaces.ISeriesResultsTemplateService templateService,
        Core.Services.Interfaces.ICompetitorFieldService competitorFieldService,
        UserManager<ApplicationUser> userManager,
        IRedirectHelper redirectHelper,
        ISeriesShareService seriesShareService,
        IRaceSetPageService raceSetPageService,
        ITeamPageService teamPageService,
        IWhatIfService whatIfService)
    {
        _seriesService = seriesService;
        _clubService = clubService;
        _authService = authService;
        _adminTipService = adminTipService;
        _csvService = csvService;
        _forwarderService = forwarderService;
        _fleetService = fleetService;
        _templateService = templateService;
        _competitorFieldService = competitorFieldService;
        _userManager = userManager;
        _redirectHelper = redirectHelper;
        _seriesShareService = seriesShareService;
        _raceSetPageService = raceSetPageService;
        _teamPageService = teamPageService;
        _whatIfService = whatIfService;
    }

    // GET: Series. A season, fleet or filter gives one season's list, which clubs embed on their websites.
    [ResponseCache(Duration = 900, VaryByQueryKeys = new[] { EmbedMode.QueryKey, "season", "fleet", "show" })]
    [AllowFraming]
    public async Task<ActionResult> Index(
        string clubInitials,
        [FromQuery] string season = null,
        [FromQuery] string fleet = null,
        [FromQuery] SeriesListFilter show = SeriesListFilter.All)
    {
        ViewData["ClubInitials"] = clubInitials.ToUpperInvariant();

        var model = String.IsNullOrWhiteSpace(season) && String.IsNullOrWhiteSpace(fleet) && show == SeriesListFilter.All
            ? new SeriesListViewModel { List = await _seriesService.GetNonRegattaSeriesSummariesAsync(clubInitials) }
            : await _seriesService.GetSeasonSeriesListAsync(clubInitials, season, fleet, show);
        var clubId = await _clubService.GetClubId(clubInitials);
        model.ClubInitials = clubInitials;
        model.ClubName = await _clubService.GetClubName(clubInitials);
        model.CanEdit = await _authService.CanUserEdit(User, clubId);
        model.CanEditSeries = await _authService.CanUserEditSeries(User, clubId);

        return View(model);
    }

    [AllowFraming]
    public async Task<ActionResult> Details(
        string clubInitials,
        string season,
        string seriesName)
    {
        ViewData["ClubInitials"] = clubInitials;

        var series = await _seriesService.GetSeriesAsync(clubInitials, season, seriesName);
        if (series == null)
        {
            var forward = await _forwarderService.GetSeriesForwarding(clubInitials, season, seriesName);
            if (forward != null)
            {
                return Redirect($"/{Uri.EscapeDataString(forward.NewClubInitials)}/" +
                    $"{forward.NewSeasonUrlName}/{forward.NewSeriesUrlName}");
            }
            else
            {
                return NotFound();
            }
        }

        // Get fleet name if series has a fleet assigned
        if (series.FleetId.HasValue)
        {
            var fleet = await _fleetService.Get(series.FleetId.Value);
            if (fleet != null)
            {
                ViewData["FleetName"] = fleet.Name;
            }
        }

        var club = await _clubService.GetMinimalClub(clubInitials);
        ViewData["DefaultDateFormat"] = club.DefaultDateFormat;

        var preview = _seriesShareService.GetLinkPreview(series, club);
        ViewData["ogTitle"] = preview.Title;
        ViewData["ogDescription"] = preview.Description;
        ViewData["MetaDescription"] = preview.MetaDescription;
        if (preview.ImageVersion != null)
        {
            ViewData["ogImagePath"] = SeriesShareImagePaths.GetPath(
                clubInitials, season, seriesName, preview.ImageVersion, SeriesShareImageVariant.Wide);
            ViewData["ogImageWidth"] = SeriesShareImagePaths.WideWidth;
            ViewData["ogImageHeight"] = SeriesShareImagePaths.WideHeight;
            ViewData["ogImageAlt"] = preview.ImageAlt;
            ViewData["ShareImagePath"] = SeriesShareImagePaths.GetPath(
                clubInitials, season, seriesName, preview.ImageVersion, SeriesShareImageVariant.Tall);
            ViewData["ShareImageFileName"] = preview.ImageFileName;
        }
        ViewData["ShareCaption"] = preview.Caption;
        ViewData["EmbedFleets"] = await _seriesService.GetFleetsForSeriesListAsync(club.Id, series.FleetId);

        var canEdit = false;
        var canEditSeries = false;
        if (User != null && (User.Identity?.IsAuthenticated ?? false))
        {
            canEdit = await _authService.CanUserEdit(User, club.Id);
            canEditSeries = await _authService.CanUserEditSeries(User, club.Id);
        }
        // Heats series (HMS) add races on the RaceSet page.
        if (canEdit)
        {
            var usesHeats = await _raceSetPageService.UsesHeatsAsync(series);
            ViewData["UsesHeats"] = usesHeats;
            if (usesHeats)
            {
                ViewData["HeatChecks"] = await _raceSetPageService.GetSeriesChecksAsync(clubInitials, series.Id);
            }
        }
        ViewData["FleetBoard"] = await _raceSetPageService.GetFleetBoardLinkAsync(clubInitials, series);
        // A regatta's series links back to the regatta page.
        ViewData["Regatta"] = await _raceSetPageService.GetRegattaLinkAsync(clubInitials, series);
        // A team racing stage: scorekeepers get its next race.
        ViewData["TeamStage"] = await _teamPageService.GetStageLinksAsync(club.Id, clubInitials, series);

        return View(new ClubItemViewModel<Core.Model.Series>
        {
            Item = series,
            ClubInitials = clubInitials,
            ClubName = club.Name,
            ClubLogoFileId = club.LogoFileId,
            CanEdit = canEdit,
            CanEditSeries = canEditSeries
        });
    }

    public async Task<ActionResult> ExportCsv(
        string id)
    {
        Core.Model.Series series;
        try
        {
            series = await _seriesService.GetSeriesAsync(new Guid(id));
        } catch (InvalidOperationException)
        {
            series = null;
        }
        if (series == null)
        {
            return new NotFoundResult();
        }

        var filename = series.Name.Contains(series.Season.Name) ? $"{series.Name}.csv" : $"{series.Season.Name} {series.Name}.csv";

        // Resolve template: use series template if set, otherwise fall back to club defaults
        SeriesResultsTemplate template = series.SeriesResultsTemplate;
        if (template == null)
        {
            // Load minimal club to get template defaults
            var club = await _clubService.GetMinimalClub(series.ClubId);
            if (club != null)
            {
                // Determine if this series is a regatta
                bool isRegatta = series.Type == SeriesType.Regatta;

                if (isRegatta && club.DefaultRegattaSeriesResultsTemplateId.HasValue)
                {
                    template = await _templateService.GetTemplateAsync(club.DefaultRegattaSeriesResultsTemplateId.Value);
                }
                else if (series.Type == SeriesType.Summary && club.DefaultSummarySeriesResultsTemplateId.HasValue)
                {
                    template = await _templateService.GetTemplateAsync(club.DefaultSummarySeriesResultsTemplateId.Value);
                }
                else if (club.DefaultSeriesResultsTemplateId.HasValue)
                {
                    template = await _templateService.GetTemplateAsync(club.DefaultSeriesResultsTemplateId.Value);
                }
            }
        }

        // Get custom field definitions if template exists
        var customFieldDefinitions = new Dictionary<Guid, CompetitorFieldDefinition>();
        if (template != null)
        {
            var definitions = await _competitorFieldService.GetFieldDefinitionsAsync(series.ClubId);
            customFieldDefinitions = definitions?.ToDictionary(d => d.Id, d => d) ?? new Dictionary<Guid, CompetitorFieldDefinition>();
        }

        Stream csv = _csvService.GetCsv(series, template);

        return File(csv, "text/csv", filename);
    }

    public async Task<ActionResult> ExportHtml(
        string id)
    {
        var series = await _seriesService.GetSeriesAsync(new Guid(id));
        if (series == null)
        {
            return new NotFoundResult();
        }
        var club = await _clubService.GetMinimalClub(series.ClubId);
        ViewData["DefaultDateFormat"] = club.DefaultDateFormat;
        var filename = series.Name.Contains(series.Season.Name) ? series.Name : $"{series.Season.Name} {series.Name}";
        // urlencode helps with unicode values, but replaces (valid) spaces.
        filename = HttpUtility.UrlEncode(filename + ".html", Encoding.UTF8);
        filename = filename.Replace("+", " ");
        var disposition = $"attachment; filename=\"{filename}\"; filename*=UTF-8''{filename}";
        Response.Headers.Append("content-disposition", disposition);

        return View(series);
    }

    [EnableCors(EmbedMode.DataCorsPolicy)]
    public async Task<JsonResult> Chart(
        Guid seriesId)
    {
        var chartData = await _seriesService.GetChartData(seriesId);

        return Json(chartData);
    }


    [Authorize(Policy = AuthorizationPolicies.SeriesScorekeeper)]
    public async Task<ActionResult> Create(string clubInitials, string returnUrl = null)
    {
        var vm = await _seriesService.GetBlankVmForCreate(clubInitials);
        var errors = _adminTipService.GetSeriesCreateErrors(vm);
        if (errors != null && errors.Count > 0)
        {
            return View("CreateErrors", errors);
        }

        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = AuthorizationPolicies.SeriesScorekeeper)]
    public async Task<ActionResult> Create(
        string clubInitials,
        SeriesWithOptionsViewModel model,
        string returnUrl = null)
    {
        try
        {
            var clubId = await _clubService.GetClubId(clubInitials);
            model.ClubId = clubId;

            if (!ModelState.IsValid)
            {
                var blankVm = await _seriesService.GetBlankVmForCreate(clubInitials);
                model.SeasonOptions = blankVm.SeasonOptions;
                model.ScoringSystemOptions = blankVm.ScoringSystemOptions;
                model.SummarySeriesOptions = blankVm.SummarySeriesOptions;
                model.FleetOptions = blankVm.FleetOptions;
                model.HandicapSystemOptions = blankVm.HandicapSystemOptions;

                // Log model state errors for debugging
                var errors = ModelState.Values.SelectMany(v => v.Errors);
                foreach (var error in errors)
                {
                    System.Diagnostics.Debug.WriteLine($"ModelState Error: {error.ErrorMessage}");
                }

                return View(model);
            }

            // Clear parent series IDs for Summary Series since they can't have parents
            if (model.Type == Core.Model.SeriesType.Summary)
            {
                model.ParentSeriesIds = null;
            }

            model.UpdatedBy = await GetUserStringAsync();
            var newSeriesId = await _seriesService.SaveNew(model);

            if (model.Type == Core.Model.SeriesType.Summary)
            {
                return RedirectToAction("Edit", new { clubInitials, id = newSeriesId, returnUrl });
            }

            return _redirectHelper.SafeRedirect(Url, Request, returnUrl, "Index", "Admin");
        }
        catch (InvalidOperationException ex)
        {
            var blankVm = await _seriesService.GetBlankVmForCreate(clubInitials);
            model.SeasonOptions = blankVm.SeasonOptions;
            model.ScoringSystemOptions = blankVm.ScoringSystemOptions;
            model.SummarySeriesOptions = blankVm.SummarySeriesOptions;
            model.FleetOptions = blankVm.FleetOptions;
            model.HandicapSystemOptions = blankVm.HandicapSystemOptions;
            model.TemplateOptions = blankVm.TemplateOptions;

            // Clear parent series IDs for Summary Series since they can't have parents
            // probably redundant with above, but doesn't hurt.
            if (model.Type == Core.Model.SeriesType.Summary)
            {
                model.ParentSeriesIds = null;
            }

            ModelState.AddModelError(String.Empty, ex.Message);

            return View(model);
        }
        catch
        {
            var blankVm = await _seriesService.GetBlankVmForCreate(clubInitials);
            model.SeasonOptions = blankVm.SeasonOptions;
            model.ScoringSystemOptions = blankVm.ScoringSystemOptions;
            model.SummarySeriesOptions = blankVm.SummarySeriesOptions;
            model.FleetOptions = blankVm.FleetOptions;

            // Clear parent series IDs for Summary Series since they can't have parents
            if (model.Type == Core.Model.SeriesType.Summary)
            {
                model.ParentSeriesIds = null;
            }

            ModelState.AddModelError(String.Empty,
                "A problem occurred creating this series. Does a " +
                "series with this season and this name already exist?");

            return View(model);
        }
    }

    private async Task<string> GetUserStringAsync()
    {
        var user = await _userManager.GetUserAsync(User);
        return user.GetDisplayName();
    }

    [Authorize]
    [Authorize(Policy = AuthorizationPolicies.SeriesScorekeeper)]
    public async Task<ActionResult> Edit(
        string clubInitials,
        Guid id,
        string returnUrl = null)
    {
        ViewData["ReturnUrl"] = returnUrl;
        var clubId = await _clubService.GetClubId(clubInitials);
        var series = await _seriesService.GetSeriesAsync(id);
        if (series == null || series.ClubId != clubId)
        {
            return NotFound();
        }

        var seriesWithOptions = series.ToWithOptionsViewModel();
        ViewData["CantTryScoring"] = !await _whatIfService.CanTryAsync(series);

        var blankVm = await _seriesService.GetBlankVmForCreate(clubInitials);
        seriesWithOptions.SeasonOptions = blankVm.SeasonOptions;
        seriesWithOptions.ScoringSystemOptions = blankVm.ScoringSystemOptions;
        seriesWithOptions.SummarySeriesOptions = blankVm.SummarySeriesOptions;
        seriesWithOptions.FleetOptions = blankVm.FleetOptions;
        seriesWithOptions.HandicapSystemOptions = blankVm.HandicapSystemOptions;
        seriesWithOptions.TemplateOptions = (await _templateService.GetTemplatesForClubAsync(clubId)).ToList();
        if(seriesWithOptions.Type == Core.Model.SeriesType.Summary)
        {
            seriesWithOptions.SeriesOptions =
                (await _seriesService.GetChildSeriesSummariesAsync(
                    clubId,
                    seriesWithOptions.SeasonId,
                    seriesWithOptions.ScoringSystemId,
                    seriesWithOptions.Id)).ToList();
            ViewData["SummaryRollupWarning"] = await _seriesService.GetSummaryRollupErrorAsync(
                clubId,
                seriesWithOptions.SeasonId,
                seriesWithOptions.ScoringSystemId,
                seriesWithOptions.SummaryRollupMode);
            return View("EditSummarySeries", seriesWithOptions);
        }
        return View(seriesWithOptions);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = AuthorizationPolicies.SeriesScorekeeper)]
    public async Task<ActionResult> Edit(
        string clubInitials,
        SeriesWithOptionsViewModel model,
        string returnUrl = null)
    {
        try
        {
            ViewData["ReturnUrl"] = returnUrl;
            var clubId = await _clubService.GetClubId(clubInitials);
            model.ClubId = clubId;

            if (model.Type == Core.Model.SeriesType.Summary)
            {
                var rollupError = await _seriesService.GetSummaryRollupErrorAsync(
                    clubId, model.SeasonId, model.ScoringSystemId, model.SummaryRollupMode);
                if (rollupError != null)
                {
                    ModelState.AddModelError(nameof(model.SummaryRollupMode), rollupError);
                }
            }

            var heatsWarning = await HeatsAsRacesWarningAsync(model);
            if (!ModelState.IsValid || heatsWarning != null)
            {
                return await RedisplayEditAsync(clubInitials, clubId, model);
            }

            model.UpdatedBy = await GetUserStringAsync();

            // Clear parent series IDs for Summary Series since they can't have parents
            if (model.Type == Core.Model.SeriesType.Summary)
            {
                model.ParentSeriesIds = null;
            }

            await _seriesService.Update(model);

            return _redirectHelper.SafeRedirect(Url, Request, returnUrl, "Index", "Admin");
        }
        catch (InvalidOperationException ex)
        {
            ModelState.AddModelError(String.Empty, ex.Message);
            var clubId = await _clubService.GetClubId(clubInitials);
            return await RedisplayEditAsync(clubInitials, clubId, model);
        }
        catch
        {
            return View(model);
        }
    }

    // A scoring system without heats scores each heat as its own race: ask first. The warning
    // when the change needs confirming, else null.
    private async Task<string> HeatsAsRacesWarningAsync(SeriesWithOptionsViewModel model)
    {
        if (model.ConfirmHeatsAsRaces || model.Type == Core.Model.SeriesType.Summary)
        {
            return null;
        }
        var existing = await _seriesService.GetSeriesAsync(model.Id);
        var newSystemId = model.ScoringSystemId == Guid.Empty ? null : model.ScoringSystemId;
        if (existing == null || existing.ScoringSystemId == newSystemId)
        {
            return null;
        }
        var heatsWarning = await _raceSetPageService.GetSeriesHeatsAsRacesWarningAsync(existing, newSystemId);
        ViewData["HeatsAsRacesWarning"] = heatsWarning;
        return heatsWarning;
    }

    // The edit page again, with its options, for the scorekeeper to correct or confirm.
    private async Task<ActionResult> RedisplayEditAsync(string clubInitials, Guid clubId,
        SeriesWithOptionsViewModel model)
    {
        var blankVm = await _seriesService.GetBlankVmForCreate(clubInitials);
        model.SeasonOptions = blankVm.SeasonOptions;
        model.ScoringSystemOptions = blankVm.ScoringSystemOptions;
        model.SummarySeriesOptions = blankVm.SummarySeriesOptions;
        model.FleetOptions = blankVm.FleetOptions;
        model.HandicapSystemOptions = blankVm.HandicapSystemOptions;
        model.TemplateOptions = (await _templateService.GetTemplatesForClubAsync(clubId)).ToList();
        ViewData["CantTryScoring"] = !await _whatIfService.CanTryAsync(
            await _seriesService.GetSeriesAsync(model.Id));

        // Log model state errors for debugging (visible in browser dev tools if using this pattern)
        var errors = ModelState.Values.SelectMany(v => v.Errors);
        foreach (var error in errors)
        {
            System.Diagnostics.Debug.WriteLine($"ModelState Error: {error.ErrorMessage}");
        }

        if (model.Type == Core.Model.SeriesType.Summary)
        {
            model.SeriesOptions =
                (await _seriesService.GetChildSeriesSummariesAsync(
                    clubId,
                    model.SeasonId,
                    model.ScoringSystemId,
                    model.Id)).ToList();
            return View("EditSummarySeries", model);
        }

        return View(model);
    }

    [Authorize(Policy = AuthorizationPolicies.SeriesScorekeeper)]
    public async Task<ActionResult> Delete(string clubInitials, Guid id, string returnUrl = null)
    {
        var clubId = await _clubService.GetClubId(clubInitials);
        var series = await _seriesService.GetSeriesAsync(id);
        if (series == null || series.ClubId != clubId)
        {
            return NotFound();
        }
        ViewData["ReturnUrl"] = _redirectHelper.GetSafeReturnUrl(Url, Request, returnUrl);
        if (await _teamPageService.IsStageWithRacesAsync(clubId, id))
        {
            ModelState.AddModelError(String.Empty, TeamPageService.StageWithRaces);
            ViewData["CantDelete"] = true;
        }
        return View(series);
    }

    [HttpPost]
    [ActionName("Delete")]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = AuthorizationPolicies.SeriesScorekeeper)]
    public async Task<ActionResult> PostDelete(string clubInitials, Guid id, string returnUrl = null)
    {
        var clubId = await _clubService.GetClubId(clubInitials);
        if ((await _seriesService.GetSeriesAsync(id))?.ClubId != clubId)
        {
            return NotFound();
        }
        if (await _teamPageService.IsStageWithRacesAsync(clubId, id))
        {
            return await Delete(clubInitials, id, returnUrl);
        }
        try
        {
            await _seriesService.DeleteAsync(id);

            return _redirectHelper.SafeRedirect(Url, Request, returnUrl, "Index", "Admin");
        }
        catch
        {
            ModelState.AddModelError(String.Empty,
                "A problem occurred deleting this series.");
            ViewData["ReturnUrl"] = _redirectHelper.GetSafeReturnUrl(Url, Request, returnUrl);
            var series = await _seriesService.GetSeriesAsync(id);
            return View(series);
        }
    }

    [Authorize(Policy = AuthorizationPolicies.SeriesScorekeeper)]
    public async Task<ActionResult> CreateMultiple(string clubInitials, string returnUrl = null)
    {
        var clubId = await _clubService.GetClubId(clubInitials);

        var vm = await _seriesService.GetBlankVmForCreateMultiple(clubInitials);
        vm.ClubId = clubId;
        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = AuthorizationPolicies.SeriesScorekeeper)]
    public async Task<ActionResult> CreateMultiple(
        string clubInitials,
        MultipleSeriesWithOptionsViewModel model,
        string returnUrl = null)
    {
        var clubId = await _clubService.GetClubId(clubInitials);

        if (!ModelState.IsValid)
        {
            var blankVm = await _seriesService.GetBlankVmForCreateMultiple(clubInitials);
            model.SeasonOptions = blankVm.SeasonOptions;
            model.ScoringSystemOptions = blankVm.ScoringSystemOptions;
            model.SummarySeriesOptions = blankVm.SummarySeriesOptions;
            model.FleetOptions = blankVm.FleetOptions;

            // Log model state errors for debugging
            var errors = ModelState.Values.SelectMany(v => v.Errors);
            foreach (var error in errors)
            {
                System.Diagnostics.Debug.WriteLine($"ModelState Error: {error.ErrorMessage}");
            }

            return View(model);
        }

        try
        {
            await _seriesService.CreateMultipleAsync(clubInitials, clubId, model, await GetUserStringAsync());
            return _redirectHelper.SafeRedirect(Url, Request, returnUrl, "Index", "Admin");
        }
        catch (InvalidOperationException ex)
        {
            var blankVm = await _seriesService.GetBlankVmForCreateMultiple(clubInitials);
            model.SeasonOptions = blankVm.SeasonOptions;
            model.ScoringSystemOptions = blankVm.ScoringSystemOptions;
            model.SummarySeriesOptions = blankVm.SummarySeriesOptions;
            model.FleetOptions = blankVm.FleetOptions;

            ModelState.AddModelError(string.Empty, ex.Message);
            return View(model);
        }
        catch
        {
            var blankVm = await _seriesService.GetBlankVmForCreateMultiple(clubInitials);
            model.SeasonOptions = blankVm.SeasonOptions;
            model.ScoringSystemOptions = blankVm.ScoringSystemOptions;
            model.SummarySeriesOptions = blankVm.SummarySeriesOptions;
            model.FleetOptions = blankVm.FleetOptions;

            ModelState.AddModelError(string.Empty, "A problem occurred creating these series. Check" +
                " for duplicate names within the selected season or invalid date ranges.");
            return View(model);
        }
    }

    [HttpPost]
    [Authorize(Policy = AuthorizationPolicies.SeriesScorekeeper)]
    public async Task<IActionResult> ImportIcal(string clubInitials, Guid seasonId, IFormFile file, string url)
    {
        var clubId = await _clubService.GetClubId(clubInitials);

        try
        {
            var result = await _seriesService.ImportIcalAsync(clubInitials, seasonId, file, url);
            
            // Map the result to the anonymous object structure expected by the frontend
            var seriesList = result.Series.Select(s => new
            {
                Name = s.Name,
                StartDate = s.StartDate,
                EndDate = s.EndDate
            }).ToList();

            return Json(new { series = seriesList, warning = result.Warning });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(ex.Message);
        }
        catch (Exception ex)
        {
            return BadRequest($"An error occurred: {ex.Message}");
        }
    }

    [HttpPost]
    [Authorize(Policy = AuthorizationPolicies.SeriesScorekeeper)]
    public async Task<IActionResult> CheckSeriesNamesUnique(
        string clubInitials,
        Guid seasonId,
        [FromBody] List<string> names)
    {
        var clubId = await _clubService.GetClubId(clubInitials);

        var existingNames = await _seriesService.GetSeriesNamesAsync(clubId, seasonId);
        var existingNamesSet = new HashSet<string>(
            existingNames.Select(n => n.Trim()),
            StringComparer.OrdinalIgnoreCase);

        var conflictingNames = names
            .Where(n => !string.IsNullOrWhiteSpace(n) && existingNamesSet.Contains(n.Trim()))
            .Select(n => n.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        return Json(new { conflictingNames });
    }
}
