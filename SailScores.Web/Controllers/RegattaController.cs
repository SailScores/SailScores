using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using QRCoder;
using SailScores.Core.Model;
using SailScores.Web.Framing;
using SailScores.Web.Authorization;
using SailScores.Web.Models.SailScores;
using SailScores.Web.Services;
using SailScores.Web.Services.Interfaces;
using SailScores.Web.Mapping;
using IAuthorizationService = SailScores.Web.Services.Interfaces.IAuthorizationService;
using ICompetitorFieldService = SailScores.Core.Services.Interfaces.ICompetitorFieldService;
using IForwarderService = SailScores.Core.Services.IForwarderService;

namespace SailScores.Web.Controllers;

public class RegattaController : Controller
{
    public const string StartDateRequired = "Start date is required.";
    public const string EndDateRequired = "End date is required.";

    private readonly IRegattaService _regattaService;
    private readonly Core.Services.IClubService _clubService;
    private readonly IAuthorizationService _authService;
    private readonly IForwarderService _forwarderService;
    private readonly ICustomViewService _customViewService;
    private readonly ICompetitorFieldService _competitorFieldService;
    private readonly IRegattaShareService _shareService;
    private readonly IRaceSetPageService _raceSetPageService;
    private readonly ITeamPageService _teamPageService;
    private readonly AppSettingsService _settingsService;

    public RegattaController(
        IRegattaService regattaService,
        Core.Services.IClubService clubService,
        Core.Services.IForwarderService forwarderService,
        IAuthorizationService authService,
        ICustomViewService customViewService,
        ICompetitorFieldService competitorFieldService,
        IRegattaShareService shareService,
        IRaceSetPageService raceSetPageService,
        ITeamPageService teamPageService,
        AppSettingsService settingsService)
    {
        _regattaService = regattaService;
        _clubService = clubService;
        _forwarderService = forwarderService;
        _authService = authService;
        _customViewService = customViewService;
        _competitorFieldService = competitorFieldService;
        _shareService = shareService;
        _raceSetPageService = raceSetPageService;
        _teamPageService = teamPageService;
        _settingsService = settingsService;
    }

    [ResponseCache(Duration = 900, VaryByQueryKeys = new[] { EmbedMode.QueryKey })]
    [AllowFraming]
    public async Task<ActionResult> Index(string clubInitials)
    {
        ViewData["ClubInitials"] = clubInitials;

        var regattas = await _regattaService.GetAllRegattaSummaryAsync(clubInitials);
        var clubName = await _clubService.GetClubName(clubInitials);

        return View(new ClubCollectionViewModel<RegattaSummaryViewModel>
        {
            List = regattas,
            ClubInitials = clubInitials,
            ClubName = clubName,
            CanEdit = await _authService.CanUserEdit(User, clubInitials)
        });
    }

