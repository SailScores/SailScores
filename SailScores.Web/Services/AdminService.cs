using System.IO;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Hosting;
using Newtonsoft.Json.Linq;
using SailScores.Core.Model;
using SailScores.Database.Migrations;
using SailScores.Web.Models.SailScores;
using SailScores.Web.Resources;
using SailScores.Web.Services.Interfaces;
using SailScores.Core.Utility;

namespace SailScores.Web.Services;

public class AdminService : IAdminService
{
    private readonly CoreServices.IClubService _coreClubService;
    private readonly CoreServices.IScoringService _coreScoringService;
    private readonly CoreServices.IRaceService _coreRaceService;
    private readonly CoreServices.IBoatClassService _coreBoatClassService;
    private readonly CoreServices.IFleetService _coreFleetService;
    private readonly CoreServices.ISeasonService _coreSeasonService;
    private readonly CoreServices.ISeriesService _coreSeriesService;
    private readonly CoreServices.IHandicapService _coreHandicapService;
    private readonly CoreServices.Interfaces.ISeriesResultsTemplateService _coreTemplateService;
    private readonly IWeatherService _weatherService;
    private readonly IPermissionService _permissionService;
    private readonly ILocalizerService _localizerService;
    private readonly IClubService _webClubService;
    private readonly IMapper _mapper;
    private readonly IHostEnvironment _env;

    public AdminService(
        CoreServices.IClubService coreClubService,
        CoreServices.IScoringService scoringService,
        CoreServices.IRaceService raceService,
        CoreServices.IBoatClassService boatClassService,
        CoreServices.IFleetService fleetService,
        CoreServices.ISeasonService seasonService,
        CoreServices.ISeriesService seriesService,
        CoreServices.IHandicapService handicapService,
        CoreServices.Interfaces.ISeriesResultsTemplateService templateService,
        IWeatherService weatherService,
        IPermissionService permissionService,
        ILocalizerService localizerService,
        IClubService clubService,
        IMapper mapper,
        IHostEnvironment env)
    {
        _coreClubService = coreClubService;
        _coreScoringService = scoringService;
        _coreRaceService = raceService;
        _coreBoatClassService = boatClassService;
        _coreFleetService = fleetService;
        _coreSeasonService = seasonService;
        _coreSeriesService = seriesService;
        _coreHandicapService = handicapService;
        _coreTemplateService = templateService;
        _weatherService = weatherService;
        _permissionService = permissionService;
        _localizerService = localizerService;
        _webClubService = clubService;
        _mapper = mapper;
        _env = env;
    }

    public async Task<AdminViewModel> GetClubForEdit(string clubInitials)
    {
        var club = await _coreClubService.GetClubForAdmin(clubInitials);

        // Ensure default templates exist for this club (one-time seed)
        if (club.DefaultSeriesResultsTemplateId == null || club.DefaultRegattaSeriesResultsTemplateId == null)
        {
            await _coreTemplateService.SeedDefaultTemplatesAsync(club.Id);
            // Reload club to get the updated default template IDs
            club = await _coreClubService.GetClubForAdmin(clubInitials);
        }

        var vm = _mapper.Map<AdminViewModel>(club);
        vm.ScoringSystemOptions = await _coreScoringService.GetScoringSystemsAsync(club.Id, false);
        vm.SpeedUnitOptions = _weatherService.GetSpeedUnitOptions();
        vm.TemperatureUnitOptions = _weatherService.GetTemperatureUnitOptions();
        vm.LocaleOptions = GetLocaleLongNames();
        vm.Locale = _localizerService.GetLocaleLongName(club.Locale);
        vm.HandicapSystemOptions = await _coreHandicapService.GetHandicapSystemsAsync(club.Id);
        await PopulateSettingsLists(vm);
        // Loaded even while handicap scoring is off: the page shows the list as soon as
        // the Enable Handicap Scoring box is ticked.
        vm.HandicapSystems = await GetHandicapSystemSummaries(club.Id);
        return vm;
    }

