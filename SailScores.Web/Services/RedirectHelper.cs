using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using SailScores.Web.Services.Interfaces;

namespace SailScores.Web.Services;

public class RedirectHelper : IRedirectHelper
{
    private readonly AppSettingsService _appSettingsService;

    public RedirectHelper(AppSettingsService appSettingsService)
    {
        _appSettingsService = appSettingsService;
    }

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
            ? new LocalRedirectResult(safeUrl)
            : new RedirectToActionResult(defaultAction, defaultController, defaultRouteValues, defaultFragment);
    }

    /// <summary>
    /// The return URL as a local URL, or null if it isn't one. An absolute URL to this site
    /// (see AppSettingsService.IsSameHostUrl) comes back as its path, query and fragment.
    /// </summary>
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

        // An absolute URL to this site, such as one built with GetPreferredUri.
        if (!_appSettingsService.IsSameHostUrl(request, returnUrl))
        {
            return null;
        }

        // Keep only the local part. Checked again, since a path such as "//other.example"
        // would leave the site.
        var uri = new Uri(returnUrl, UriKind.Absolute);
        var local = uri.PathAndQuery + uri.Fragment;
        return urlHelper.IsLocalUrl(local) ? local : null;
    }
}
