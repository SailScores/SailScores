using Microsoft.Playwright;
using SailScores.Test.Playwright.Utilities;
using System;
using System.Collections.Generic;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Xunit;

namespace SailScores.Test.Playwright;

/// <summary>
/// Shows SailScores pages in an iframe on a made-up club website, to check that browsers show
/// the public results pages and refuse the others. The club site doesn't exist: Playwright
/// answers requests for its address, so the browser sees two unrelated sites.
/// </summary>
[Trait("Read Only", "True")]
[Collection("Playwright collection")]
public class FramingTests
{
    private const string ClubSiteUrl = "https://club-site.example/results";

    private readonly SailScoresTestConfig configuration;
    private readonly IBrowser browser;

    private readonly IPlaywright playwright;

    public FramingTests(PlaywrightFixture fixture)
    {
        playwright = fixture.Playwright;
        configuration = fixture.Configuration;
        browser = fixture.Browser;
    }

    [Theory]
    [InlineData("LHYC")]
    [InlineData("LHYC/Series")]
    [InlineData("LHYC/Race")]
    [InlineData("LHYC/Regatta")]
    [InlineData("LHYC/Competitor")]
    [InlineData("LHYC/2019/MC Season Champ")]
    [InlineData("LHYC/Regatta/2019/DieHard")]
    public async Task ClubSite_FramesPublicPage_PageIsShown(string path)
    {
        await using var context = await NewContextAsync();
        var frame = await FrameOnClubSiteAsync(context, SailScoresUrl(path));

        await AssertShownAsync(frame);
    }

    [Theory]
    [InlineData("LHYC/2019/MC Season Champ", "/Race/Details/")]
    [InlineData("LHYC/2019/MC Season Champ", "/Competitor/")]
    public async Task ClubSite_LinkFollowedFromFramedSeries_PageIsShown(string path, string linkPart)
    {
        await using var context = await NewContextAsync();
        var frame = await FrameOnClubSiteAsync(context, SailScoresUrl(path));

        await FollowLinkAsync(frame, linkPart);

        await AssertShownAsync(frame);
    }

    [Theory]
    [InlineData("/RaceSet/Board/")]
    [InlineData("/RaceSet/Details/")]
    public async Task ClubSite_HeatLinkFollowedFromFramedSeries_PageIsShown(string linkPart)
    {
        await using var context = await NewContextAsync();
        var url = SailScoresUrl(configuration.HeatSeriesPath);
        var response = await context.APIRequest.GetAsync(url);
        Assert.SkipUnless(response.Ok, $"No heats series at {url}: set HeatSeriesPath to one in this database.");
        var frame = await FrameOnClubSiteAsync(context, url);

        await FollowLinkAsync(frame, linkPart);

        await AssertShownAsync(frame);
    }

    [Theory]
    [InlineData("Account/Login")]
    [InlineData("LHYC/Admin")]
    [InlineData("LHYC/Race/Create")]
    public async Task ClubSite_FramesPrivatePage_BrowserRefuses(string path)
    {
        await using var context = await NewContextAsync();
        string? failure = null;
        context.RequestFailed += (_, request) =>
        {
            if (request.IsNavigationRequest)
            {
                failure = request.Failure;
            }
        };

        var frame = await FrameOnClubSiteAsync(context, SailScoresUrl(path));

        // This error means the page's headers refused the frame. A frame can fail to load for
        // other reasons, which would prove nothing.
        Assert.Equal("net::ERR_BLOCKED_BY_RESPONSE", failure);
        Assert.StartsWith("chrome-error://", frame.Url);
    }

    [Fact]
    public async Task EmbeddedSeries_ShowsNoNavbarAndFitsItsHeight()
    {
        await using var context = await NewContextAsync();
        var frame = await FrameOnClubSiteAsync(context, SailScoresUrl("LHYC/2019/MC Season Champ?embed=1"));

        await AssertEmbeddedAsync(frame);
        await AssertFrameFitsAsync(frame);
    }

