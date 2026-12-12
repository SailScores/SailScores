using System.Text.Encodings.Web;
using Microsoft.Extensions.Configuration;

namespace SailScores.Web.Services;

/// <summary>
/// Builds the script that loads the Application Insights browser SDK. Layouts include it only
/// for signed-in users who turned on "Enable Browser Analytics".
/// </summary>
public class BrowserAnalyticsService
{
    // Pinned so the integrity hash matches. To upgrade, change the version and recompute the
    // hash: curl -s <url> | openssl dgst -sha384 -binary | openssl base64 -A
    public const string SdkUrl =
        "https://cdn.jsdelivr.net/npm/@microsoft/applicationinsights-web@3.4.5/dist/es5/applicationinsights-web.min.js";
    public const string SdkIntegrity =
        "sha384-rngejIyquaymZXmzjWanDV/UD2pLK75twDvU2sl86gcKEEaW8di7nFvv544xduFc";

    private readonly IConfiguration _configuration;

    public BrowserAnalyticsService(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    /// <summary>
    /// Returns the script tags, or an empty string if no connection string is configured.
    /// </summary>
    public string GetInitializationScript()
    {
        var connectionString = _configuration["ApplicationInsights:ConnectionString"];
        if (string.IsNullOrWhiteSpace(connectionString)
            || !connectionString.Contains("InstrumentationKey=", StringComparison.OrdinalIgnoreCase))
        {
            return string.Empty;
        }

        var js = JavaScriptEncoder.Default;

        // The SDK loads asynchronously so it never holds up the page. Each page view and event
        // carries the window width and the Bootstrap breakpoint, so we can tell how often
        // pages are used on small screens.
        return $@"<script>
(function () {{
    var s = document.createElement('script');
    s.src = '{js.Encode(SdkUrl)}';
    s.integrity = '{js.Encode(SdkIntegrity)}';
    s.crossOrigin = 'anonymous';
    s.async = true;
    s.onload = function () {{
        var sdk = window.Microsoft && window.Microsoft.ApplicationInsights;
        if (!sdk || !sdk.ApplicationInsights) {{ return; }}
        var appInsights = new sdk.ApplicationInsights({{
            config: {{
                connectionString: '{js.Encode(connectionString)}',
                enableAutoRouteTracking: false
            }}
        }});
        appInsights.loadAppInsights();
        appInsights.addTelemetryInitializer(function (item) {{
            var w = window.innerWidth;
            item.data = item.data || {{}};
            item.data.viewportWidth = w;
            item.data.viewportHeight = window.innerHeight;
            item.data.screenWidth = window.screen ? window.screen.width : null;
            item.data.breakpoint = w >= 1400 ? 'xxl' : w >= 1200 ? 'xl' : w >= 992 ? 'lg'
                : w >= 768 ? 'md' : w >= 576 ? 'sm' : 'xs';
        }});
        appInsights.trackPageView();
        window.appInsights = appInsights;
    }};
    document.head.appendChild(s);
}})();
</script>";
    }
}
