using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace SailScores.Web.Services.Interfaces;

public interface IRedirectHelper
{
    /// <summary>
    /// Safely redirects to a return URL if it's local, otherwise redirects to a default action.
    /// This prevents open redirect vulnerabilities by validating the return URL.
    /// Supports both relative URLs (e.g., /LHYC/series) and absolute URLs to the same host
    /// (e.g., https://localhost:5001/LHYC).
    /// </summary>
    /// <param name="urlHelper">The URL helper from the controller</param>
    /// <param name="request">The HTTP request to get the current host</param>
    /// <param name="returnUrl">The user-supplied return URL to validate</param>
    /// <param name="defaultAction">The default action to redirect to if returnUrl is invalid</param>
    /// <param name="defaultController">The default controller to redirect to if returnUrl is invalid</param>
    /// <param name="defaultRouteValues">Route values for the default action, such as its id</param>
    /// <param name="defaultFragment">The fragment for the default action, such as a section anchor</param>
    /// <returns>An ActionResult that redirects to a validated local URL</returns>
    ActionResult SafeRedirect(
        IUrlHelper urlHelper,
        HttpRequest request,
        string returnUrl,
        string defaultAction,
        string defaultController,
        object defaultRouteValues = null,
        string defaultFragment = null);

    /// <summary>
    /// Returns the return URL as a local URL if it leads back to this site, otherwise null. Use this before
    /// putting a user-supplied return URL into a link, such as a Cancel button.
    /// </summary>
    string GetSafeReturnUrl(
        IUrlHelper urlHelper,
        HttpRequest request,
        string returnUrl);
}