    [Theory]
    [InlineData("LHYC/2019/MC Season Champ?embed=1", "/Race/Details/")]
    [InlineData("LHYC/2019/MC Season Champ?embed=1", "/Competitor/")]
    [InlineData("LHYC/Series?embed=1", "/LHYC/2019/")]
    [InlineData("LHYC/Regatta?embed=1", "/Regatta/2019/")]
    public async Task EmbeddedPage_LinkFollowed_StaysEmbedded(string path, string linkPart)
    {
        await using var context = await NewContextAsync();
        var frame = await FrameOnClubSiteAsync(context, SailScoresUrl(path));

        await FollowLinkAsync(frame, linkPart);

        await AssertEmbeddedAsync(frame);
        await AssertFrameFitsAsync(frame);
    }

    // A scrollbar narrows the page, which changes its height, which changes the iframe's height:
    // that once went back and forth without end.
    [Theory]
    [InlineData("LHYC?embed=1", false)]
    [InlineData("LHYC/Series?embed=1", false)]
    [InlineData("LHYC/Regatta/2019/DieHard?embed=1", true)]
    [InlineData("LHYC/2019/MC Season Champ?embed=1", true)]
    public async Task EmbeddedPage_BrowserWithScrollbars_FrameSettles(string path, bool hasWideTable)
    {
        // Headless browsers hide scrollbars unless told otherwise.
        await using var scrollbarBrowser = await playwright.Chromium.LaunchAsync(new()
        {
            Headless = configuration.Headless,
            IgnoreDefaultArgs = ["--hide-scrollbars"],
        });
        await using var context = await NewContextAsync(scrollbarBrowser);
        var frame = await FrameOnClubSiteAsync(context, SailScoresUrl(path), width: 358);
        await AssertFrameFitsAsync(frame);
        await frame.WaitForFunctionAsync("() => window.innerWidth === document.documentElement.clientWidth");
        await frame.WaitForTimeoutAsync(1000);
        if (!hasWideTable)
        {
            Assert.True(await frame.EvaluateAsync<bool>("() => window.innerHeight === document.documentElement.clientHeight"),
                "The page has a sideways scrollbar.");
        }

        var resizes = await frame.EvaluateAsync<int>("""
            () => new Promise(resolve => {
                let count = 0;
                window.addEventListener("resize", () => count++);
                setTimeout(() => resolve(count), 1000);
            })
            """);

        Assert.Equal(0, resizes);
    }

    // When the club's own styles limit the iframe's height, the page scrolls inside it.
    [Fact]
    public async Task EmbeddedPage_ClubSiteLimitsHeight_CanScroll()
    {
        await using var context = await NewContextAsync();
        var frame = await FrameOnClubSiteAsync(context, SailScoresUrl("LHYC/2019/MC Season Champ?embed=1"),
            "style=\"max-height:500px\"");
        await frame.WaitForFunctionAsync("() => window.innerHeight === 500");
        await frame.WaitForTimeoutAsync(500);

        Assert.NotEqual("hidden", await frame.EvaluateAsync<string>(
            "() => getComputedStyle(document.documentElement).overflowY"));
    }

    [Fact]
    public async Task EmbeddedSeriesList_OlderSeason_OpensWhenClicked()
    {
        await using var context = await NewContextAsync();
        var frame = await FrameOnClubSiteAsync(context, SailScoresUrl("LHYC/Series?embed=1"));
        var olderSeries = frame.Locator("a[href*='/LHYC/2019/' i]").First;

        // Only the current season starts open.
        await Assertions.Expect(frame.Locator("details.series-season[open]")).ToHaveCountAsync(1);
        await Assertions.Expect(olderSeries).ToBeHiddenAsync();
        await AssertFrameFitsAsync(frame);

        await frame.Locator("summary", new() { HasText = "2019" }).ClickAsync();
        await Assertions.Expect(olderSeries).ToBeVisibleAsync();
        await AssertFrameFitsAsync(frame);

        // Sorting builds the list again.
        await frame.Locator("#sort-order").SelectOptionAsync("startdate");
        await Assertions.Expect(olderSeries).ToBeVisibleAsync();
    }

