using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using SailScores.Web.Framing;

namespace SailScores.Web.Controllers;

// Framable so a missing page or error inside an embed shows the error page, not a blocked frame.
[AllowFraming]
[ApiExplorerSettings(IgnoreApi = true)]
public class ErrorController : Controller
{
    private readonly ILogger<ErrorController> _logger;

    public ErrorController(ILogger<ErrorController> logger)
    {
        _logger = logger;
    }

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error(int code)
    {
        if (code == 404)
        {
            var statusCodeReExecuteFeature = HttpContext?.Features?.Get<IStatusCodeReExecuteFeature>();
            var originalPath = statusCodeReExecuteFeature?.OriginalPath ?? HttpContext?.Request?.Path;
            var originalQueryString = statusCodeReExecuteFeature?.OriginalQueryString ?? string.Empty;

            // Information, not Warning: crawlers request missing pages constantly, and Warning+ logs are
            // exported to Application Insights unsampled. 404s still appear in request telemetry.
            _logger.LogInformation("404 Not Found: {Path}{QueryString}", originalPath, originalQueryString);
            return View("Error404");
        }

        var exceptionHandlerPathFeature = HttpContext?.Features?.Get<IExceptionHandlerPathFeature>();
        if (exceptionHandlerPathFeature?.Error != null)
        {
            _logger.LogError(
                exceptionHandlerPathFeature.Error,
                "Unhandled exception occurred on path: {Path}",
                exceptionHandlerPathFeature.Path);
        }

        return View();
    }
}