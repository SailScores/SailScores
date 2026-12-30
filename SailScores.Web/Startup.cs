using AspNet.Security.OAuth.Apple;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Facebook;
using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.AspNetCore.Authentication.MicrosoftAccount;
using Azure.Core;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.Repositories;
using System.Reflection;
using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.FileProviders;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;
using Microsoft.Net.Http.Headers;
using Microsoft.OpenApi;
using SailScores.Core.Extensions;
using SailScores.Core.JobQueue;
using SailScores.Core.Mapping;
using SailScores.Database;
using SailScores.Identity.Entities;
using SailScores.Web.Data;
using SailScores.Web.Extensions;
using SailScores.Web.Framing;
using SailScores.Web.Mapping;
using SailScores.Web.Services;
using System.IdentityModel.Tokens.Jwt;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using SailScores.Web.Services.Interfaces;
using WebMarkupMin.AspNetCoreLatest;
using Microsoft.Extensions.Hosting;
using MailChimp.Net.Interfaces;
using MailChimp.Net;
using SailScores.Web.Resources;
using SailScores.Web.Authorization;
using OpenTelemetry.Instrumentation.AspNetCore;
using Azure.Monitor.OpenTelemetry.AspNetCore;

namespace SailScores.Web;

public class Startup
{
    private readonly IWebHostEnvironment _environment;

    public Startup(IConfiguration configuration, IWebHostEnvironment environment)
    {
        Configuration = configuration;
        _environment = environment;
    }

    public IConfiguration Configuration { get; }

    // This method is now called by the Program.cs file.
    public void ConfigureServices(IServiceCollection services)
    {
        ConfigureAppInsightsTelemetry(services);

        services.AddLocalization();

        services.AddCors(options =>
        {
            options.AddPolicy("PublicApiCors", policyBuilder =>
            {
                policyBuilder
                    .AllowAnyOrigin()
                    .AllowAnyHeader()
                    .WithMethods("GET", "OPTIONS");
            });
            options.AddPolicy(EmbedMode.DataCorsPolicy, policyBuilder =>
            {
                policyBuilder
                    .AllowAnyOrigin()
                    .WithMethods("GET")
                    .WithHeaders(HeaderNames.IfNoneMatch)
                    .WithExposedHeaders(HeaderNames.ETag);
            });
        });


        services.AddOptions<RequestLocalizationOptions>()
            .Configure<IWebHostEnvironment>((options, env) =>
            {
                var cultures = LocalizerService.GetSupportedCultures(env.IsDevelopment());
                options.DefaultRequestCulture = new RequestCulture("en-US");
                options.SupportedCultures = cultures;
                options.SupportedUICultures = cultures;
                options.RequestCultureProviders = new List<IRequestCultureProvider>
                {
                    new ClubCultureProvider()
                };
            });


        // Register the Swagger generator, defining 1 or more Swagger documents
        services.AddSwaggerGen(c =>
        {
            c.SwaggerDoc("v1", new OpenApiInfo { Title = "SailScores API", Version = "v1" });
            c.IncludeXmlComments(string.Format(
                CultureInfo.InvariantCulture,
                @"{0}/SailScores.Web.xml",
                System.AppDomain.CurrentDomain.BaseDirectory));
            c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme()
            {
                Description = "JWT Authorization header using the Bearer scheme.",
                Name = "Authorization",
                In = ParameterLocation.Header,
                Type = SecuritySchemeType.ApiKey,
                Scheme = "Bearer"
            });
        });

        services.Configure<CookiePolicyOptions>(options =>
        {
            options.MinimumSameSitePolicy = Microsoft.AspNetCore.Http.SameSiteMode.None;
        });


        services.AddDbContext<SailScoresIdentityContext>(options =>
            options.UseSqlServer(
                Configuration.GetConnectionString("DefaultConnection")));

        services.AddIdentity<ApplicationUser, IdentityRole>()
            .AddEntityFrameworkStores<SailScoresIdentityContext>()
            .AddDefaultTokenProviders();