    [Fact]
    public async Task EmbeddedRaceList_RedirectsToSeason_StaysEmbedded()
    {
        await using var context = await NewContextAsync();
        var frame = await FrameOnClubSiteAsync(context, SailScoresUrl("LHYC/Race?embed=1"));

        Assert.Matches("/LHYC/Race/[0-9]+", frame.Url);
        await AssertEmbeddedAsync(frame);
    }

    [Theory]
    [InlineData("LHYC/2019/MC Season Champ")]
    [InlineData("LHYC/Series?season=current&fleet=MC")]
    public async Task EmbeddedPage_SailScoresLink_OpensSamePageInFull(string path)
    {
        await using var context = await NewContextAsync();
        var embedUrl = SailScoresUrl(path + (path.Contains('?') ? "&" : "?") + "embed=1");
        var frame = await FrameOnClubSiteAsync(context, embedUrl);

        var tab = await context.RunAndWaitForPageAsync(() => frame.Locator("header a[target=_blank]").ClickAsync());

        Assert.Equal(SailScoresUrl(path), tab.Url);
        await Assertions.Expect(tab.Locator("nav.navbar").First).ToBeVisibleAsync();
        await AssertEmbeddedAsync(frame);
    }

    // WordPress shows pasted links in a sandboxed frame, where cookies and storage throw and
    // SailScores' own fonts and chart data count as another site's.
    [Theory]
    [InlineData("LHYC/Series?embed=1")]
    [InlineData("LHYC/Competitor?embed=1")]
    [InlineData("LHYC/2019/MC Season Champ?embed=1", "#chart circle", "/series/chart", "/fonts/")]
    public async Task EmbeddedPage_SandboxedFrame_HasNoErrors(
        string path, string? drawn = null, params string[] loaded)
    {
        await using var context = await NewContextAsync();
        var errors = new List<string>();
        context.WebError += (_, error) => errors.Add(error.Error);
        context.RequestFailed += (_, request) => errors.Add($"{request.Url}: {request.Failure}");
        var finished = new List<string>();
        context.RequestFinished += (_, request) => finished.Add(request.Url);

        var frame = await FrameOnClubSiteAsync(context, SailScoresUrl(path), "sandbox=\"allow-scripts\"");

        await AssertEmbeddedAsync(frame);
        await AssertFrameFitsAsync(frame);
        if (drawn != null)
        {
            await Assertions.Expect(frame.Locator(drawn).First).ToBeAttachedAsync();
        }
        Assert.Empty(errors);
        Assert.All(loaded, part => Assert.Contains(finished, url => url.Contains(part, StringComparison.OrdinalIgnoreCase)));
    }

    [Fact]
    public async Task EmbeddedCompetitor_SandboxedFrame_LoadsCharts()
    {
        await using var context = await NewContextAsync();
        var frame = await FrameOnClubSiteAsync(
            context, SailScoresUrl("LHYC/2019/MC Season Champ?embed=1"), "sandbox=\"allow-scripts\"");
        var failures = new List<string>();
        context.RequestFailed += (_, request) => failures.Add($"{request.Url}: {request.Failure}");

        var chart = frame.Page.WaitForResponseAsync(r => r.Url.Contains("/competitor/chart?"));
        var wind = frame.Page.WaitForResponseAsync(r => r.Url.Contains("/Competitor/WindStats?"));
        await FollowLinkAsync(frame, "/Competitor/");
        await chart;
        await wind;

        await Assertions.Expect(frame.Locator(".season-chart circle, .season-chart rect").First).ToBeAttachedAsync();
        Assert.DoesNotContain(failures, f => f.Contains("/competitor/", StringComparison.OrdinalIgnoreCase));
    }

