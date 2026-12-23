using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.MicrosoftAccount;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SailScores.Web.Authorization;
using System;
using System.Threading.Tasks;
using Xunit;

namespace SailScores.Test.Unit.Web.Authorization;

public class ExternalLoginFailureHandlerTests
{
    private readonly AuthenticationScheme _scheme = new(
        MicrosoftAccountDefaults.AuthenticationScheme,
        MicrosoftAccountDefaults.DisplayName,
        typeof(MicrosoftAccountHandler));

    private readonly Mock<ITempDataProvider> _tempDataProvider = new();
    private readonly DefaultHttpContext _httpContext;
    private readonly TempDataDictionary _tempData;

    public ExternalLoginFailureHandlerTests()
    {
        _httpContext = new DefaultHttpContext();
        _tempData = new TempDataDictionary(_httpContext, _tempDataProvider.Object);
        var tempDataFactory = new Mock<ITempDataDictionaryFactory>();
        tempDataFactory.Setup(f => f.GetTempData(_httpContext)).Returns(_tempData);
        _httpContext.RequestServices = new ServiceCollection()
            .AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance)
            .AddSingleton(tempDataFactory.Object)
            .BuildServiceProvider();
    }

    [Fact]
    public async Task OnRemoteFailure_InvalidState_RedirectsToLoginWithMessage()
    {
        var context = new RemoteFailureContext(_httpContext, _scheme, new MicrosoftAccountOptions(),
            new AuthenticationFailureException("The oauth state was missing or invalid."));

        await ExternalLoginFailureHandler.OnRemoteFailure(context);

        Assert.True(context.Result.Handled);
        Assert.Equal(StatusCodes.Status302Found, _httpContext.Response.StatusCode);
        Assert.Equal(ExternalLoginFailureHandler.LoginPath, _httpContext.Response.Headers.Location.ToString());
        Assert.Equal("Sign-in with Microsoft didn't finish. Please try again.",
            _tempData[ExternalLoginFailureHandler.ErrorMessageKey]);
        _tempDataProvider.Verify(p => p.SaveTempData(_httpContext, It.IsAny<System.Collections.Generic.IDictionary<string, object>>()));
    }

    [Fact]
    public async Task OnRemoteFailure_NoFailureException_StillRedirects()
    {
        var context = new RemoteFailureContext(_httpContext, _scheme, new MicrosoftAccountOptions(), null);

        await ExternalLoginFailureHandler.OnRemoteFailure(context);

        Assert.True(context.Result.Handled);
        Assert.Equal(ExternalLoginFailureHandler.LoginPath, _httpContext.Response.Headers.Location.ToString());
    }

    [Fact]
    public async Task OnAccessDenied_UserCancelled_RedirectsToLoginWithCancelledMessage()
    {
        var context = new AccessDeniedContext(_httpContext, _scheme, new MicrosoftAccountOptions());

        await ExternalLoginFailureHandler.OnAccessDenied(context);

        Assert.True(context.Result.Handled);
        Assert.Equal(ExternalLoginFailureHandler.LoginPath, _httpContext.Response.Headers.Location.ToString());
        Assert.Equal("Sign-in with Microsoft was cancelled.",
            _tempData[ExternalLoginFailureHandler.ErrorMessageKey]);
    }

    [Fact]
    public void Attach_ProviderOptions_SetsFailureAndAccessDeniedEvents()
    {
        var options = new MicrosoftAccountOptions();

        ExternalLoginFailureHandler.Attach(options);

        Assert.Equal(ExternalLoginFailureHandler.OnRemoteFailure, options.Events.OnRemoteFailure);
        Assert.Equal(ExternalLoginFailureHandler.OnAccessDenied, options.Events.OnAccessDenied);
    }

    [Fact]
    public void Attach_NullOptions_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => ExternalLoginFailureHandler.Attach(null));
    }
}