        JwtSecurityTokenHandler.DefaultInboundClaimTypeMap.Clear();
        var authBuilder = services
            .AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = IdentityConstants.ApplicationScheme;
                options.DefaultChallengeScheme = IdentityConstants.ExternalScheme;
            })
            .AddJwtBearer(cfg =>
            {
                cfg.RequireHttpsMetadata = false;
                cfg.SaveToken = true;
                cfg.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidIssuer = Configuration["JwtIssuer"],
                    ValidAudience = Configuration["JwtIssuer"],
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(Configuration["JwtKey"])),
                    ClockSkew = TimeSpan.Zero // remove delay of token when expire
                };
            });

        ConfigureExternalAuthentication(authBuilder);

        // Register authorization handler and policies for club permissions
        services.AddScoped<Microsoft.AspNetCore.Authorization.IAuthorizationHandler, SailScores.Web.Authorization.ClubPermissionHandler>();
        services.AddAuthorization(options =>
        {
            options.AddPolicy(AuthorizationPolicies.ClubAdmin, policy =>
                policy.Requirements.Add(new SailScores.Web.Authorization.ClubPermissionRequirement(SailScores.Database.Entities.PermissionLevel.ClubAdministrator)));

            options.AddPolicy(AuthorizationPolicies.SeriesScorekeeper, policy =>
                policy.Requirements.Add(new SailScores.Web.Authorization.ClubPermissionRequirement(SailScores.Database.Entities.PermissionLevel.SeriesScorekeeper)));

            options.AddPolicy(AuthorizationPolicies.RaceScorekeeper, policy =>
                policy.Requirements.Add(new SailScores.Web.Authorization.ClubPermissionRequirement(SailScores.Database.Entities.PermissionLevel.RaceScorekeeper)));
        });

        // Make sure API calls that require auth return 401, not redirect on auth failure.
        services.ConfigureApplicationCookie(options =>
        {
            options.LoginPath = new PathString("/Account/Login");
            options.LogoutPath = new PathString("/Account/Logout");
            options.SlidingExpiration = true;

            options.Events.OnRedirectToLogin = context =>
            {
                if (context.Request.Path.StartsWithSegments("/api", StringComparison.InvariantCulture))
                {
                    context.Response.Clear();
                    context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    return Task.CompletedTask;
                }
                context.Response.Redirect(context.RedirectUri);
                return Task.CompletedTask;
            };
        });

        services.AddDbContext<SailScoresContext>(options =>
            options.UseSqlServer(
                Configuration.GetConnectionString("DefaultConnection")));
        services.AddDatabaseDeveloperPageExceptionFilter();

        // Add response caching services (required for VaryByQueryKeys)
        services.AddResponseCaching();

        var mvcBuilder = services
            .AddMvc(option =>
            {
                option.Filters.Add(new ResponseCacheAttribute() { NoStore = true, Location = ResponseCacheLocation.None });
                option.Filters.Add<SailScores.Web.Filters.ReturnUrlViewDataFilter>();
                option.Filters.Add<SailScores.Web.Filters.ClubInitialsFromRouteFilter>();
            });

        if (_environment.IsDevelopment())
        {
            mvcBuilder.AddRazorRuntimeCompilation();
        }

        var mailchimpManager = new MailChimpManager(Configuration["MailchimpApiKey"]);
        services.AddSingleton<IMailChimpManager>(mailchimpManager);

        services.AddSingleton<IEmailConfiguration>(Configuration.GetSection("EmailConfiguration").Get<EmailConfiguration>());
        services.AddTransient<IEmailSender, EmailSender>();
        services.AddHttpClient();

        services.AddWebMarkupMin(
            options =>
            {
                options.AllowMinificationInDevelopmentEnvironment = true;
                options.AllowCompressionInDevelopmentEnvironment = true;
            })
            .AddHtmlMinification(
                options =>
                {
                })
            .AddHttpCompression();


        services.AddHealthChecks();

        ConfigureDataProtection(services);

        RegisterSailScoresServices(services);

        RegisterBackgroundQueueServices(services);

    }

    private void ConfigureDataProtection(IServiceCollection services)
    {
        var appName = Configuration["DataProtection:ApplicationName"] ?? "SailScores";
        var dataProtectionBuilder = services.AddDataProtection()
            .SetApplicationName(appName);

        var useBlobStorage = Configuration.GetValue<bool>("DataProtection:UseBlobStorage");
        if (useBlobStorage)
        {
            var blobUri = Configuration["DataProtection:BlobUri"];
            if (string.IsNullOrWhiteSpace(blobUri))
            {
                throw new InvalidOperationException(
                    "DataProtection:BlobUri must be configured when DataProtection:UseBlobStorage is true.");
            }

            try
            {
                LogDataProtectionEvent(
                    $"Blob storage persistence enabled. ApplicationName={appName}; BlobUri={MaskBlobUri(blobUri)}");

                var storageAccountUri = new Uri(blobUri, UriKind.Absolute);
                var credential = CreateDefaultAzureCredential();
                LogDataProtectionEvent("Calling PersistKeysToAzureBlobStorage with Azure.Identity credential.");
                dataProtectionBuilder.PersistKeysToAzureBlobStorage(storageAccountUri, credential);
                dataProtectionBuilder.SetDefaultKeyLifetime(TimeSpan.FromDays(90));
            }
            catch (Exception ex)
            {
                LogDataProtectionEvent(
                    $"Failed to configure DataProtection blob storage. {ex.GetType().Name}: {ex.Message}",
                    ex);
                throw;
            }
        }

        if (Configuration.GetValue<bool>("DataProtection:DiagnosticsEnabled"))
        {
            services.AddHealthChecks()
                .AddCheck<DataProtectionHealthCheck>("dataprotection");
        }
    }

    private static TokenCredential CreateDefaultAzureCredential()
    {
        var identityAssembly = Assembly.Load("Azure.Identity");
        LogDataProtectionEvent($"Loaded Azure.Identity assembly '{identityAssembly.FullName}'.");

        var credentialType = identityAssembly.GetType("Azure.Identity.DefaultAzureCredential", throwOnError: true);
        LogDataProtectionEvent($"Resolved credential type '{credentialType.FullName}'.");

        var constructors = credentialType.GetConstructors(BindingFlags.Public | BindingFlags.Instance);
        foreach (var constructor in constructors)
        {
            LogDataProtectionEvent($"Credential constructor: {constructor}");
        }

        var boolConstructor = constructors.FirstOrDefault(constructor =>
            constructor.GetParameters().Length == 1 && constructor.GetParameters()[0].ParameterType == typeof(bool));
        if (boolConstructor is not null)
        {
            LogDataProtectionEvent("Using DefaultAzureCredential(bool) constructor.");
            return (TokenCredential)boolConstructor.Invoke(new object[] { false })!;
        }

        var optionsConstructor = constructors.FirstOrDefault(constructor =>
            constructor.GetParameters().Length == 1 &&
            constructor.GetParameters()[0].ParameterType.FullName?.Contains("DefaultAzureCredentialOptions") == true);
        if (optionsConstructor is not null)
        {
            var optionsType = identityAssembly.GetType("Azure.Identity.DefaultAzureCredentialOptions", throwOnError: true);
            var options = Activator.CreateInstance(optionsType);
            LogDataProtectionEvent("Using DefaultAzureCredential(DefaultAzureCredentialOptions) constructor.");
            return (TokenCredential)optionsConstructor.Invoke(new[] { options })!;
        }

        throw new MissingMethodException(credentialType.FullName, ".ctor");
    }

    private static void LogDataProtectionEvent(string message, Exception? exception = null)
    {
        var prefix = "[DataProtection]";
        var details = exception is null
            ? $"{prefix} {message}"
            : $"{prefix} {message} Exception={exception.GetType().FullName}: {exception.Message}";

        Console.Error.WriteLine(details);

        if (exception?.InnerException is not null)
        {
            Console.Error.WriteLine(
                $"{prefix} InnerException={exception.InnerException.GetType().FullName}: {exception.InnerException.Message}");
        }
    }

    private static string MaskBlobUri(string? blobUri)
    {
        if (string.IsNullOrWhiteSpace(blobUri))
        {
            return "(empty)";
        }

        try
        {
            return new Uri(blobUri, UriKind.Absolute).GetComponents(UriComponents.SchemeAndServer | UriComponents.Path, UriFormat.UriEscaped);
        }
        catch
        {
            return blobUri;
        }
    }

    private void ConfigureAppInsightsTelemetry(IServiceCollection services)
    {
        // Configure OpenTelemetry with the Azure Monitor exporter, which sends telemetry to Application Insights.
        // The connection string is read from APPLICATIONINSIGHTS__CONNECTIONSTRING environment variable.

        // Rate-limited sampling of traces (requests + dependencies). The exporter stamps the
        // sample rate on each item so Application Insights scales counts back up.
        var tracesPerSecond = Configuration.GetValue("OpenTelemetry:TracesPerSecond", 1.0);

        // Get connection string from environment variable
        var connectionString = Environment.GetEnvironmentVariable("APPLICATIONINSIGHTS__CONNECTIONSTRING")
            ?? Configuration.GetConnectionString("ApplicationInsights")
            ?? Configuration.GetValue<string>("ApplicationInsights:ConnectionString");

        if (!string.IsNullOrEmpty(connectionString))
        {

            // Add OpenTelemetry with Azure Monitor exporter
            services
                .AddOpenTelemetry()
                .UseAzureMonitor(options =>
                {
                    // Explicitly set connection string if available
                    if (!string.IsNullOrEmpty(connectionString))
                    {
                        options.ConnectionString = connectionString;
                    }
                    options.TracesPerSecond = tracesPerSecond;
                    // Export warning and error logs even when their request trace was sampled out.
                    options.EnableTraceBasedLogsSampler = false;
                });

            // Drop security-scanner requests before sampling so they don't use up the trace budget.
            services.Configure<AspNetCoreTraceInstrumentationOptions>(options =>
                options.Filter = TelemetryRequestFilter.ShouldTrace);


            services.AddHttpContextAccessor();
        }
    }

    private void RegisterBackgroundQueueServices(IServiceCollection services)
    {
        services.AddHostedService<QueuedHostedService>();
        services.AddSingleton<IBackgroundTaskQueue, BackgroundTaskQueue>();
        services.AddSingleton<BrowserAnalyticsService>();
    }

    private void RegisterSailScoresServices(IServiceCollection services)
    {
        services.RegisterCoreSailScoresServices();
        services.RegisterWebSailScoresServices();

        services.AddDbContext<ISailScoresContext, SailScoresContext>();

    }



    // This method is now called by the Program.cs file.
    public void Configure(IApplicationBuilder app, IWebHostEnvironment env)
    {
        if (env.IsDevelopment())
        {
            app.UseDeveloperExceptionPage();
            app.UseSwagger();

            // Enable middleware to serve swagger-ui (HTML, JS, CSS, etc.), 
            // specifying the Swagger JSON endpoint.
            app.UseSwaggerUI(c =>
            {
                c.SwaggerEndpoint("/swagger/v1/swagger.json", "SailScores API V1");
            });
        }
        else
        {
            app.UseStatusCodePagesWithReExecute("/error/{0}");
            app.UseExceptionHandler("/error");
            app.UseHsts();

        }

        // Disabled this check when moving to Minimal Hosting style. should look into re-enabling it.
        //mapper.ConfigurationProvider.AssertConfigurationIsValid();

        app.UseRequestLocalization();

        app.UseHttpsRedirection();

        app.UseStaticFiles(new StaticFileOptions
        {
            OnPrepareResponse = ctx =>
            {
                const int durationInSeconds = 60 * 60 * 24;
                ctx.Context.Response.Headers[HeaderNames.CacheControl] =
                    "public,max-age=" + durationInSeconds;
                // Browsers only load fonts in a sandboxed embed if any site may read them.
                if (ctx.Context.Request.Path.StartsWithSegments("/fonts", StringComparison.OrdinalIgnoreCase))
                {
                    ctx.Context.Response.Headers[HeaderNames.AccessControlAllowOrigin] = "*";
                }
            }
        });
        app.UseStaticFiles(new StaticFileOptions
        {
            FileProvider = new PhysicalFileProvider(
                Path.Combine(Directory.GetCurrentDirectory(), ".well-known")),
            RequestPath = "/.well-known",
            ServeUnknownFileTypes = true
        });

        app.UseCookiePolicy();

        app.UseWhen(
            context => !context.Request.Path.StartsWithSegments("/health", StringComparison.OrdinalIgnoreCase),
            branch =>
            {
                branch.UseWebMarkupMin();
            });

        AddRoutes(app);

    }

    private static void AddRoutes(IApplicationBuilder app)
    {
        app.Use(OEmbed.RouteAsPage);
        app.UseRouting();
        app.Use(OEmbed.Respond);

        // After routing, so the endpoint's [AllowFraming] metadata is known.
        app.UseMiddleware<FramingPolicyMiddleware>();

        app.UseWhen(
            context => context.Request.Path.StartsWithSegments("/api/public/v1", StringComparison.OrdinalIgnoreCase),
            branch =>
            {
                branch.UseCors("PublicApiCors");
            });

        // Only affects actions marked [EnableCors]: there is no default policy.
        app.UseCors();

        // Response caching should run after CORS so cached responses include CORS headers.
        app.UseResponseCaching();

        app.UseAuthentication();
        // Embedded pages look the same to scorekeepers as to the club website's other visitors.
        app.Use((context, next) =>
        {
            EmbedMode.ShowAsPublic(context);
            return next(context);
        });
        app.UseAuthorization();

        app.UseEndpoints(endpoints =>
        {
            endpoints.MapHealthChecks("/health", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
            {
                Predicate = _ => true,
                ResponseWriter = async (context, report) =>
                {
                    context.Response.ContentType = "application/json";
                    var result = System.Text.Json.JsonSerializer.Serialize(new
                    {
                        status = report.Status.ToString(),
                        checks = report.Entries.Select(e => new
                        {
                            name = e.Key,
                            status = e.Value.Status.ToString(),
                            description = e.Value.Description,
                            duration = e.Value.Duration.ToString()
                        }),
                        totalDuration = report.TotalDuration.ToString()
                    });
                    await context.Response.WriteAsync(result);
                }
            });

            var clubRouteConstraint = new ClubRouteConstraint(() =>
                    app.ApplicationServices.CreateScope().ServiceProvider.GetRequiredService<ISailScoresContext>(),
                app.ApplicationServices.CreateScope().ServiceProvider.GetRequiredService<IMemoryCache>()
            );
            endpoints.MapRazorPages();
            endpoints.MapControllers();
            endpoints.MapAreaControllerRoute(
                "areas",
                "api",
                "api/{controller=Home}/{action=Index}/{id?}");
            endpoints.MapControllerRoute(
                name: "ClubRoute",
                pattern: "{clubInitials}/{controller}/{action}/{id?}",
                defaults: new { controller = "Club", action = "Index" },
                constraints: new { clubInitials = clubRouteConstraint });

            endpoints.MapControllerRoute(
                name: "Competitor",
                pattern: "{clubInitials}/Competitor/{urlName}/",
                defaults: new { controller = "Competitor", action = "Details" },
                constraints: new { clubInitials = clubRouteConstraint });
            endpoints.MapControllerRoute(
                name: "Race",
                pattern: "{clubInitials}/Race/{seasonName}",
                defaults: new { controller = "Race", action = "Index" },
                constraints: new { clubInitials = clubRouteConstraint });
            endpoints.MapControllerRoute(
                name: "WhatIf",
                pattern: "{clubInitials}/Series/WhatIf/{action}/",
                defaults: new { controller = "WhatIf" },
                constraints: new { clubInitials = clubRouteConstraint });
            endpoints.MapControllerRoute(
                name: "SeriesShareImage",
                pattern: "{clubInitials}/{season}/{seriesName}/share/{version}/{variant}.png",
                defaults: new { controller = "SeriesShareImage", action = "Image" },
                constraints: new { clubInitials = clubRouteConstraint, variant = "wide|tall" });
            endpoints.MapControllerRoute(
                name: "Series",
                pattern: "{clubInitials}/{season}/{seriesName}",
                defaults: new { controller = "Series", action = "Details" },
                constraints: new { clubInitials = clubRouteConstraint });
            endpoints.MapControllerRoute(
                name: "Regatta",
                pattern: "{clubInitials}/Regatta/{season}/{regattaName}",
                defaults: new { controller = "Regatta", action = "Details" },
                constraints: new { clubInitials = clubRouteConstraint });

            endpoints.MapControllerRoute(
                name: "Error",
                pattern: "error/{code}",
                defaults: new { controller = "Error", action = "Error", code = 500 });

            endpoints.MapControllerRoute(
                name: "default",
                pattern: "{controller=Home}/{action=Index}/{id?}");
        });
    }

    // ─────────────────────────────────────────────────────────────────────────
    // External OAuth / OIDC providers
    // Each provider is registered only when its ClientId / AppId is non-empty,
    // so leaving config values blank disables the button on the login page.
    // ─────────────────────────────────────────────────────────────────────────
    private void ConfigureExternalAuthentication(AuthenticationBuilder authBuilder)
    {
        if (!Configuration.GetValue<bool>(AppSettingsService.ExternalIdentityProvidersEnabledKey))
        {
            return;
        }

        // ── Google ────────────────────────────────────────────────────────────
        // Credentials: Google Cloud Console → APIs & Services → Credentials
        // Callback path (default): /signin-google
        var googleClientId = Configuration["Authentication:Google:ClientId"];
        if (!string.IsNullOrEmpty(googleClientId))
        {
            authBuilder.AddGoogle(options =>
            {
                // A failed or cancelled sign-in goes back to the login page, not an error page.
                ExternalLoginFailureHandler.Attach(options);
                options.ClientId = googleClientId;
                options.ClientSecret = Configuration["Authentication:Google:ClientSecret"]!;
                // Request profile scope so given_name / family_name claims arrive
                options.Scope.Add("profile");
                options.Scope.Add("email");
                // Map Google OIDC claims → standard ClaimTypes
                options.ClaimActions.MapJsonKey(ClaimTypes.GivenName, "given_name");
                options.ClaimActions.MapJsonKey(ClaimTypes.Surname, "family_name");
                // Lets a new account skip the confirmation email when Google verified the address.
                options.ClaimActions.MapJsonKey("email_verified", "email_verified");
            });
        }

        // ── Microsoft Account (personal + work/school via common endpoint) ────
        // Credentials: Azure Portal → App registrations
        // Callback path (default): /signin-microsoft
        var msClientId = Configuration["Authentication:Microsoft:ClientId"];
        if (!string.IsNullOrEmpty(msClientId))
        {
            authBuilder.AddMicrosoftAccount(options =>
            {
                // A failed or cancelled sign-in goes back to the login page, not an error page.
                ExternalLoginFailureHandler.Attach(options);
                options.ClientId = msClientId;
                options.ClientSecret = Configuration["Authentication:Microsoft:ClientSecret"]!;
                // Map profile claims to standard ClaimTypes
                options.ClaimActions.MapJsonKey(ClaimTypes.GivenName, "given_name");
                options.ClaimActions.MapJsonKey(ClaimTypes.Surname, "family_name");
            });
        }

        // ── Apple (Sign in with Apple) ────────────────────────────────────────
        // Credentials: Apple Developer → Certificates, IDs & Profiles → Keys
        // Callback path (default): /signin-apple
        // IMPORTANT: Apple only sends the user's name on the VERY FIRST sign-in.
        //            The app captures it at that moment and stores it locally.
        // IMPORTANT: Apple requires HTTPS. Use ngrok or a staging URL for local dev.
        var appleClientId = Configuration["Authentication:Apple:ClientId"];
        if (!string.IsNullOrEmpty(appleClientId))
        {
            authBuilder.AddApple(options =>
            {
                // A failed or cancelled sign-in goes back to the login page, not an error page.
                ExternalLoginFailureHandler.Attach(options);
                options.ClientId = appleClientId;
                options.KeyId  = Configuration["Authentication:Apple:KeyId"]!;
                options.TeamId = Configuration["Authentication:Apple:TeamId"]!;
                // The private key is the full PEM content of the .p8 file.
                // Store it in User Secrets or an Azure App Setting (Authentication__Apple__PrivateKey).
                options.UsePrivateKey(_ =>
                {
                    var pem = Configuration["Authentication:Apple:PrivateKey"]
                        ?? throw new InvalidOperationException(
                            "Authentication:Apple:PrivateKey is required when Apple Sign In is enabled.");
                    return new InMemoryFileInfo("apple-private-key.p8", pem);
                });
                options.Scope.Add("name");
                options.Scope.Add("email");
            });
        }

        // ── Facebook ──────────────────────────────────────────────────────────
        // Credentials: Facebook Developers → Your App → Settings → Basic
        // Callback path (default): /signin-facebook
        var fbAppId = Configuration["Authentication:Facebook:AppId"];
        if (!string.IsNullOrEmpty(fbAppId))
        {
            authBuilder.AddFacebook(options =>
            {
                // A failed or cancelled sign-in goes back to the login page, not an error page.
                ExternalLoginFailureHandler.Attach(options);
                options.AppId     = fbAppId;
                options.AppSecret = Configuration["Authentication:Facebook:AppSecret"]!;
                // Request first_name and last_name fields from the Graph API
                options.Fields.Add("first_name");
                options.Fields.Add("last_name");
                options.Fields.Add("email");
                // Map Graph API JSON fields → standard ClaimTypes
                options.ClaimActions.MapJsonKey(ClaimTypes.GivenName, "first_name");
                options.ClaimActions.MapJsonKey(ClaimTypes.Surname, "last_name");
            });
        }
    }

    /// <summary>
    /// Wraps an in-memory string as an <see cref="IFileInfo"/> so the Apple
    /// authentication handler can read the private-key PEM from configuration.
    /// </summary>
    private sealed class InMemoryFileInfo : IFileInfo
    {
        private readonly byte[] _content;

        public InMemoryFileInfo(string name, string pemContent)
        {
            Name = name;
            _content = Encoding.UTF8.GetBytes(pemContent);
        }

        public bool Exists => true;
        public bool IsDirectory => false;
        public DateTimeOffset LastModified => DateTimeOffset.UtcNow;
        public long Length => _content.Length;
        public string Name { get; }
        public string PhysicalPath => null;
        public Stream CreateReadStream() => new MemoryStream(_content, writable: false);
    }
}
