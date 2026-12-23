using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace SailScores.Web.Authorization;

/// <summary>
/// Handles a failed or cancelled external sign-in (Google, Microsoft, Apple, Facebook):
/// logs one line and sends the user back to the login page with a message, in place of
/// the unhandled exception and error page ASP.NET Core gives by default. Requests to a
/// provider's callback path with no valid state, such as probes, end here too.
/// </summary>
public static class ExternalLoginFailureHandler
{
    /// <summary>The TempData key the login page shows; AccountController.ErrorMessage uses it too.</summary>
    public const string ErrorMessageKey = "ErrorMessage";

    /// <summary>Where the user is sent after a failure.</summary>
    public const string LoginPath = "/Account/Login";

    /// <summary>Sets this handler on a provider's options.</summary>
    public static void Attach(RemoteAuthenticationOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Events.OnRemoteFailure = OnRemoteFailure;
        options.Events.OnAccessDenied = OnAccessDenied;
    }

    /// <summary>
    /// The sign-in failed: the state or correlation cookie was missing or invalid, or the
    /// provider returned an error.
    /// </summary>
    public static Task OnRemoteFailure(RemoteFailureContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var provider = ProviderName(context.Scheme);
        GetLogger(context.HttpContext).LogWarning(
            "External sign-in with {Provider} failed: {Reason}",
            provider,
            context.Failure?.Message);

        RedirectToLogin(context.HttpContext, $"Sign-in with {provider} didn't finish. Please try again.");
        context.HandleResponse();
        return Task.CompletedTask;
    }

    /// <summary>The user cancelled or declined at the provider.</summary>
    public static Task OnAccessDenied(AccessDeniedContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var provider = ProviderName(context.Scheme);
        GetLogger(context.HttpContext).LogInformation(
            "External sign-in with {Provider} was cancelled or denied", provider);

        RedirectToLogin(context.HttpContext, $"Sign-in with {provider} was cancelled.");
        context.HandleResponse();
        return Task.CompletedTask;
    }

    private static string ProviderName(AuthenticationScheme scheme) =>
        scheme.DisplayName ?? scheme.Name;

    private static void RedirectToLogin(HttpContext httpContext, string message)
    {
        // TempData, not the query string, so a crafted link can't put text on the login page.
        var tempData = httpContext.RequestServices
            .GetRequiredService<ITempDataDictionaryFactory>()
            .GetTempData(httpContext);
        tempData[ErrorMessageKey] = message;
        tempData.Save();

        httpContext.Response.Redirect(LoginPath);
    }

    private static ILogger GetLogger(HttpContext httpContext) =>
        httpContext.RequestServices
            .GetRequiredService<ILoggerFactory>()
            .CreateLogger(typeof(ExternalLoginFailureHandler).FullName!);
}