    [AllowFraming]
    public async Task<ActionResult> Details(
        string clubInitials,
        string season,
        string regattaName)
    {
        ViewData["ClubInitials"] = clubInitials;

        var regatta = await _regattaService.GetRegattaAsync(clubInitials, season, regattaName);
        if (regatta == null)
        {
            var forward = await _forwarderService.GetRegattaForwarding(clubInitials, season, regattaName);
            if (forward != null)
            {
                return Redirect($"/{Uri.EscapeDataString(forward.NewClubInitials)}/Regatta/" +
                    $"{forward.NewSeasonUrlName}/{forward.NewRegattaUrlName}");
            }
            var missingClub = await _clubService.GetMinimalClub(clubInitials);
            ViewData["DefaultDateFormat"] = missingClub.DefaultDateFormat;
            return NotFound();
        }

        var club = await _clubService.GetMinimalClub(clubInitials);
        var canEdit = false;
        var isClubAdmin = false;
        if (User != null && (User.Identity?.IsAuthenticated ?? false))
        {
            canEdit = await _authService.CanUserEdit(User, clubInitials);
            isClubAdmin = canEdit
                && (await _authService.IsUserClubAdministrator(User, regatta.ClubId)
                    || await _authService.IsUserFullAdmin(User));
        }

        await PopulateCompetitorCustomFieldValuesAsync(regatta);
        SetLinkPreview(_shareService.GetLinkPreview(regatta, club), clubInitials);

        // Fleets whose races are heats (HMS): the scorer's buttons and the fleet board link.
        var fleetHeats = await _raceSetPageService.GetRegattaFleetHeatsAsync(clubInitials, regatta);
        ViewData["FleetHeats"] = fleetHeats;
        // New Race makes one start, one results column; heats start from each fleet's buttons.
        ViewData["OffersNewRace"] = canEdit
            && await _raceSetPageService.TakesSingleStartRacesAsync(regatta, fleetHeats);
        // Team racing: the scorer sets up the teams before entering races.
        ViewData["IsTeamRacing"] = canEdit && await _teamPageService.IsTeamRacingAsync(regatta);
        // Team racing: New Race offers the next scheduled race first.
        ViewData["NextTeamRace"] = canEdit ? await _teamPageService.GetNextRaceToSailAsync(regatta) : null;
        // Team racing: the Competitors tab lists each team's boats.
        ViewData["Teams"] = await _teamPageService.GetRegattaTeamsAsync(regatta);
        // The flag button's QR code dialog shows the address it opens.
        ViewData["PublicUrl"] = canEdit ? PublicUrl(clubInitials, regatta) : null;

        var regattaVm = regatta.ToViewModel();

        // Load the regatta's default view template for displaying custom fields
        var template = await _customViewService.GetRegattaResultsViewTemplateAsync(regatta.ClubId);
        regattaVm.RegattaResultsTemplate = template;

        return View(new ClubItemViewModel<RegattaViewModel>
        {
            Item = regattaVm,
            ClubInitials = clubInitials,
            ClubName = club?.Name,
            CanEdit = canEdit,
            IsClubAdmin = isClubAdmin
        });
    }

    private void SetLinkPreview(RegattaLinkPreview preview, string clubInitials)
    {
        ViewData["ogTitle"] = preview.Title;
        ViewData["ogDescription"] = preview.Description;
        ViewData["MetaDescription"] = preview.MetaDescription;
        if (preview.ImageVersion != null)
        {
            ViewData["ogImagePath"] = SeriesShareImagePaths.GetPath(
                clubInitials,
                preview.ImageSeasonUrlName,
                preview.ImageSeriesUrlName,
                preview.ImageVersion,
                SeriesShareImageVariant.Wide);
            ViewData["ogImageWidth"] = SeriesShareImagePaths.WideWidth;
            ViewData["ogImageHeight"] = SeriesShareImagePaths.WideHeight;
            ViewData["ogImageAlt"] = preview.ImageAlt;
        }
    }

    private async Task PopulateCompetitorCustomFieldValuesAsync(Regatta regatta)
    {
        if (regatta?.Fleets == null)
        {
            return;
        }

        foreach (var fleet in regatta.Fleets)
        {
            if (fleet?.Competitors == null)
            {
                continue;
            }

            foreach (var competitor in fleet.Competitors)
            {
                if (competitor == null)
                {
                    continue;
                }

                competitor.CustomFieldValues = await _competitorFieldService
                    .GetValuesForCompetitorAsync(competitor.Id)
                    ?? new List<CompetitorFieldValue>();
            }
        }
    }