    private async Task<IList<HandicapSystemSummary>> GetHandicapSystemSummaries(Guid clubId)
    {
        var handicapSystems = await _coreHandicapService.GetHandicapSystemsAsync(clubId);
        var baseSystems = await _coreHandicapService.GetBaseHandicapSystemsAsync();
        var baseById = baseSystems.ToDictionary(s => s.Id, s => s.Name);
        return handicapSystems
            .Select(hs => new HandicapSystemSummary
            {
                Id = hs.Id,
                Name = hs.Name,
                SystemType = hs.SystemType,
                Description = hs.Description,
                ParentSystemId = hs.ParentSystemId,
                ParentSystemName = hs.ParentSystemId.HasValue
                    && baseById.TryGetValue(hs.ParentSystemId.Value, out var parentName)
                    ? parentName
                    : null
            })
            .ToList();
    }

    // Classes, seasons, scoring systems and scorekeepers are managed on Club Settings.
    private async Task PopulateSettingsLists(AdminViewModel vm)
    {
        foreach (var boatClass in vm.BoatClasses ?? new List<BoatClassDeleteViewModel>())
        {
            var deletableInfo = await _coreBoatClassService.GetDeletableInfo(boatClass.Id);
            boatClass.IsDeletable = deletableInfo.IsDeletable;
            boatClass.PreventDeleteReason = deletableInfo.IsDeletable ? string.Empty : "Fleet has races assigned.";
        }

        var seasonDeleteInfo = await _coreSeasonService.GetDeletableInfo(vm.Id);
        foreach (var season in vm.Seasons)
        {
            var delInfo = seasonDeleteInfo.FirstOrDefault(fdi => fdi.Id == season.Id);
            season.IsDeletable = delInfo.IsDeletable;
            season.PreventDeleteReason = delInfo.IsDeletable ? string.Empty : "Season has series assigned.";
        }

        var scoringSysDeleteInfo = await _coreScoringService.GetDeletableInfo(vm.Id);
        foreach (var scoringSystem in vm.ScoringSystems)
        {
            var delInfo = scoringSysDeleteInfo.FirstOrDefault(fdi => fdi.Id == scoringSystem.Id);
            scoringSystem.IsDeletable = delInfo.IsDeletable;
            scoringSystem.PreventDeleteReason = delInfo.IsDeletable ? string.Empty : "Scoring System is in use.";
        }

        vm.Users = await _permissionService.GetUsersAsync(vm.Id);
    }

    private IList<string> GetLocaleLongNames()
    {
        var locales = LocalizerService.GetSupportedLocalisations(_env.IsDevelopment());
        return locales.Values.ToList(); ;
    }

    public async Task<AdminViewModel> GetClub(string clubInitials)
    {
        var club = await _coreClubService.GetClubForAdmin(clubInitials);

        // Populate fleet information for series that don't have a direct fleet assignment
        // by loading only the most recent race's fleet (efficient for clubs with many races)
        if (club.Series != null && club.Series.Count > 0)
        {
            await _coreSeriesService.PopulateSeriesFleets(club.Series, club.Id);
        }

        var vm = _mapper.Map<AdminViewModel>(club);

        var fleetDeleteInfo = await _coreFleetService.GetDeletableInfo(club.Id);
        var fleetRegattaInfo = await _coreFleetService.GetClubRegattaFleets(club.Id);
        foreach (var fleet in vm.Fleets)
        {
            var delInfo = fleetDeleteInfo.FirstOrDefault(fdi => fdi.Id == fleet.Id);
            fleet.IsDeletable = delInfo.IsDeletable;
            fleet.PreventDeleteReason = delInfo.Reason;
            fleet.IsRegattaFleet = fleetRegattaInfo.Any(f => f.Key == fleet.Id);
        }

        vm.ScoringSystemOptions = await _coreScoringService.GetScoringSystemsAsync(club.Id, false);

        vm.HasCompetitors = vm.BoatClasses.Count != 0 &&
                            (await _coreClubService.HasCompetitorsAsync(club.Id));
        vm.HasRaces = vm.BoatClasses.Count != 0 &&
                      (await _coreRaceService.HasRacesAsync(club.Id));

        return vm;
    }

