using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Net.Http.Headers;
using SailScores.Web.Framing;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Xunit;

namespace SailScores.Test.Unit.Web.Framing;

public class FramingPolicyMiddlewareTests
{
    [Fact]
    public void ApplyFramingHeaders_EndpointAllowsFraming_SetsNoFrameHeaders()
    {
        var context = MakeContext(new Endpoint(null, new EndpointMetadataCollection(new AllowFramingAttribute()), "allowed"));

        FramingPolicyMiddleware.ApplyFramingHeaders(context);

        Assert.False(context.Response.Headers.ContainsKey(HeaderNames.ContentSecurityPolicy));
        Assert.False(context.Response.Headers.ContainsKey(HeaderNames.XFrameOptions));
    }

    [Fact]
    public void ApplyFramingHeaders_EndpointWithoutAttribute_DeniesFramingByOtherSites()
    {
        var context = MakeContext(new Endpoint(null, new EndpointMetadataCollection(), "admin"));

        FramingPolicyMiddleware.ApplyFramingHeaders(context);

        AssertDenied(context);
    }

    [Fact]
    public void ApplyFramingHeaders_NoEndpoint_DeniesFramingByOtherSites()
    {
        var context = MakeContext(null);

        FramingPolicyMiddleware.ApplyFramingHeaders(context);

        AssertDenied(context);
    }

    [Fact]
    public async Task InvokeAsync_PipelineReExecuted_RegistersOneCallbackJudgedByFinalEndpoint()
    {
        var context = MakeContext(new Endpoint(null, new EndpointMetadataCollection(), "admin"));
        var responseFeature = new CallbackRecordingResponseFeature();
        context.Features.Set<IHttpResponseFeature>(responseFeature);
        var middleware = new FramingPolicyMiddleware(_ => Task.CompletedTask);

        await middleware.InvokeAsync(context);
        // Status code re-execution runs the pipeline again, now on the error page's endpoint.
        context.SetEndpoint(new Endpoint(null, new EndpointMetadataCollection(new AllowFramingAttribute()), "error"));
        await middleware.InvokeAsync(context);
        await responseFeature.FireOnStartingAsync();

        Assert.Single(responseFeature.Callbacks);
        Assert.False(context.Response.Headers.ContainsKey(HeaderNames.XFrameOptions));
    }

    private static DefaultHttpContext MakeContext(Endpoint endpoint)
    {
        var context = new DefaultHttpContext();
        context.SetEndpoint(endpoint);
        return context;
    }

    private static void AssertDenied(HttpContext context)
    {
        Assert.Equal(FramingPolicyMiddleware.DenyFrameAncestors,
            context.Response.Headers[HeaderNames.ContentSecurityPolicy].ToString());
        Assert.Equal(FramingPolicyMiddleware.DenyFrameOptions,
            context.Response.Headers[HeaderNames.XFrameOptions].ToString());
    }

    private sealed class CallbackRecordingResponseFeature : HttpResponseFeature
    {
        public List<(Func<object, Task> Callback, object State)> Callbacks { get; } = new();

        public override void OnStarting(Func<object, Task> callback, object state) =>
            Callbacks.Add((callback, state));

        public async Task FireOnStartingAsync()
        {
            foreach (var (callback, state) in Callbacks)
            {
                await callback(state);
            }
        }
    }
}
