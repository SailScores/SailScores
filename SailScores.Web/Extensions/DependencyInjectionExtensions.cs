using Ganss.Xss;
using Microsoft.Extensions.DependencyInjection;
using SailScores.Web.Resources;
using SailScores.Web.Services;
using SailScores.Web.Services.Interfaces;
using SailScores.Web.Services.ShareStories;

namespace SailScores.Web.Extensions;

public static class DependencyInjectionExtensions
{
    public static void RegisterWebSailScoresServices(
        this IServiceCollection services)
    {
        services.AddScoped<IClubService, ClubService>();
        services.AddScoped<ISeriesService, SeriesService>();
        services.AddScoped<ISeriesShareService, SeriesShareService>();
        services.AddScoped<IRegattaShareService, RegattaShareService>();
        services.AddShareStories();
        services.AddScoped<ISeriesShareImageService, SeriesShareImageService>();
        services.AddSingleton<ISeriesShareImageRenderer, SeriesShareImageRenderer>();
        services.AddSingleton<SeriesShareImageCache>();
        services.AddScoped<IFleetService, FleetService>();
        services.AddScoped<IRaceService, RaceService>();
        services.AddScoped<IRaceSetPageService, RaceSetPageService>();
        services.AddScoped<ITeamPageService, TeamPageService>();
        services.AddScoped<IHeatDivisionPageService, HeatDivisionPageService>();
        services.AddScoped<ICompetitorService, CompetitorService>();
        services.AddScoped<IAuthorizationService, AuthorizationService>();
        services.AddScoped<IBoatClassService, BoatClassService>();
        services.AddScoped<ISeasonService, SeasonService>();
        services.AddScoped<IAnnouncementService, AnnouncementService>();
        services.AddScoped<IDocumentService, DocumentService>();
        services.AddScoped<IRegattaService, RegattaService>();
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<IAdminTipService, AdminTipService>();
        services.AddScoped<ICsvService, CsvService>();
        services.AddScoped<ICustomViewService, CustomViewService>();
        services.AddScoped<IMergeService, MergeService>();
        services.AddScoped<IWhatIfService, WhatIfService>();
        services.AddScoped<IClubRequestService, ClubRequestService>();
        services.AddScoped<IWeatherService, WeatherService>();
        services.AddScoped<IAdminService, AdminService>();
        services.AddScoped<IWebSiteAdminService, WebSiteAdminService>();
        services.AddScoped<ITemplateHelper, TemplateHelper>();
        services.AddScoped<IPermissionService, PermissionService>();
        services.AddScoped<ISpeechService, SpeechService>();
        services.AddScoped<ITurnstileService, TurnstileService>();
        services.AddScoped<ISystemAlertService, SystemAlertService>();
        services.AddScoped<IOcrService, OcrService>();
        services.AddScoped<ISupporterService, SupporterService>();
        services.AddScoped<IReportService, ReportService>();
        services.AddScoped<IPublicApiService, PublicApiService>();
        services.AddScoped<IHandicapSystemService, HandicapSystemService>();
        services.AddScoped<SailScores.Core.Services.Interfaces.ICompetitorFieldService, SailScores.Core.Services.CompetitorFieldService>();
        services.AddSingleton<IHtmlSanitizer>(new HtmlSanitizer());
        services.AddScoped<ILocalizerService, LocalizerService>();
        services.AddTransient<IStripeService, StripeService>();
        services.AddScoped<ICalendarService, CalendarService>();
        services.AddScoped<IBackupService, BackupService>();
        services.AddScoped<IRedirectHelper, RedirectHelper>();


        services.AddSingleton<AppVersionInfo>();
        services.AddSingleton<AppSettingsService>();

    }
}
