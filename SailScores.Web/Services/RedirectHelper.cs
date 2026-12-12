using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using SailScores.Web.Services.Interfaces;

namespace SailScores.Web.Services;

public class RedirectHelper : IRedirectHelper
{
    /// <summary>
    /// Safely redirects to a return URL if it's local, otherwise redirects to a default action.
    /// This prevents open redirect vulnerabilities by validating the return URL using IsLocalUrl
    /// for relative URLs and host comparison for absolute URLs.
    /// </summary>
    /// <param name="urlHelper">The URL helper from the controller</param>
    /// <param name="request">The HTTP request to get the current host</param>
    /// <param name="returnUrl">The user-supplied return URL to validate</param>
    /// <param name="defaultAction">The default action to redirect to if returnUrl is invalid</param>
    /// <param name="defaultController">The default controller to redirect to if returnUrl is invalid</param>
    /// <param name="defaultRouteValues">Route values for the default action, such as its id</param>
    /// <param name="defaultFragment">The fragment for the default action, such as a section anchor</param>
    /// <returns>An ActionResult that redirects to a validated local URL</returns>
    public ActionResult SafeRedirect(
        IUrlHelper urlHelper,
        HttpRequest request,
        string returnUrl,
        string defaultAction,
        string defaultController,
        object defaultRouteValues = null,
        string defaultFragment = null)
    {
        var safeUrl = GetSafeReturnUrl(urlHelper, request, returnUrl);
        return safeUrl != null
            ? new RedirectResult(safeUrl)
            : new RedirectToActionResult(defaultAction, defaultController, defaultRouteValues, defaultFragment);
    }

    public string GetSafeReturnUrl(
        IUrlHelper urlHelper,
        HttpRequest request,
        string returnUrl)
    {
        if (string.IsNullOrWhiteSpace(returnUrl))
        {
            return null;
        }

        // Check if it's a relative URL (most common case)
        if (urlHelper.IsLocalUrl(returnUrl))
        {
            return returnUrl;
        }

        // Check if it's an absolute URL pointing to the same host
        if (Uri.TryCreate(returnUrl, UriKind.Absolute, out var uri))
        {
            var requestHost = request.Host.Host;
            var requestScheme = request.Scheme;
            // A Host header usually has no port. Uri fills in the scheme's default port, so
            // compare against that default rather than against a missing port.
            var requestPort = request.Host.Port
                ?? (string.Equals(requestScheme, "https", StringComparison.OrdinalIgnoreCase) ? 443
                    : string.Equals(requestScheme, "http", StringComparison.OrdinalIgnoreCase) ? 80
                    : -1);

            // Validate scheme, host, and port match
            if (string.Equals(uri.Scheme, requestScheme, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(uri.Host, requestHost, StringComparison.OrdinalIgnoreCase) &&
                uri.Port == requestPort)
            {
                return returnUrl;
            }
        }

        return null;
    }
}