    [Authorize]
    [Authorize(Policy = AuthorizationPolicies.SeriesScorekeeper)]
    public async Task<ActionResult> Create(string clubInitials)
    {
        var clubId = await _clubService.GetClubId(clubInitials);

        var vm = await _regattaService.GetBlankRegattaWithOptions(clubId);

        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = AuthorizationPolicies.SeriesScorekeeper)]
    public async Task<ActionResult> Create(
        string clubInitials,
        RegattaWithOptionsViewModel model)
    {
        var clubId = await _clubService.GetClubId(clubInitials);
        try
        {
            model.ClubId = clubId;
            // A new regatta needs its dates: the start date picks its season.
            if (!model.StartDate.HasValue)
            {
                ModelState.AddModelError(nameof(model.StartDate), StartDateRequired);
            }
            if (!model.EndDate.HasValue)
            {
                ModelState.AddModelError(nameof(model.EndDate), EndDateRequired);
            }
            if (!ModelState.IsValid)
            {
                var blank = await _regattaService.GetBlankRegattaWithOptions(clubId);

                model.SeasonOptions = blank.SeasonOptions;
                model.ScoringSystemOptions = blank.ScoringSystemOptions;

                return View(model);
            }

            var regattaId = await _regattaService.SaveNewAsync(model);
            var savedRegatta = await _regattaService.GetRegattaAsync(regattaId);
            return Redirect(GetRegattaUrlPath(clubInitials, savedRegatta));
        }
        catch
        {

            var blank = await _regattaService.GetBlankRegattaWithOptions(clubId);

            model.SeasonOptions = blank.SeasonOptions;
            model.ScoringSystemOptions = blank.ScoringSystemOptions;

            ModelState.AddModelError(String.Empty,
                "A problem occurred creating this regatta. Does a " +
                "season exist for these dates or does a regatta " +
                "already exist with this name for this season?");

            return View(model);
        }
    }

    private string GetRegattaUrlPath(string clubInitials, Regatta regatta)
    {
        return $"/{Uri.EscapeDataString(clubInitials)}/Regatta/{regatta.Season.UrlName}/{regatta.UrlName}";
    }

    // The regatta page on the site's preferred host, so a code made on stage still opens the
    // public site.
    private string PublicUrl(string clubInitials, Regatta regatta) =>
        _settingsService.GetPreferredBaseUri(Request)
        + GetRegattaUrlPath(clubInitials.ToUpperInvariant(), regatta);

    // Null for a regatta of another club, so the codes are only ever for this club's pages.
    private async Task<Regatta> GetClubRegattaAsync(string clubInitials, Guid id)
    {
        var regatta = await _regattaService.GetRegattaAsync(id);
        return regatta != null && regatta.ClubId == await _clubService.GetClubId(clubInitials)
            ? regatta
            : null;
    }

    private static string QrCodeSvg(string url)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(url, QRCodeGenerator.ECCLevel.M);
        // A viewBox, so the page sizes it: the dialog small, the printed card large.
        return new SvgQRCode(data).GetGraphic(10, "#000000", "#ffffff", true,
            SvgQRCode.SizingMode.ViewBoxAttribute);
    }

    // The QR code for the regatta page, in the flag button's dialog. Race scorekeepers too: they
    // see the button, and they're the ones at the event.
    [Authorize(Policy = AuthorizationPolicies.RaceScorekeeper)]
    public async Task<ActionResult> QrCode(string clubInitials, Guid id)
    {
        var regatta = await GetClubRegattaAsync(clubInitials, id);
        if (regatta == null)
        {
            return NotFound();
        }
        return Content(QrCodeSvg(PublicUrl(clubInitials, regatta)), "image/svg+xml");
    }

    // A page to print and post at the event: the regatta's name and its QR code.
    [Authorize(Policy = AuthorizationPolicies.RaceScorekeeper)]
    public async Task<ActionResult> QrCard(string clubInitials, Guid id)
    {
        var regatta = await GetClubRegattaAsync(clubInitials, id);
        if (regatta == null)
        {
            return NotFound();
        }
        var url = PublicUrl(clubInitials, regatta);
        return View(new RegattaQrCardViewModel
        {
            RegattaName = regatta.Name,
            StartDate = regatta.StartDate,
            EndDate = regatta.EndDate,
            Url = url,
            QrCodeSvg = QrCodeSvg(url)
        });
    }

    [Authorize(Policy = AuthorizationPolicies.SeriesScorekeeper)]
    public async Task<ActionResult> Edit(
        string clubInitials,
        Guid id,
        String returnUrl = null
        )
    {
        var clubId = await _clubService.GetClubId(clubInitials);
        ViewData["ReturnUrl"] = returnUrl;
        var regatta = await _regattaService.GetRegattaAsync(id);
        if (regatta == null || regatta.ClubId != clubId)
        {
            return NotFound();
        }

        var blankVm = await _regattaService.GetBlankRegattaWithOptions(clubId);
        var vm = regatta.ToWithOptionsViewModel();
        vm.SeasonOptions = blankVm.SeasonOptions;
        vm.ScoringSystemOptions = blankVm.ScoringSystemOptions;
        vm.FleetOptions = regatta.Fleets;
        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = AuthorizationPolicies.SeriesScorekeeper)]
    public async Task<ActionResult> Edit(
        string clubInitials,
        RegattaWithOptionsViewModel model)
    {
        var clubId = await _clubService.GetClubId(clubInitials);
        try
        {
            var regatta = await _regattaService.GetRegattaAsync(model.Id);
            if (regatta.ClubId != clubId)
            {
                return Unauthorized();
            }

            model.ClubId = clubId;

            // A scoring system without heats scores each heat as its own race: ask first.
            string heatsWarning = null;
            if (!model.ConfirmHeatsAsRaces && model.ScoringSystemId != regatta.ScoringSystemId)
            {
                heatsWarning = await _raceSetPageService.GetRegattaHeatsAsRacesWarningAsync(
                    regatta, model.ScoringSystemId, model.SeasonId);
                ViewData["HeatsAsRacesWarning"] = heatsWarning;
            }

            if (!ModelState.IsValid || heatsWarning != null)
            {
                var blankVm = await _regattaService.GetBlankRegattaWithOptions(clubId);
                model.SeasonOptions = blankVm.SeasonOptions;
                model.ScoringSystemOptions = blankVm.ScoringSystemOptions;
                model.FleetOptions = regatta.Fleets;
                return View(model);
            }

            var regattaId = await _regattaService.UpdateAsync(model);
            var savedRegatta = await _regattaService.GetRegattaAsync(regattaId);

            return Redirect(GetRegattaUrlPath(clubInitials, savedRegatta));
        }
        catch
        {
            return View(model);
        }
    }

    [Authorize(Policy = AuthorizationPolicies.ClubAdmin)]
    public async Task<ActionResult> Delete(string clubInitials, Guid id)
    {
        var clubId = await _clubService.GetClubId(clubInitials);
        var regatta = await _regattaService.GetRegattaAsync(id);
        if (regatta?.ClubId != clubId)
        {
            return Unauthorized();
        }

        return View(regatta);
    }

    [HttpPost]
    [ActionName("Delete")]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = AuthorizationPolicies.ClubAdmin)]
    public async Task<ActionResult> PostDelete(string clubInitials, Guid id)
    {
        var clubId = await _clubService.GetClubId(clubInitials);
        var regatta = await _regattaService.GetRegattaAsync(id);
        if (regatta?.ClubId != clubId)
        {
            return Unauthorized();
        }
        try
        {
            await _regattaService.DeleteAsync(id);

            return RedirectToAction("Index", "Admin");
        }
        catch
        {
            ModelState.AddModelError(String.Empty,"A problem occurred while deleting.");
            return View(regatta);
        }
    }

    public async Task<ActionResult> ExportAllSeriesHtml(
        string clubInitials,
        string season,
        string regattaName)
    {
        var regatta = await _regattaService.GetRegattaAsync(clubInitials, season, regattaName);
        if (regatta == null)
        {
            return NotFound();
        }
        var club = await _clubService.GetMinimalClub(clubInitials);
        ViewData["DefaultDateFormat"] = club.DefaultDateFormat;

        var filename = System.Web.HttpUtility.UrlEncode($"{regatta.Name}.html", System.Text.Encoding.UTF8);
        filename = filename.Replace("+", " ");
        var disposition = $"attachment; filename=\"{filename}\"; filename*=UTF-8''{filename}";
        Response.Headers["content-disposition"] = disposition;

        // Team racing: the stages' team results, as the regatta page shows them, not the boats'
        // series tables.
        if (regatta.Series?.Any(s => s.FlatResults?.Teams != null) == true)
        {
            return View("ExportTeamRegattaHtml", regatta);
        }

        return View(regatta);
    }
}