    // Makes the same requests as fleetBoard.ts, whose refresh timer is too slow to wait for.
    [Fact]
    public async Task EmbeddedFleetBoard_SandboxedFrame_CanRefresh()
    {
        await using var context = await NewContextAsync();
        var url = SailScoresUrl(configuration.HeatSeriesPath);
        var response = await context.APIRequest.GetAsync(url);
        Assert.SkipUnless(response.Ok, $"No heats series at {url}: set HeatSeriesPath to one in this database.");
        var frame = await FrameOnClubSiteAsync(context, url + "?embed=1", "sandbox=\"allow-scripts\"");
        await FollowLinkAsync(frame, "/RaceSet/Board/");
        await AssertEmbeddedAsync(frame);

        var result = await frame.Locator("[data-content-url]").EvaluateAsync<string>(
            @"async board => {
                const url = board.dataset.contentUrl;
                const first = await fetch(url, { cache: 'no-cache', credentials: 'same-origin' });
                const etag = first.headers.get('ETag');
                const second = await fetch(url, {
                    headers: { 'If-None-Match': etag }, cache: 'no-cache', credentials: 'same-origin'
                });
                return `${first.status} ${etag === board.dataset.etag} ${second.status}`;
            }");

        Assert.Equal("200 True 304", result, ignoreCase: true);
    }

    // Copies the code from the Share menu's dialog and pastes it into the club's page.
    [Theory]
    [InlineData("page", "", "/LHYC/2019/MC")]
    [InlineData("list", "MC", "/LHYC/Series?season=current&fleet=MC&show=noregattas&embed=1")]
    public async Task EmbedDialog_CodePastedOnClubSite_ShowsResults(string show, string fleet, string expectedUrl)
    {
        await using var context = await NewContextAsync();
        var page = await context.NewPageAsync();
        await page.GotoAsync(SailScoresUrl("LHYC/2019/MC Season Champ"));
        await page.Locator(".series-share [data-bs-toggle=dropdown]").ClickAsync();
        await page.Locator("[data-bs-target='#embed-dialog']").ClickAsync();
        await page.Locator("#embed-show").SelectOptionAsync(show);
        if (show == "list")
        {
            await page.Locator("#embed-fleet").SelectOptionAsync(fleet);
            await page.Locator("#embed-filter").SelectOptionAsync("noregattas");
        }
        await page.Locator("#embed-colors").SelectOptionAsync("dark");
        await Assertions.Expect(page.FrameLocator("[data-embed-preview]").GetByText("View on SailScores")).ToBeVisibleAsync();
        var code = await page.Locator("#embed-code").InputValueAsync();

        Assert.Contains("color-scheme:dark", code);
        var frame = await OpenClubSiteAsync(context, code);
        Assert.Contains(expectedUrl, frame.Url);
        await AssertEmbeddedAsync(frame);
        await AssertFrameFitsAsync(frame);
        if (show == "list")
        {
            await FollowLinkAsync(frame, "/LHYC/20");
            await AssertEmbeddedAsync(frame);
        }
    }

    [Fact]
    public async Task EmbedDialog_RegattaCodePastedOnClubSite_ShowsRegatta()
    {
        await using var context = await NewContextAsync();
        var page = await context.NewPageAsync();
        await page.GotoAsync(SailScoresUrl("LHYC/Regatta/2019/DieHard"));
        await page.Locator(".series-share [data-bs-toggle=dropdown]").ClickAsync();
        await page.Locator("[data-bs-target='#embed-dialog']").ClickAsync();
        await Assertions.Expect(page.FrameLocator("[data-embed-preview]").GetByText("View on SailScores")).ToBeVisibleAsync();
        await Assertions.Expect(page.Locator("#embed-show")).ToHaveCountAsync(0);

        var code = await page.Locator("#embed-code").InputValueAsync();
        Assert.Contains("title=\"Lake Harriet Yacht Club 2019 Die Hard\"", code);

        var frame = await OpenClubSiteAsync(context, code);

        Assert.Contains("/LHYC/Regatta/2019/DieHard?embed=1", frame.Url);
        await AssertEmbeddedAsync(frame);
        await AssertFrameFitsAsync(frame);
        await Assertions.Expect(frame.Locator("[data-bs-target='#embed-dialog']")).ToHaveCountAsync(0);
    }

