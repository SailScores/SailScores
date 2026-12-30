using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SailScores.Web.Framing;
using SailScores.Web.Services;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using Xunit;

namespace SailScores.Test.Unit.Web.Framing;

public class OEmbedTests
{
    private const string SeriesUrl = "https://sailscores.example/LHYC/2026/mc";

    [Fact]
    public async Task Request_FramablePage_ReturnsLinkAndIframe()
    {
        var context = MakeContext($"?url={Uri.EscapeDataString(SeriesUrl)}&title=2026%20MC");

        var json = await RunAsync(context);

        Assert.Equal("rich", json.GetProperty("type").GetString());
        Assert.Equal("1.0", json.GetProperty("version").GetString());
        Assert.Equal("2026 MC", json.GetProperty("title").GetString());
        var html = json.GetProperty("html").GetString();
        Assert.Contains($"src=\"{SeriesUrl}?embed=1\" title=\"2026 MC\"", html);
        Assert.Contains("src=\"https://sailscores.example/embed.js\"", html);
        // WordPress only sizes the iframe when there's a link like this.
        Assert.Contains($"<blockquote class=\"wp-embedded-content\"><a href=\"{SeriesUrl}\">2026 MC</a></blockquote>", html);
    }

    [Fact]
    public async Task Request_UrlWithFilters_KeepsThemAndEmbedsOnce()
    {
        var url = "https://sailscores.example/LHYC/Series?season=current&embed=1&fleet=MC";

        var json = await RunAsync(MakeContext($"?url={Uri.EscapeDataString(url)}"));

        Assert.Contains("/LHYC/Series?season=current&amp;fleet=MC&amp;embed=1\"", json.GetProperty("html").GetString());
    }

    [Fact]
    public async Task Request_TitleWithHtml_IsEncoded()
    {
        var title = Uri.EscapeDataString("\"><script>alert(1)</script>");

        var json = await RunAsync(MakeContext($"?url={Uri.EscapeDataString(SeriesUrl)}&title={title}"));

        Assert.DoesNotContain("<script>alert", json.GetProperty("html").GetString());
    }

    [Theory]
    [InlineData("&maxwidth=500&maxheight=300", 500, 300)]
    [InlineData("&maxwidth=5000&maxheight=5000", 1000, 600)]
    [InlineData("&maxwidth=x&maxheight=-1", 1000, 600)]
    [InlineData("", 1000, 600)]
    public async Task Request_MaxSize_IsRespected(string query, int width, int height)
    {
        var json = await RunAsync(MakeContext($"?url={Uri.EscapeDataString(SeriesUrl)}{query}"));

        Assert.Equal(width, json.GetProperty("width").GetInt32());
        Assert.Equal(height, json.GetProperty("height").GetInt32());
        Assert.Contains($"height=\"{height}\"", json.GetProperty("html").GetString());
    }

    [Theory]
    [InlineData("?url=https%3A%2F%2Fevil.example%2FLHYC", true, true, 404)]
    [InlineData("?url=javascript%3Aalert(1)", true, true, 404)]
    [InlineData("?url=%2FLHYC", true, true, 404)]
    [InlineData("", true, true, 404)]
    [InlineData("?url=https%3A%2F%2Fsailscores.example%2FLHYC%2FSeries%2FCreate", false, true, 404)]
    [InlineData("?url=https%3A%2F%2Fsailscores.example%2Ferror%2F404", true, false, 404)]
    [InlineData("?url=https%3A%2F%2Fsailscores.example%2FLHYC&format=xml", true, true, 501)]
    public async Task Request_CannotEmbed_ReturnsErrorWithoutRunningThePage(
        string query, bool framable, bool clubPage, int status)
    {
        var context = MakeContext(query);
        var errorPages = new StatusCodePagesFeature();
        context.Features.Set<IStatusCodePagesFeature>(errorPages);

        var pageRan = await RunPipelineAsync(context, framable, clubPage);

        Assert.Equal(status, context.Response.StatusCode);
        Assert.False(pageRan);
        Assert.False(errorPages.Enabled);
    }

    [Fact]
    public async Task Request_NotForOEmbed_RunsThePage()
    {
        var context = MakeContext("?url=x");
        context.Request.Path = "/LHYC";

        Assert.True(await RunPipelineAsync(context, true, true));
        Assert.Equal("/LHYC", context.Request.Path);
    }

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(false, true, false)]
    [InlineData(true, false, false)]
    public void GetDiscoveryUri_OnlyForFramableClubPages(bool framable, bool clubPage, bool expected)
    {
        var context = MakeContext("?fleet=MC&embed=1");
        context.Request.Path = "/LHYC/Series";
        SetRoute(context, framable, clubPage);

        var uri = OEmbed.GetDiscoveryUri(context, MakeSettings(), "LHYC Series");

        Assert.Equal(expected
            ? "https://sailscores.example/oembed?url=https%3A%2F%2Fsailscores.example%2FLHYC%2FSeries%3Ffleet%3DMC&title=LHYC%20Series"
            : null, uri);
    }

    private static async Task<JsonElement> RunAsync(HttpContext context)
    {
        Assert.False(await RunPipelineAsync(context, true, true));
        Assert.Equal(200, context.Response.StatusCode);
        context.Response.Body.Position = 0;
        using var document = await JsonDocument.ParseAsync(context.Response.Body);
        return document.RootElement.Clone();
    }

    // Returns whether the page itself ran.
    private static async Task<bool> RunPipelineAsync(HttpContext context, bool framable, bool clubPage)
    {
        var pageRan = false;
        await OEmbed.RouteAsPage(context, routed =>
        {
            SetRoute(routed, framable, clubPage);
            return OEmbed.Respond(routed, _ =>
            {
                pageRan = true;
                return Task.CompletedTask;
            });
        });
        return pageRan;
    }

    private static void SetRoute(HttpContext context, bool framable, bool clubPage)
    {
        var metadata = framable
            ? new EndpointMetadataCollection(new AllowFramingAttribute())
            : new EndpointMetadataCollection();
        context.SetEndpoint(new Endpoint(null, metadata, "page"));
        if (clubPage)
        {
            context.Request.RouteValues["clubInitials"] = "LHYC";
        }
    }

    private static AppSettingsService MakeSettings() =>
        new(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string>()).Build());

    private static DefaultHttpContext MakeContext(string query)
    {
        var context = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection().AddSingleton(MakeSettings()).BuildServiceProvider()
        };
        context.Request.Method = "GET";
        context.Request.Scheme = "https";
        context.Request.Host = new HostString("sailscores.example");
        context.Request.Path = OEmbed.Path;
        context.Request.QueryString = new QueryString(query);
        context.Response.Body = new MemoryStream();
        return context;
    }
}
