
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using SailScores.Core.Scoring;
using SailScores.Identity.Entities;
using SailScores.Web.Authorization;
using SailScores.Web.Models.SailScores;
using SailScores.Web.Services;
using SailScores.Web.Services.Interfaces;
using IAuthorizationService = SailScores.Web.Services.Interfaces.IAuthorizationService;
using ISeriesService = SailScores.Web.Services.Interfaces.ISeriesService;

namespace SailScores.Web.Controllers;

[Authorize]
public class WhatIfController : Controller
{

    private readonly ISeriesService _seriesService;
    private readonly IWhatIfService _whatIfService;
    private readonly Core.Services.IClubService _clubService;
    private readonly IAuthorizationService _authService;
    private readonly IMapper _mapper;

    public WhatIfController(
        ISeriesService seriesService,
        Core.Services.IClubService clubService,
        IAuthorizationService authService,
        IWhatIfService whatIfService,
        UserManager<ApplicationUser> userManager,
        IMapper mapper)
    {
        _seriesService = seriesService;
        _whatIfService = whatIfService;
        _clubService = clubService;
        _authService = authService;
        _mapper = mapper;
    }

    [Authorize(Policy = AuthorizationPolicies.SeriesScorekeeper)]
    public async Task<ActionResult> Options(
        string clubInitials,
        Guid seriesId,
        string returnUrl = null)
    {
        ViewData["ReturnUrl"] = returnUrl;
        var clubId = await _clubService.GetClubId(clubInitials);

        var series = await _seriesService.GetSeriesAsync(seriesId);
        var club = await _clubService.GetMinimalClub(clubId);
        ViewData["DefaultDateFormat"] = club.DefaultDateFormat;
        if (!await _whatIfService.CanTryAsync(series))
        {
            ViewData["CantTry"] = true;
            TempData["WhatIfError"] = WhatIfNotAllowedException.DefaultMessage;
        }

        var vm = new WhatIfViewModel
        {
            ScoringSystemOptions = await _whatIfService.GetScoringSystemOptions(clubId),
            Series = series,
            SeriesId = seriesId,
            Discards = series.FlatResults.NumberOfDiscards,
            SelectedScoringSystemId = series.ScoringSystemId,
        };

        return View(vm);

    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = AuthorizationPolicies.SeriesScorekeeper)]
    public async Task<ActionResult> Show(
        string clubInitials,
        WhatIfViewModel options,
        string returnUrl = null)
    {
        ViewData["ReturnUrl"] = returnUrl;
        WhatIfResultsViewModel vm;
        try
        {
            vm = await _whatIfService.GetResults(options);
        }
        catch (UnsupportedScoringCalculatorException)
        {
            TempData["WhatIfError"] = "That scoring system can't be used here: its calculator "
                + "isn't supported by this version of SailScores.";
            return RedirectToAction(nameof(Options), new
            {
                seriesId = options.SeriesId ?? options.Series?.Id ?? Guid.Empty,
                returnUrl
            });
        }
        catch (WhatIfNotAllowedException e)
        {
            TempData["WhatIfError"] = e.Message;
            return RedirectToAction(nameof(Options), new
            {
                seriesId = options.SeriesId ?? options.Series?.Id ?? Guid.Empty,
                returnUrl
            });
        }
        if (vm.Series != null)
        {
            var club = await _clubService.GetMinimalClub(vm.Series.ClubId);
            ViewData["DefaultDateFormat"] = club.DefaultDateFormat;
        }
        return View("Results", vm);
    }
}
