using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using SailScores.Web.Framing;
using System.Diagnostics;
using System.Security.Claims;
using Xunit;

namespace SailScores.Test.Unit.Web.Framing;

public class EmbedModeTests
{
    [Theory]
    [InlineData("?embed=1", true, true)]
    [InlineData("?month=5&embed=1", true, true)]
    [InlineData("?embed=0", true, false)]
    [InlineData("", true, false)]
    [InlineData("?embed=1", false, false)]
    public void IsActive_QueryAndEndpoint_NeedsBoth(string query, bool framable, bool expected)
    {
        Assert.Equal(expected, EmbedMode.IsActive(MakeContext(query, framable)));
    }

    [Theory]
    [InlineData("?embed=1", true)]
    [InlineData("?month=5", false)]
    [InlineData(null, false)]
    public void IsActive_ErrorPageForMissingPage_UsesTheMissingPagesQuery(string originalQuery, bool expected)
    {
        var context = MakeContext("");
        context.Features.Set<IStatusCodeReExecuteFeature>(
            new StatusCodeReExecuteFeature { OriginalPath = "/LHYC/2019/none", OriginalQueryString = originalQuery });

        Assert.Equal(expected, EmbedMode.IsActive(context));
    }

    [Theory]
    [InlineData("?embed=1", true, false)]
    [InlineData("", true, true)]
    [InlineData("?embed=1", false, true)]
    public void ShowAsPublic_SignedInVisitor_IsAnonymousOnlyInEmbeds(string query, bool framable, bool signedIn)
    {
        var context = MakeContext(query, framable);
        context.User = new ClaimsPrincipal(new ClaimsIdentity("Test"));

        EmbedMode.ShowAsPublic(context);

        Assert.Equal(signedIn, context.User.Identity!.IsAuthenticated);
    }

    [Theory]
    [InlineData("https://x.test/LHYC", "https://x.test/LHYC")]
    [InlineData("https://x.test/LHYC?embed=1", "https://x.test/LHYC")]
    [InlineData("https://x.test/LHYC?a=1&embed=1&b=%20", "https://x.test/LHYC?a=1&b=%20")]
    [InlineData("https://x.test/LHYC?embedded=1", "https://x.test/LHYC?embedded=1")]
    public void RemoveFrom_Uri_DropsOnlyEmbed(string uri, string expected)
    {
        Assert.Equal(expected, EmbedMode.RemoveFrom(uri));
    }

    [Theory]
    [InlineData("?embed=1", 302, "/LHYC/Race/2026", "/LHYC/Race/2026?embed=1")]
    [InlineData("?embed=1", 302, "/LHYC/Race/2026?month=5", "/LHYC/Race/2026?month=5&embed=1")]
    [InlineData("?embed=1", 302, "https://other.test/", "https://other.test/")]
    [InlineData("?embed=1", 302, "//other.test/", "//other.test/")]
    [InlineData("", 302, "/LHYC/Race/2026", "/LHYC/Race/2026")]
    public void KeepOnRedirect_Location_KeepsEmbedOnThisSite(string query, int status, string location, string expected)
    {
        var context = MakeContext(query);
        context.Response.StatusCode = status;
        context.Response.Headers.Location = location;

        EmbedMode.KeepOnRedirect(context);

        Assert.Equal(expected, context.Response.Headers.Location.ToString());
    }

    [Theory]
    [InlineData("?embed=1", "https://club.test/results?x=1", true, "club.test")]
    [InlineData("?embed=1", "https://sailscores.test/LHYC", true, null)]
    [InlineData("?embed=1", null, true, null)]
    [InlineData("", "https://club.test/", null, null)]
    public void TagActivity_Request_RecordsEmbedAndOtherSitesHost(string query, string referrer, object embed, string host)
    {
        using var activity = new Activity("request");
        var context = MakeContext(query);
        context.Request.Host = new HostString("sailscores.test");
        context.Request.Headers.Referer = referrer;
        context.Features.Set<IHttpActivityFeature>(new ActivityFeature { Activity = activity });

        EmbedMode.TagActivity(context);

        Assert.Equal(embed, activity.GetTagItem(EmbedMode.ActivityTag));
        Assert.Equal(host, activity.GetTagItem(EmbedMode.ActivityHostTag));
    }

    private static DefaultHttpContext MakeContext(string query, bool framable = true)
    {
        var context = new DefaultHttpContext();
        context.Request.QueryString = new QueryString(query);
        context.SetEndpoint(new Endpoint(null,
            framable ? new EndpointMetadataCollection(new AllowFramingAttribute()) : new EndpointMetadataCollection(),
            "page"));
        return context;
    }

    private sealed class ActivityFeature : IHttpActivityFeature
    {
        public Activity Activity { get; set; }
    }
}
