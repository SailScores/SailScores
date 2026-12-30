using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Extensions;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Net.Http.Headers;
using SailScores.Web.Services;

namespace SailScores.Web.Framing;

/// <summary>
/// oEmbed (https://oembed.com): WordPress and other site builders turn a pasted link into an
/// embed. They find /oembed?url=… from a tag in the page's head, and it answers with an iframe.
/// Only pages marked <see cref="AllowFramingAttribute"/> can be asked for: the request is routed
/// as if it were for that page, then answered here instead of by the page.
/// </summary>
public static class OEmbed
{
    public const string Path = "/oembed";
    public const string ContentType = "application/json+oembed";

    private const int DefaultWidth = 1000;
    private const int DefaultHeight = 600;
    private const int MaxTitleLength = 200;

    private static readonly object RequestKey = new();

    private sealed record OEmbedRequest(string Title, int? MaxWidth, int? MaxHeight);

    /// <summary>The address in a page's discovery tag, or null for a page that has none.</summary>
    public static string GetDiscoveryUri(HttpContext context, AppSettingsService settings, string title)
    {
        // The error page can be framed too, but isn't a page to embed.
        if (!FramingPolicyMiddleware.IsFramingAllowed(context) || !IsClubPage(context))
        {
            return null;
        }
        var page = EmbedMode.RemoveFrom(settings.GetPreferredUri(context.Request));
        // The title is here because /oembed answers without loading the page.
        return settings.GetPreferredBaseUri(context.Request) + Path
            + new QueryBuilder { { "url", page }, { "title", Shorten(title) } };
    }

    /// <summary>Before routing: routes an oEmbed request as the page it asks about.</summary>
    public static Task RouteAsPage(HttpContext context, RequestDelegate next)
    {
        var request = context.Request;
        if (!request.Path.Equals(Path, StringComparison.OrdinalIgnoreCase))
        {
            return next(context);
        }

        if (context.Features.Get<IStatusCodePagesFeature>() is { } errorPages)
        {
            errorPages.Enabled = false;
        }
        if (!HttpMethods.IsGet(request.Method) && !HttpMethods.IsHead(request.Method))
        {
            context.Response.StatusCode = StatusCodes.Status405MethodNotAllowed;
            return Task.CompletedTask;
        }
        var format = request.Query["format"].ToString();
        if (format.Length > 0 && !format.Equals("json", StringComparison.OrdinalIgnoreCase))
        {
            // What the oEmbed specification asks for.
            context.Response.StatusCode = StatusCodes.Status501NotImplemented;
            return Task.CompletedTask;
        }
        var settings = context.RequestServices.GetRequiredService<AppSettingsService>();
        var url = request.Query["url"].ToString();
        if (!settings.IsSameHostUrl(request, url))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return Task.CompletedTask;
        }

        context.Items[RequestKey] = new OEmbedRequest(
            Shorten(request.Query["title"].ToString()),
            ParseSize(request.Query["maxwidth"]),
            ParseSize(request.Query["maxheight"]));
        var page = new Uri(EmbedMode.RemoveFrom(new Uri(url).GetLeftPart(UriPartial.Query)));
        request.Path = PathString.FromUriComponent(page);
        request.QueryString = QueryString.FromUriComponent(page);
        return next(context);
    }

    /// <summary>After routing: answers an oEmbed request instead of running the page.</summary>
    public static Task Respond(HttpContext context, RequestDelegate next)
    {
        if (context.Items[RequestKey] is not OEmbedRequest asked)
        {
            return next(context);
        }
        if (!FramingPolicyMiddleware.IsFramingAllowed(context) || !IsClubPage(context))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return Task.CompletedTask;
        }

        var settings = context.RequestServices.GetRequiredService<AppSettingsService>();
        var baseUri = settings.GetPreferredBaseUri(context.Request);
        var page = settings.GetPreferredUri(context.Request);
        var src = QueryHelpers.AddQueryString(page, EmbedMode.QueryKey, EmbedMode.QueryValue);
        var title = asked.Title.Length > 0 ? asked.Title : "SailScores";
        var width = Math.Min(asked.MaxWidth ?? DefaultWidth, DefaultWidth);
        var height = Math.Min(asked.MaxHeight ?? DefaultHeight, DefaultHeight);
        var encoder = HtmlEncoder.Default;

        // The iframe and script are as in Scripts/embedDialog.ts. Sites that drop the script size
        // the iframe themselves (WordPress) or let it scroll. The link shows until the results
        // load, and WordPress only runs its sizing script when there is one with this class.
        var html = $"<blockquote class=\"wp-embedded-content\"><a href=\"{encoder.Encode(page)}\">{encoder.Encode(title)}</a></blockquote>\n"
            + $"<iframe src=\"{encoder.Encode(src)}\" title=\"{encoder.Encode(title)}\""
            + $" width=\"100%\" height=\"{height}\" frameborder=\"0\" style=\"border:0;display:block\"></iframe>\n"
            + $"<script async src=\"{encoder.Encode(baseUri)}/embed.js\"></script>";

        // Public, so any site's scripts may read it.
        context.Response.Headers[HeaderNames.AccessControlAllowOrigin] = "*";
        context.Response.Headers[HeaderNames.CacheControl] = "public,max-age=3600";
        return context.Response.WriteAsJsonAsync(new
        {
            version = "1.0",
            type = "rich",
            provider_name = "SailScores",
            provider_url = baseUri,
            title,
            html,
            width,
            height
        }, context.RequestAborted);
    }

    private static bool IsClubPage(HttpContext context) =>
        context.Request.RouteValues.ContainsKey("clubInitials");

    private static int? ParseSize(string value) =>
        int.TryParse(value, out var size) && size > 0 ? size : null;

    private static string Shorten(string title)
    {
        title = title?.Trim() ?? String.Empty;
        return title.Length <= MaxTitleLength ? title : title[..MaxTitleLength];
    }
}
