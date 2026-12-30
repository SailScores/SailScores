using Microsoft.AspNetCore.Http;
using Microsoft.Net.Http.Headers;

namespace SailScores.Web.Framing;

/// <summary>
/// Stops other websites from framing SailScores pages (clickjacking), except pages whose
/// endpoint is marked <see cref="AllowFramingAttribute"/>. Runs after routing so the
/// endpoint is known. The headers are set when the response starts, so a re-executed error
/// page is judged by its own endpoint.
/// </summary>
public class FramingPolicyMiddleware
{
    public const string DenyFrameAncestors = "frame-ancestors 'self'";
    public const string DenyFrameOptions = "SAMEORIGIN";

    private static readonly object RegisteredKey = new();

    private readonly RequestDelegate _next;

    public FramingPolicyMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public Task InvokeAsync(HttpContext context)
    {
        // Status code re-execution runs the pipeline again on the same context;
        // one callback is enough.
        if (!context.Items.ContainsKey(RegisteredKey))
        {
            context.Items[RegisteredKey] = true;
            EmbedMode.TagActivity(context);
            context.Response.OnStarting(state =>
            {
                ApplyFramingHeaders((HttpContext)state);
                EmbedMode.KeepOnRedirect((HttpContext)state);
                return Task.CompletedTask;
            }, context);
        }

        return _next(context);
    }

    public static bool IsFramingAllowed(HttpContext context) =>
        context.GetEndpoint()?.Metadata.GetMetadata<AllowFramingAttribute>() != null;

    public static void ApplyFramingHeaders(HttpContext context)
    {
        if (IsFramingAllowed(context))
        {
            return;
        }

        // SailScores sends no other Content-Security-Policy today. If one is added, merge
        // frame-ancestors into it instead of overwriting it here.
        var headers = context.Response.Headers;
        headers[HeaderNames.ContentSecurityPolicy] = DenyFrameAncestors;
        headers[HeaderNames.XFrameOptions] = DenyFrameOptions;
    }
}
