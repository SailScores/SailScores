using System.Diagnostics;
using System.Security.Claims;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Net.Http.Headers;

namespace SailScores.Web.Framing;

/// <summary>
/// Embed mode: a page shown inside a club's own website, without the SailScores navbar and
/// footer. Asked for with ?embed=1, on pages marked <see cref="AllowFramingAttribute"/> only.
/// </summary>
public static class EmbedMode
{
    public const string QueryKey = "embed";
    public const string QueryValue = "1";
    public const string ActivityTag = "sailscores.embed";
    public const string ActivityHostTag = "sailscores.embed.host";

    /// <summary>
    /// CORS policy for the public data that framable pages load by script. A sandboxed iframe,
    /// which WordPress uses for pasted links, counts as another site even to SailScores.
    /// </summary>
    public const string DataCorsPolicy = "EmbedDataCors";

    public static bool IsActive(HttpContext context)
    {
        if (!FramingPolicyMiddleware.IsFramingAllowed(context))
        {
            return false;
        }
        if (context.Request.Query[QueryKey] == QueryValue)
        {
            return true;
        }

        // The error page is a re-execution, which drops the query string of the missing page.
        var original = context.Features.Get<IStatusCodeReExecuteFeature>()?.OriginalQueryString;
        return !string.IsNullOrEmpty(original)
            && QueryHelpers.ParseQuery(original).TryGetValue(QueryKey, out var value)
            && value == QueryValue;
    }

    /// <summary>
    /// Shows an embedded page without the visitor's sign-in, so it has no editing buttons. Every
    /// framable page is public, so nothing else is lost.
    /// </summary>
    public static void ShowAsPublic(HttpContext context)
    {
        if (IsActive(context))
        {
            context.User = new ClaimsPrincipal(new ClaimsIdentity());
        }
    }

    /// <summary>The page's address without embed mode, for its canonical link.</summary>
    public static string RemoveFrom(string uri)
    {
        var queryStart = uri.IndexOf('?');
        if (queryStart < 0)
        {
            return uri;
        }
        var kept = uri[(queryStart + 1)..].Split('&')
            .Where(p => !p.Equals(QueryKey, StringComparison.OrdinalIgnoreCase)
                && !p.StartsWith(QueryKey + "=", StringComparison.OrdinalIgnoreCase))
            .ToList();
        return kept.Count == 0 ? uri[..queryStart] : $"{uri[..queryStart]}?{string.Join('&', kept)}";
    }

    /// <summary>Keeps embed mode when an embedded page redirects to another SailScores page.</summary>
    public static void KeepOnRedirect(HttpContext context)
    {
        var location = context.Response.Headers[HeaderNames.Location].ToString();
        if (context.Response.StatusCode is >= 300 and < 400
            && location.StartsWith('/')
            && !location.StartsWith("//", StringComparison.Ordinal)
            && IsActive(context))
        {
            context.Response.Headers[HeaderNames.Location] =
                QueryHelpers.AddQueryString(location, QueryKey, QueryValue);
        }
    }

    /// <summary>
    /// Marks the request's telemetry as an embed, with the host of the site showing it. The
    /// host is only known for the first page: later ones are followed from SailScores.
    /// </summary>
    public static void TagActivity(HttpContext context)
    {
        Activity activity = context.Features.Get<IHttpActivityFeature>()?.Activity;
        if (activity == null || !IsActive(context))
        {
            return;
        }

        activity.SetTag(ActivityTag, true);
        if (Uri.TryCreate(context.Request.Headers.Referer, UriKind.Absolute, out var referrer)
            && !string.Equals(referrer.Host, context.Request.Host.Host, StringComparison.OrdinalIgnoreCase))
        {
            activity.SetTag(ActivityHostTag, referrer.Host);
        }
    }
}