    public async Task UpdateClub(Club clubObject)
    {
        // Map the posted long name to a proper culture code
        var shortLocale = _localizerService.GetLocaleShortName(clubObject.Locale);
        clubObject.Locale = shortLocale;
        if (!ClubDateFormatUtility.TryNormalize(clubObject.DefaultDateFormat, out var normalizedFormat, out var error))
        {
            throw new InvalidOperationException(error);
        }

        clubObject.DefaultDateFormat = normalizedFormat;

        await _localizerService.UpdateCulture(clubObject.Initials, shortLocale);
        await _coreClubService.UpdateClub(clubObject);
        // invalidate the minimal club cache:
        _webClubService.InvalidateClubCache(clubObject.Initials);

    }

    private const int BytesPerMegabyte = 1048576;
    private const int MaxLogoFileSizeBytes = 2 * BytesPerMegabyte; // 2 MB
    // Note: SVG not supported due to XSS security concerns (SVG can contain JavaScript)
    private static readonly string[] AllowedImageContentTypes = new[] { "image/png", "image/jpeg", "image/jpg", "image/gif", "image/webp" };

    public async Task ProcessLogoFile(AdminEditViewModel model)
    {
        if (model.LogoFile != null)
        {
            // Validate content type
            if (!AllowedImageContentTypes.Contains(model.LogoFile.ContentType?.ToLowerInvariant()))
            {
                throw new ArgumentException($"Invalid file type. Allowed types: PNG, JPG, GIF, WebP. Received: {model.LogoFile.ContentType}");
            }

            using (var memoryStream = new MemoryStream())
            {
                await model.LogoFile.CopyToAsync(memoryStream);
                var fileContents = memoryStream.ToArray();

                // Validate file size
                if (fileContents.Length > MaxLogoFileSizeBytes)
                {
                    throw new ArgumentException($"File is too large. Maximum size is {MaxLogoFileSizeBytes / BytesPerMegabyte} MB.");
                }

                // Validate file signature matches content type
                if (!ValidateFileSignature(fileContents, model.LogoFile.ContentType))
                {
                    throw new ArgumentException("File content does not match the declared content type. Possible file type spoofing detected.");
                }

                var file = new Database.Entities.File
                {
                    Id = Guid.NewGuid(),
                    FileContents = fileContents,
                    Created = DateTime.UtcNow
                };

                await _coreClubService.SaveFileAsync(file);
                model.LogoFileId = file.Id;
            }
        }
    }

    private bool ValidateFileSignature(byte[] fileContents, string contentType)
    {
        if (fileContents == null || fileContents.Length < 4)
        {
            return false;
        }

        var detectedType = CoreServices.ImageContentTypeDetector.Detect(fileContents);
        var normalizedContentType = contentType?.ToLowerInvariant();

        // Allow jpeg/jpg mismatch
        if ((normalizedContentType == "image/jpeg" || normalizedContentType == "image/jpg") && detectedType == "image/jpeg")
        {
            return true;
        }

        return detectedType == normalizedContentType;
    }

    public async Task<FileStreamResult> GetLogoAsync(Guid id)
    {
        var file = await _coreClubService.GetFileAsync(id);
        if (file == null)
        {
            return null;
        }
        
        // Create stream efficiently without copying
        // FileStreamResult will dispose the stream when done
        var stream = new MemoryStream(file.FileContents, writable: false);
        
        // Determine content type from file content or default to PNG
        var contentType = CoreServices.ImageContentTypeDetector.Detect(file.FileContents);
        return new FileStreamResult(stream, contentType);
    }

    public async Task ResetClubAsync(Guid clubId, Core.Model.ResetLevel resetLevel)
    {
        await _coreClubService.ResetClubAsync(clubId, resetLevel);
        
        // Get club initials for cache invalidation
        var club = await _coreClubService.GetMinimalClub(clubId);
        if (club != null)
        {
            _webClubService.InvalidateClubCache(club.Initials);
        }
    }

    public async Task<int> GetRaceCountAsync(Guid clubId)
    {
        return await _coreRaceService.GetRaceCountAsync(clubId);
    }
}
