using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SailScores.Web.Framing;
using SailScores.Web.Authorization;
using SailScores.Web.Models.SailScores;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using SailScores.Identity.Entities;
using SailScores.Web.Services;
using SailScores.Web.Services.Interfaces;
using SailScores.Web.Mapping;
using IAuthorizationService = SailScores.Web.Services.Interfaces.IAuthorizationService;

namespace SailScores.Web.Controllers;

public class RaceController : Controller
{
    // A save can fail after the race is written, while updating series results.
    private const string SaveFailedMessage =
        "Something went wrong saving this race. It may have been partly saved, "
        + "so please check the race list before saving again.";

    private readonly Core.Services.IClubService _clubService;
    private readonly IRaceService _raceService;
    private readonly IAuthorizationService _authService;
    private readonly IAdminTipService _adminTipService;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly ISpeechService _speechService;
    private readonly IRedirectHelper _redirectHelper;
    private readonly ILogger<RaceController> _logger;
    private readonly IRaceSetPageService _raceSetPageService;
    private readonly ITeamPageService _teamPageService;

    public RaceController(
        Core.Services.IClubService clubService,
        IRaceService raceService,
        IAuthorizationService authService,
        IAdminTipService adminTipService,
        UserManager<ApplicationUser> userManager,
        ISpeechService speechService,
        IRedirectHelper redirectHelper,
        ILogger<RaceController> logger,
        IRaceSetPageService raceSetPageService,
        ITeamPageService teamPageService)
    {
        _clubService = clubService;
        _raceService = raceService;
        _authService = authService;
        _adminTipService = adminTipService;
        _userManager = userManager;
        _speechService = speechService;
        _redirectHelper = redirectHelper;
        _logger = logger;
        _raceSetPageService = raceSetPageService;
        _teamPageService = teamPageService;
    }

    [AllowFraming]
    public async Task<ActionResult> Index(
        string clubInitials,
        string seasonName,
        string month = null,
        string fleet = null,
        bool showScheduled = true,
        bool showAbandoned = true)
    {
        
        var capInitials = clubInitials.ToUpperInvariant();
        if (String.IsNullOrWhiteSpace(seasonName))
        {
            var currentSeason = await _raceService.GetCurrentSeasonAsync(capInitials);
            if (currentSeason != null)
            {
                return RedirectToRoute("Race", new
                {
                    clubInitials = capInitials,
                    seasonName = currentSeason.UrlName
                });
            }
        }
        var clubName = await _clubService.GetClubName(capInitials);
        var races = await _raceService.GetAllRaceSummariesAsync(
            capInitials,
            seasonName,
            month,
            fleet,
            showScheduled,
            showAbandoned);
        
        if (races == null)
        {
            return NotFound();
        }

        return View(new ClubItemViewModel<RaceSummaryListViewModel>
        {
            Item = races,
            ClubInitials = capInitials,
            ClubName = clubName,
            CanEdit = await _authService.CanUserEdit(User, capInitials)
        });
    }

    [AllowFraming]
    public async Task<ActionResult> Details(string clubInitials, Guid id, string returnUrl = null)
    {
        ViewData["ReturnUrl"] = GetSafeReturnUrl(returnUrl);
        var race = await _raceService.GetSingleRaceDetailsAsync(clubInitials, id);

        if (race == null)
        {
            return NotFound();
        }
        var canEdit = false;
        if (User != null && (User.Identity?.IsAuthenticated ?? false))
        {
            canEdit = await _authService.CanUserEdit(User, clubInitials);
        }

        return View(new ClubItemViewModel<RaceViewModel>
        {
            Item = race,
            ClubInitials = clubInitials,
            CanEdit = canEdit
        });
    }