    // WordPress themes limit each block's width and center it with automatic margins, which
    // only work on block elements.
    [Fact]
    public async Task EmbedDialog_CodePastedInCenteredColumn_LinesUpWithText()
    {
        await using var context = await NewContextAsync();
        var page = await OpenEmbedDialogAsync(context);
        var code = await page.Locator("#embed-code").InputValueAsync();

        var frame = await OpenClubSiteAsync(context, $$"""
            <style>.content > * { max-width: 640px; margin-left: auto !important; margin-right: auto !important }</style>
            <div class="content"><p>Our results:</p>{{code}}</div>
            """);

        var offset = await frame.ParentFrame!.EvaluateAsync<double>(
            @"() => document.querySelector('.content iframe').getBoundingClientRect().left
                - document.querySelector('.content p').getBoundingClientRect().left");
        Assert.Equal(0, offset, 1.0);
    }

    [Fact]
    public async Task EmbedDialog_WideResultsLink_OpensTipsInFaq()
    {
        await using var context = await NewContextAsync();
        var page = await OpenEmbedDialogAsync(context);

        var faq = await context.RunAndWaitForPageAsync(
            () => page.GetByRole(AriaRole.Link, new() { Name = "Tips for wide results" }).ClickAsync());

        // The answer starts closed: the link has to open it.
        await Assertions.Expect(faq.Locator("#wide-results")).ToBeInViewportAsync();
    }

    // What WordPress does with a pasted link, following its wp-embed.js and embed.php: finds
    // oEmbed from the page, and shows the iframe sandboxed, with a secret that its script checks.
    [Theory]
    [InlineData("LHYC/2019/MC Season Champ", 1000, "/Race/Details/")]
    [InlineData("LHYC", null, "/LHYC/Series")]
    public async Task WordPressPastedLink_EmbedsSizesAndOpensInFull(string path, int? expectedHeight, string linkPart)
    {
        await using var context = await NewContextAsync();
        var source = await (await context.APIRequest.GetAsync(SailScoresUrl(path))).TextAsync();
        var tag = Regex.Match(source, "<link[^>]*application/json\\+oembed[^>]*>").Value;
        var oEmbedUrl = WebUtility.HtmlDecode(Regex.Match(tag, "href=\"?([^\" >]+)").Groups[1].Value);
        var response = await context.APIRequest.GetAsync(oEmbedUrl);
        Assert.True(response.Ok, $"{oEmbedUrl}: {response.Status}");
        var html = (await response.JsonAsync())!.Value.GetProperty("html").GetString()!;
        Assert.Contains("<blockquote class=\"wp-embedded-content\">", html);
        var src = WebUtility.HtmlDecode(Regex.Match(html, "<iframe src=\"([^\"]+)\"").Groups[1].Value);

        var frame = await OpenClubSiteAsync(context, $$"""
            <iframe sandbox="allow-scripts" width="640" height="600" src="{{src}}#?secret=abc123"></iframe>
            <script>
                const frame = document.querySelector("iframe");
                window.addEventListener("message", e => {
                    if (e.source !== frame.contentWindow || e.data.secret !== "abc123") return;
                    if (e.data.message === "height") frame.height = Math.min(Math.max(e.data.value, 200), 1000);
                    if (e.data.message === "link" && new URL(e.data.value).host === new URL(frame.src).host
                        && document.activeElement === frame) location.href = e.data.value;
                });
                frame.contentWindow.postMessage({ message: "ready", secret: "abc123" }, "*");
            </script>
            """);

        await AssertEmbeddedAsync(frame);
        if (expectedHeight != null)
        {
            await frame.WaitForFunctionAsync($"() => window.innerHeight === {expectedHeight}");
        }
        else
        {
            await AssertFrameFitsAsync(frame);
        }

        // The secret is only in the first page's address.
        await FollowLinkAsync(frame, linkPart);
        await AssertEmbeddedAsync(frame);
        var fullPage = frame.Url.Replace("?embed=1", "");
        await frame.Locator("header a[target=_blank]").ClickAsync();
        await frame.Page.WaitForURLAsync(fullPage);
    }

    private async Task<IBrowserContext> NewContextAsync(IBrowser? otherBrowser = null)
    {
        var context = await (otherBrowser ?? browser).NewContextAsync(new() { IgnoreHTTPSErrors = true });
        context.SetDefaultTimeout(15000);
        // Browsers stop public sites from reaching localhost unless they have this permission,
        // which only https sites can be given.
        await context.GrantPermissionsAsync(["local-network-access"]);
        return context;
    }

    private string SailScoresUrl(string path) =>
        new Uri(new Uri(configuration.BaseUrl), path).AbsoluteUri;

    // The club's page has a SailScores iframe and the embed.js script beside it.
    private Task<IFrame> FrameOnClubSiteAsync(IBrowserContext context, string url, string attributes = "", int width = 1000) =>
        OpenClubSiteAsync(context,
            $"<iframe src=\"{url}\" width=\"{width}\" height=\"600\" {attributes}></iframe>"
            + $"<script async src=\"{SailScoresUrl("embed.js")}\"></script>");

    private static async Task<IFrame> OpenClubSiteAsync(IBrowserContext context, string embedCode)
    {
        var page = await context.NewPageAsync();
        await page.RouteAsync(ClubSiteUrl, route => route.FulfillAsync(new()
        {
            ContentType = "text/html",
            Body = $"<h1>Example Sailing Club</h1>{embedCode}",
        }));
        // Waits for the frame's own load too.
        await page.GotoAsync(ClubSiteUrl);
        var iframe = await page.QuerySelectorAsync("iframe");
        return (await iframe!.ContentFrameAsync())!;
    }

    private async Task<IPage> OpenEmbedDialogAsync(IBrowserContext context)
    {
        var page = await context.NewPageAsync();
        await page.GotoAsync(SailScoresUrl("LHYC/2019/MC Season Champ"));
        await page.Locator(".series-share [data-bs-toggle=dropdown]").ClickAsync();
        await page.Locator("[data-bs-target='#embed-dialog']").ClickAsync();
        await Assertions.Expect(page.Locator("#embed-code")).ToBeVisibleAsync();
        return page;
    }

    private static async Task FollowLinkAsync(IFrame frame, string linkPart)
    {
        // A scripted click, as some links are off screen.
        var link = frame.Locator($"a[href*='{linkPart}' i]").First;
        await link.EvaluateAsync("a => a.click()");
        await frame.WaitForURLAsync(u => u.Contains(linkPart, StringComparison.OrdinalIgnoreCase)
            || u.StartsWith("chrome-error://", StringComparison.Ordinal));
    }

    private async Task AssertEmbeddedAsync(IFrame frame)
    {
        await AssertShownAsync(frame);
        Assert.Contains("embed=1", frame.Url);
        await Assertions.Expect(frame.Locator("nav.navbar")).ToHaveCountAsync(0);
        await Assertions.Expect(frame.Locator("footer")).ToHaveCountAsync(0);
        await Assertions.Expect(frame.GetByText("View on SailScores")).ToBeVisibleAsync();
    }

    // embed.js made the iframe as tall as its page.
    private static async Task AssertFrameFitsAsync(IFrame frame)
    {
        await frame.WaitForFunctionAsync(
            "() => window.innerHeight !== 600 && Math.abs(document.documentElement.clientHeight - document.body.getBoundingClientRect().height) <= 2");
    }

    private async Task AssertShownAsync(IFrame frame)
    {
        Assert.StartsWith(configuration.BaseUrl, frame.Url);
        await Assertions.Expect(frame.Locator("main")).ToBeVisibleAsync();
    }
}
