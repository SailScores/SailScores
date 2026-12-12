using System.Collections.Generic;
using Microsoft.Extensions.Configuration;
using SailScores.Web.Services;
using Xunit;

namespace SailScores.Test.Unit.Web.Services;

public class BrowserAnalyticsServiceTests
{
    private const string ConnectionString =
        "InstrumentationKey=00000000-0000-0000-0000-000000000000;IngestionEndpoint=https://example.in.applicationinsights.azure.com/";

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("IngestionEndpoint=https://example.com/")]
    public void GetInitializationScript_NoUsableConnectionString_ReturnsEmpty(string connectionString)
    {
        var service = MakeService(connectionString);

        Assert.Equal(string.Empty, service.GetInitializationScript());
    }

    [Fact]
    public void GetInitializationScript_WithConnectionString_LoadsPinnedSdkWithIntegrity()
    {
        var script = MakeService(ConnectionString).GetInitializationScript();

        Assert.Contains("applicationinsights-web@3.4.5", script);
        Assert.Contains(BrowserAnalyticsService.SdkIntegrity, script);
        Assert.Contains("trackPageView", script);
        Assert.Contains("viewportWidth", script);
    }

    [Fact]
    public void GetInitializationScript_WithConnectionString_IncludesInstrumentationKey()
    {
        var script = MakeService(ConnectionString).GetInitializationScript();

        Assert.Contains("00000000-0000-0000-0000-000000000000", script);
    }

    [Fact]
    public void GetInitializationScript_ConnectionStringWithQuote_CannotBreakOutOfString()
    {
        var script = MakeService("InstrumentationKey=abc';alert(1);//").GetInitializationScript();

        Assert.DoesNotContain("';alert(1)", script);
    }

    private static BrowserAnalyticsService MakeService(string connectionString)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string>
            {
                ["ApplicationInsights:ConnectionString"] = connectionString
            })
            .Build();
        return new BrowserAnalyticsService(configuration);
    }
}