    [Authorize(Policy = AuthorizationPolicies.RaceScorekeeper)]
    public async Task<ActionResult> Create(
        string clubInitials,
        Guid? regattaId,
        Guid? seriesId,
        Guid? previousRaceId = null,
        bool includeInactive = false,
        string returnUrl = null,
        DateTime? date = null)
    {
        ViewData["ReturnUrl"] = GetSafeReturnUrl(returnUrl);
        ViewData["IncludeInactive"] = includeInactive ? "true" : null;
        // New Race from a team racing stage's page: a race of its regatta, in that stage.
        Guid? stageSeriesId = null;
        if (!regattaId.HasValue && seriesId.HasValue && !previousRaceId.HasValue)
        {
            var teamRegattaId = await _teamPageService.GetTeamRegattaIdAsync(
                await _clubService.GetClubId(clubInitials), seriesId.Value);
            if (teamRegattaId.HasValue)
            {
                regattaId = teamRegattaId;
                stageSeriesId = seriesId;
            }
        }
        RaceWithOptionsViewModel race = null;
        if (previousRaceId.HasValue)
        {
            race = await _raceService.GetNextRaceWithOptions(
                clubInitials,
                previousRaceId.Value,
                includeInactive);
        }
        race ??= await _raceService.GetBlankRaceWithOptions(
            clubInitials,
            regattaId,
            seriesId,
            null,
            includeInactive);
        if (date.HasValue && race.Regatta != null && !race.PreviousRaceId.HasValue)
        {
            // Sent by the club race form's "add a regatta race instead" link, so keep its date.
            race.Date = date.Value.Date;
            race.NeedsLocalDate = false;
            if (race.Date != DateTime.Today)
            {
                race.Weather = default;
            }
        }
        var errors = _adminTipService.GetRaceCreateErrors(race);
        if (errors != null && errors.Count > 0)
        {
            return View("CreateErrors", errors);
        }
        _adminTipService.AddTips(ref race);
        await AddTeamRaceAsync(race, race.RegattaId ?? regattaId, null);
        if (stageSeriesId.HasValue && race.TeamRace?.Stages.Any(s => s.Id == stageSeriesId) == true)
        {
            race.TeamRace.StageSeriesId = stageSeriesId;
            // The form posts the regatta from here: the URL has only the series.
            race.RegattaId ??= regattaId;
        }
        return View(race);

    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = AuthorizationPolicies.RaceScorekeeper)]
    public async Task<ActionResult> Create(
        string clubInitials,
        RaceWithOptionsViewModel race,
        bool addAnother = false,
        bool includeInactive = false,
        string returnUrl = null)
    {
        returnUrl = GetSafeReturnUrl(returnUrl);
        ViewData["ReturnUrl"] = returnUrl;
        ViewData["IncludeInactive"] = includeInactive ? "true" : null;

        var clubId = await _clubService.GetClubId(clubInitials);
        race.ClubId = clubId;
        await AddTeamRaceAsync(race, race.RegattaId, null);
        ValidateTeamRace(race);
        if (!ModelState.IsValid)
        {
            race = await _raceService.FixupRaceWithOptions(clubInitials, race, includeInactive);

            return View(race);
        }
        race.UpdatedBy = await GetUserStringAsync();
        if (!await TrySaveAsync(race, clubInitials))
        {
            race = await _raceService.FixupRaceWithOptions(clubInitials, race, includeInactive);

            return View(race);
        }
        if (addAnother)
        {
            return RedirectToAction(nameof(Create), new
            {
                clubInitials,
                previousRaceId = race.Id,
                includeInactive = includeInactive ? true : (bool?)null,
                returnUrl
            });
        }
        if (!string.IsNullOrWhiteSpace(returnUrl))
        {
            return LocalRedirect(returnUrl);
        }
        return RedirectToAction("Index", "Admin");

    }

    private async Task<bool> TrySaveAsync(RaceWithOptionsViewModel race, string clubInitials)
    {
        try
        {
            await _raceService.SaveAsync(race);
            if (race.TeamRace != null)
            {
                await _teamPageService.SaveRaceSidesAsync(race.Id, race.PortTeamId, race.StarboardTeamId, race.Flight, race.UpdatedBy);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Failed to save race for club {ClubInitials}", clubInitials);
            ModelState.AddModelError(string.Empty, SaveFailedMessage);
            return false;
        }
        await AddScoreCodeWarningsAsync(race, clubInitials);
        return true;
    }

    // Shown once, on the page the save redirects to (see _SavedRaceCodeWarnings).
    private async Task AddScoreCodeWarningsAsync(RaceWithOptionsViewModel race, string clubInitials)
    {
        try
        {
            var warnings = await _raceService.GetScoreCodeWarningsAsync(race);
            if (warnings?.Count > 0)
            {
                RaceScoreCodeWarning.Save(TempData, warnings);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The race is saved; only the warning is lost.
            _logger.LogError(ex, "Failed to check score codes for club {ClubInitials}", clubInitials);
        }
    }

    // Null for anything that doesn't lead back to this site, such as another host or a
    // javascript: URL; otherwise a local URL. Views put this value in links, so it needs checking
    // as well as redirects.
    private string GetSafeReturnUrl(string returnUrl) =>
        _redirectHelper.GetSafeReturnUrl(Url, Request, returnUrl);

    private async Task<string> GetUserStringAsync()
    {
        var user = await _userManager.GetUserAsync(User);
        return user.GetDisplayName();
    }

    [Authorize(Policy = AuthorizationPolicies.RaceScorekeeper)]
    public async Task<ActionResult> Edit(
        string clubInitials,
        Guid id,
        bool includeInactive = false,
        string returnUrl = null)
    {
        ViewData["ReturnUrl"] = GetSafeReturnUrl(returnUrl);
        ViewData["ClubInitials"] = clubInitials;
        var club = await _clubService.GetMinimalClub(clubInitials);
        var race = await _raceService.GetSingleRaceDetailsAsync(clubInitials, id);
        if (race == null)
        {
            return NotFound();
        }
        if (race.ClubId != club.Id)
        {
            return Unauthorized();
        }

        var raceWithOptions = race.ToWithOptionsViewModel();

        await _raceService.AddOptionsToRace(raceWithOptions, includeInactive);
        raceWithOptions.UseAdvancedFeatures = club.UseAdvancedFeatures ?? false;
        raceWithOptions.EnableAlternativeSailNumbers = club.EnableAlternativeSailNumbers ?? false;
        await AddHeatAsync(raceWithOptions, clubInitials);
        await AddTeamRaceAsync(raceWithOptions, raceWithOptions.RegattaId, id);

        return View(raceWithOptions);
    }

    [Authorize(Policy = AuthorizationPolicies.RaceScorekeeper)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(
        string clubInitials,
        Guid id,
        RaceWithOptionsViewModel race,
        bool includeInactive = false,
        string returnUrl = null,
        bool next = false)
    {
        ViewData["ReturnUrl"] = GetSafeReturnUrl(returnUrl);
        ViewData["ClubInitials"] = clubInitials;

        // The policy only covers the club in the URL, so confirm the race belongs to it.
        var clubId = await _clubService.GetClubId(clubInitials);
        var existingRace = await _raceService.GetSingleRaceDetailsAsync(clubInitials, id);
        if (existingRace == null)
        {
            return NotFound();
        }
        if (existingRace.ClubId != clubId)
        {
            return Unauthorized();
        }
        race.Id = id;
        race.ClubId = clubId;
        // A heat stays in its RaceSet; the form never sets these.
        race.RaceSetId = existingRace.RaceSetId;
        race.StartName = existingRace.StartName;
        race.StartRank = existingRace.StartRank;
        // The form doesn't post the regatta; a team race's sides need it.
        await AddTeamRaceAsync(race, existingRace.Regatta?.Id, id);
        ValidateTeamRace(race);

        if (!ModelState.IsValid)
        {
            race = await _raceService.FixupRaceWithOptions(clubInitials, race, includeInactive);
            await AddHeatAsync(race, clubInitials);

            return View(race);
        }

        // ... and in its series, which the form may not offer (a regatta series, say). Only for
        // the save: a form shown again offers the series it did before. Selecting the regatta
        // series there would ask to remove it when the heat's date is outside its dates.
        var postedSeriesIds = race.SeriesIds;
        if (existingRace.RaceSetId.HasValue)
        {
            race.SeriesIds = (race.SeriesIds ?? new List<Guid>())
                .Union(existingRace.Series?.Select(s => s.Id) ?? Enumerable.Empty<Guid>())
                .ToList();
        }

        race.UpdatedBy = await GetUserStringAsync();
        if (!await TrySaveAsync(race, clubInitials))
        {
            race.SeriesIds = postedSeriesIds;
            race = await _raceService.FixupRaceWithOptions(clubInitials, race, includeInactive);
            await AddHeatAsync(race, clubInitials);

            return View(race);
        }

        // Save & Next: the regatta's next race to sail, once this one is saved.
        if (next && race.TeamRace != null)
        {
            var entry = await _teamPageService.GetRaceEntryAsync(clubId, race.TeamRace.RegattaId, id, null);
            if (entry?.RacesToSail.FirstOrDefault() is { } nextRace)
            {
                return RedirectToAction(nameof(Edit), new
                {
                    clubInitials,
                    id = nextRace.RaceId,
                    includeInactive = includeInactive ? true : (bool?)null,
                    returnUrl = GetSafeReturnUrl(returnUrl)
                });
            }
        }

        // A team race edited without a page to return to goes back to its regatta, not the
        // scorekeeping page.
        returnUrl = GetSafeReturnUrl(returnUrl);
        if (returnUrl == null && race.TeamRace != null)
        {
            returnUrl = await _teamPageService.GetRegattaPathAsync(clubInitials, race.TeamRace.RegattaId);
        }
        return _redirectHelper.SafeRedirect(Url, Request, returnUrl, nameof(AdminController.Index), "Admin");
    }

    [HttpGet]
    [Authorize(Policy = AuthorizationPolicies.RaceScorekeeper)]
    public async Task<ActionResult> Delete(
        string clubInitials,
        Guid id,
        string returnUrl = null,
        string successUrl = null)
    {
        ViewData["ReturnUrl"] = GetSafeReturnUrl(returnUrl);
        ViewData["SuccessUrl"] = GetSafeReturnUrl(successUrl);
        var clubId = await _clubService.GetClubId(clubInitials);
        var race = await _raceService.GetSingleRaceDetailsAsync(clubInitials, id);
        if (race == null)
        {
            return NotFound();
        }
        if (race.ClubId != clubId)
        {
            return Unauthorized();
        }
        return View(race);
    }

    [HttpPost]
    [ActionName("Delete")]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = AuthorizationPolicies.RaceScorekeeper)]
    public async Task<ActionResult> PostDelete(
        string clubInitials,
        Guid id,
        string returnUrl = null,
        string successUrl = null)
    {
        try
        {
            var race = await _raceService.GetSingleRaceDetailsAsync(clubInitials, id);
            if (race == null || race.ClubId != await _clubService.GetClubId(clubInitials))
            {
                return Unauthorized();
            }
            await _raceService.Delete(id, await GetUserStringAsync());

            // returnUrl often points at a page for this specific race (Details/Edit),
            // which no longer exists once it's deleted. Prefer successUrl (the page the
            // race's page was itself reached from), and skip any candidate that would
            // send the browser back to the now-deleted race.
            var target = new[] { successUrl, returnUrl }
                .Select(GetSafeReturnUrl)
                .FirstOrDefault(candidate => candidate != null && !PointsAtRace(candidate, id));
            if (target != null)
            {
                return LocalRedirect(target);
            }

            return RedirectToAction(nameof(Index), new { clubInitials });
        }
        catch
        {
            ViewData["ReturnUrl"] = GetSafeReturnUrl(returnUrl);
            return View();
        }
    }

    private static bool PointsAtRace(string url, Guid id)
    {
        var path = url.Split('?', '#')[0].TrimEnd('/');
        return path.EndsWith("/" + id, StringComparison.OrdinalIgnoreCase)
            && path.Contains("/Race/", StringComparison.OrdinalIgnoreCase);
    }

    [HttpGet]
    [ActionName("SpeechInfo")]
    [Authorize(Policy = AuthorizationPolicies.RaceScorekeeper)]
    public async Task<SpeechInfo> GetSpeechInfo()
    {
        var user = await _userManager.GetUserAsync(User);
        return new SpeechInfo
        {
            Token = await _speechService.GetToken(),
            Region = _speechService.GetRegion(),
            UserLanguage = user.SpeechRecognitionLanguage ?? "en-US"
        };
    }

    // The race form's quick-add buttons mark this race's boats (#517). No race gives no boats.
    [HttpGet]
    [Authorize(Policy = AuthorizationPolicies.RaceScorekeeper)]
    public async Task<SameDayRaceViewModel> SameDayRace(
        string clubInitials,
        Guid fleetId,
        DateTime date,
        Guid? regattaId = null,
        Guid? raceId = null,
        int? order = null)
    {
        return await _raceService.GetSameDayRaceAsync(clubInitials, fleetId, date, regattaId, raceId, order)
            ?? new SameDayRaceViewModel();
    }

    // A race in a team racing regatta: the regatta's teams, the race's sides and its flight.
    private async Task AddTeamRaceAsync(RaceWithOptionsViewModel race, Guid? regattaId, Guid? raceId)
    {
        race.TeamRace = await _teamPageService.GetRaceEntryAsync(race.ClubId, regattaId, raceId, race.PreviousRaceId);
    }

    // With two teams or more to choose from, a team race needs a team on each side. Without
    // them, it's saved with no sides and its scoring flags it.
    private void ValidateTeamRace(RaceWithOptionsViewModel race)
    {
        ValidateStage(race);
        var teams = race.TeamRace?.Teams;
        if (teams == null || teams.Count < 2)
        {
            race.PortTeamId = null;
            race.StarboardTeamId = null;
            return;
        }
        if (!race.PortTeamId.HasValue || !race.StarboardTeamId.HasValue)
        {
            ModelState.AddModelError(nameof(race.PortTeamId), "Choose the port and starboard teams.");
        }
        else if (race.PortTeamId == race.StarboardTeamId)
        {
            ModelState.AddModelError(nameof(race.PortTeamId), "The port and starboard teams must be different.");
        }
        else if (!teams.Any(t => t.Id == race.PortTeamId) || !teams.Any(t => t.Id == race.StarboardTeamId))
        {
            ModelState.AddModelError(nameof(race.PortTeamId), "Choose two of the regatta's teams.");
        }
    }

    // A new race in a team racing regatta goes in a stage (series) of the regatta: the one chosen
    // when there are several. An edited race's series are on the form's Series list instead
    // (the edit form doesn't post the regatta).
    private void ValidateStage(RaceWithOptionsViewModel race)
    {
        var stages = race.TeamRace?.Stages ?? [];
        if (!race.RegattaId.HasValue || stages.Count == 0)
        {
            race.StageSeriesId = null;
            return;
        }
        if (stages.Count == 1)
        {
            race.StageSeriesId = stages[0].Id;
        }
        else if (!stages.Any(s => s.Id == race.StageSeriesId))
        {
            ModelState.AddModelError(nameof(race.StageSeriesId), "Choose the stage for the race.");
        }
    }

    // A heat's form shows its RaceSet, the heats around it and the boats moving up.
    private async Task AddHeatAsync(RaceWithOptionsViewModel race, string clubInitials)
    {
        if (race.RaceSetId.HasValue)
        {
            race.Heat = await _raceSetPageService.GetHeatEntryAsync(clubInitials, race.RaceSetId.Value, race.Id);
        }
    }

}
