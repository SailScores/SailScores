using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;
using Moq;
using SailScores.Identity.Entities;
using SailScores.Web.Controllers;
using SailScores.Web.Models.AccountViewModels;
using SailScores.Web.Services;
using SailScores.Web.Services.Interfaces;
using Xunit;
using SignInResult = Microsoft.AspNetCore.Identity.SignInResult;
using IAuthorizationService = SailScores.Web.Services.Interfaces.IAuthorizationService;

namespace SailScores.Test.Unit.Web.Controllers;

public class AccountControllerTests
{
    [Fact]
    public async Task Register_TurnstileInvalid_ReturnsViewAndDoesNotCreateUser()
    {
        var userManagerMock = CreateUserManagerMock();
        var signInManagerMock = CreateSignInManagerMock(userManagerMock);
        var emailSenderMock = new Mock<IEmailSender>();
        var authServiceMock = new Mock<IAuthorizationService>();
        var turnstileServiceMock = new Mock<ITurnstileService>();
        turnstileServiceMock
            .Setup(s => s.VerifyAsync(
                "bad-token",
                It.IsAny<IPAddress>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        var configuration = new ConfigurationBuilder().Build();
        var redirectHelperMock = new Mock<IRedirectHelper>();
        var controller = new AccountController(
            userManagerMock.Object,
            signInManagerMock.Object,
            emailSenderMock.Object,
            authServiceMock.Object,
            Mock.Of<ILogger<AccountController>>(),
            turnstileServiceMock.Object,
            new AppSettingsService(configuration),
            redirectHelperMock.Object);

        SetHttpContext(controller, "bad-token");

        var model = new RegisterViewModel
        {
            Email = "newuser@example.com",
            FirstName = "New",
            LastName = "User",
            Password = "Password1!",
            ConfirmPassword = "Password1!"
        };

        var result = await controller.Register(model);

        var viewResult = Assert.IsType<ViewResult>(result);
        Assert.Equal(model, viewResult.Model);
        Assert.Contains(
            controller.ModelState,
            entry => entry.Value.Errors.Any(
                e => e.ErrorMessage == "Please complete the captcha challenge."));
        userManagerMock.Verify(
            m => m.CreateAsync(It.IsAny<ApplicationUser>(), It.IsAny<string>()),
            Times.Never);
        emailSenderMock.Verify(
            m => m.SendEmailAsync(
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<string>()),
            Times.Never);
    }

    [Fact]
    public async Task Register_TurnstileValid_CallsCreateUser()
    {
        var userManagerMock = CreateUserManagerMock();
        userManagerMock
            .Setup(m => m.CreateAsync(It.IsAny<ApplicationUser>(), "Password1!"))
            .ReturnsAsync(IdentityResult.Failed(
                new IdentityError { Description = "creation failed" }));

        var signInManagerMock = CreateSignInManagerMock(userManagerMock);
        var turnstileServiceMock = new Mock<ITurnstileService>();
        turnstileServiceMock
            .Setup(s => s.VerifyAsync(
                "good-token",
                It.IsAny<IPAddress>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var configuration = new ConfigurationBuilder().Build();
        var redirectHelperMock = new Mock<IRedirectHelper>();
        var controller = new AccountController(
            userManagerMock.Object,
            signInManagerMock.Object,
            new Mock<IEmailSender>().Object,
            new Mock<IAuthorizationService>().Object,
            Mock.Of<ILogger<AccountController>>(),
            turnstileServiceMock.Object,
            new AppSettingsService(configuration),
            redirectHelperMock.Object);

        SetHttpContext(controller, "good-token");

        var model = new RegisterViewModel
        {
            Email = "newuser@example.com",
            FirstName = "New",
            LastName = "User",
            Password = "Password1!",
            ConfirmPassword = "Password1!"
        };

        var result = await controller.Register(model);

        Assert.IsType<ViewResult>(result);
        userManagerMock.Verify(
            m => m.CreateAsync(It.IsAny<ApplicationUser>(), "Password1!"),
            Times.Once);
    }

    // ── External sign-in: link to an existing account before creating one ──

    private const string Provider = "Google";
    private const string ProviderKey = "google-key-1";
    private const string ProviderEmail = "sailor@gmail.com";

    [Fact]
    public async Task ExternalLoginCallback_NotLinkedAndNoAccountForEmail_RedirectsToLinkPage()
    {
        var f = new ExternalFixture();
        f.SignInManager
            .Setup(m => m.ExternalLoginSignInAsync(Provider, ProviderKey, false, true))
            .ReturnsAsync(SignInResult.Failed);

        var result = await f.Controller.ExternalLoginCallback("/abc");

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AccountController.ExternalLoginLink), redirect.ActionName);
        Assert.Equal("/abc", redirect.RouteValues["returnUrl"]);
        f.UserManager.Verify(
            m => m.CreateAsync(It.IsAny<ApplicationUser>()), Times.Never);
    }

    [Fact]
    public async Task ExternalLoginCallback_NotLinkedAndEmailMatchesAccount_RedirectsToLinkPageWithoutLinking()
    {
        var f = new ExternalFixture();
        f.AddUser(ProviderEmail, password: "Password1!");
        f.SignInManager
            .Setup(m => m.ExternalLoginSignInAsync(Provider, ProviderKey, false, true))
            .ReturnsAsync(SignInResult.Failed);

        var result = await f.Controller.ExternalLoginCallback();

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AccountController.ExternalLoginLink), redirect.ActionName);
        f.UserManager.Verify(
            m => m.AddLoginAsync(It.IsAny<ApplicationUser>(), It.IsAny<UserLoginInfo>()),
            Times.Never);
        f.SignInManager.Verify(
            m => m.SignInAsync(It.IsAny<ApplicationUser>(), It.IsAny<bool>(), It.IsAny<string>()),
            Times.Never);
    }

    [Fact]
    public async Task ExternalLoginLink_Get_ProviderEmailOnPasswordAccount_SaysAccountExists()
    {
        var f = new ExternalFixture();
        f.AddUser(ProviderEmail, password: "Password1!");

        var result = await f.Controller.ExternalLoginLink();

        var view = Assert.IsType<ViewResult>(result);
        var model = Assert.IsType<ExternalLoginLinkViewModel>(view.Model);
        Assert.True(model.AccountExists);
        Assert.Empty(model.ExistingAccountProviders);
    }

    [Fact]
    public async Task ExternalLoginCallback_LinkedAccountHasNames_KeepsSailScoresNames()
    {
        var f = new ExternalFixture(givenName: "Bobby", surname: "Provider");
        var user = f.AddLinkedUser(firstName: "Robert", lastName: "Sailor");

        await f.Controller.ExternalLoginCallback();

        Assert.Equal("Robert", user.FirstName);
        Assert.Equal("Sailor", user.LastName);
    }

    [Fact]
    public async Task ExternalLoginCallback_LinkedAccountMissingName_FillsItFromProvider()
    {
        var f = new ExternalFixture(givenName: "Bobby", surname: "Provider");
        var user = f.AddLinkedUser(firstName: "Robert", lastName: "");

        await f.Controller.ExternalLoginCallback();

        Assert.Equal("Robert", user.FirstName);
        Assert.Equal("Provider", user.LastName);
    }

    [Fact]
    public async Task ExternalLoginLink_CorrectPassword_AddsLoginAndSignsIn()
    {
        var f = new ExternalFixture();
        var user = f.AddUser("club@example.com", password: "Password1!");

        var result = await f.Controller.ExternalLoginLink(
            new ExternalLoginLinkViewModel { Email = "club@example.com", Password = "Password1!" });

        Assert.IsType<RedirectToActionResult>(result);
        f.UserManager.Verify(m => m.AddLoginAsync(user, f.Info), Times.Once);
        f.SignInManager.Verify(
            m => m.SignInAsync(user, false, It.IsAny<string>()), Times.Once);
        f.AuthenticationService.Verify(
            m => m.SignOutAsync(
                It.IsAny<HttpContext>(),
                IdentityConstants.ExternalScheme,
                It.IsAny<AuthenticationProperties>()),
            Times.Once);
    }

    [Fact]
    public async Task ExternalLoginLink_WrongPassword_ShowsErrorAndDoesNotLink()
    {
        var f = new ExternalFixture();
        f.AddUser("club@example.com", password: "Password1!");

        var result = await f.Controller.ExternalLoginLink(
            new ExternalLoginLinkViewModel { Email = "club@example.com", Password = "wrong" });

        Assert.IsType<ViewResult>(result);
        Assert.False(f.Controller.ModelState.IsValid);
        f.UserManager.Verify(
            m => m.AddLoginAsync(It.IsAny<ApplicationUser>(), It.IsAny<UserLoginInfo>()),
            Times.Never);
        f.SignInManager.Verify(
            m => m.SignInAsync(It.IsAny<ApplicationUser>(), It.IsAny<bool>(), It.IsAny<string>()),
            Times.Never);
    }

    [Fact]
    public async Task ExternalLoginLink_UnknownEmail_ShowsErrorAndDoesNotLink()
    {
        var f = new ExternalFixture();

        var result = await f.Controller.ExternalLoginLink(
            new ExternalLoginLinkViewModel { Email = "nobody@example.com", Password = "Password1!" });

        Assert.IsType<ViewResult>(result);
        Assert.False(f.Controller.ModelState.IsValid);
        f.UserManager.Verify(
            m => m.AddLoginAsync(It.IsAny<ApplicationUser>(), It.IsAny<UserLoginInfo>()),
            Times.Never);
    }

    [Fact]
    public async Task ExternalLoginLink_TwoFactorAccount_ShowsErrorAndDoesNotLink()
    {
        var f = new ExternalFixture();
        f.AddUser("club@example.com", password: "Password1!", twoFactor: true);

        var result = await f.Controller.ExternalLoginLink(
            new ExternalLoginLinkViewModel { Email = "club@example.com", Password = "Password1!" });

        Assert.IsType<ViewResult>(result);
        Assert.False(f.Controller.ModelState.IsValid);
        f.UserManager.Verify(
            m => m.AddLoginAsync(It.IsAny<ApplicationUser>(), It.IsAny<UserLoginInfo>()),
            Times.Never);
    }

    [Fact]
    public async Task ExternalLoginLink_LoginAlreadyOnAnotherAccount_ShowsErrorAndDoesNotSignIn()
    {
        var f = new ExternalFixture();
        var user = f.AddUser("club@example.com", password: "Password1!");
        f.UserManager
            .Setup(m => m.AddLoginAsync(user, It.IsAny<UserLoginInfo>()))
            .ReturnsAsync(IdentityResult.Failed(new IdentityError { Description = "already linked" }));

        var result = await f.Controller.ExternalLoginLink(
            new ExternalLoginLinkViewModel { Email = "club@example.com", Password = "Password1!" });

        Assert.IsType<ViewResult>(result);
        Assert.False(f.Controller.ModelState.IsValid);
        f.SignInManager.Verify(
            m => m.SignInAsync(It.IsAny<ApplicationUser>(), It.IsAny<bool>(), It.IsAny<string>()),
            Times.Never);
    }

    [Fact]
    public async Task ExternalLoginLink_NoPendingExternalSignIn_RedirectsToLogin()
    {
        var f = new ExternalFixture();
        f.SignInManager
            .Setup(m => m.GetExternalLoginInfoAsync(It.IsAny<string>()))
            .ReturnsAsync((ExternalLoginInfo)null);

        var result = await f.Controller.ExternalLoginLink(
            new ExternalLoginLinkViewModel { Email = "club@example.com", Password = "Password1!" });

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AccountController.Login), redirect.ActionName);
    }

    [Fact]
    public async Task ExternalLoginLink_Get_ProviderEmailOnPasswordlessAccount_ListsItsProviders()
    {
        var f = new ExternalFixture();
        var user = f.AddUser(ProviderEmail, password: null);
        f.UserManager
            .Setup(m => m.GetLoginsAsync(user))
            .ReturnsAsync(new List<UserLoginInfo> { new("Microsoft", "ms-key", "Microsoft") });

        var result = await f.Controller.ExternalLoginLink();

        var view = Assert.IsType<ViewResult>(result);
        var model = Assert.IsType<ExternalLoginLinkViewModel>(view.Model);
        Assert.True(model.AccountExists);
        Assert.Equal(new[] { "Microsoft" }, model.ExistingAccountProviders);
        Assert.Equal(ProviderEmail, model.Email);
    }

    [Fact]
    public async Task ExternalLoginRegister_ProviderEmailHasAccount_RedirectsToLinkPage()
    {
        var f = new ExternalFixture();
        f.AddUser(ProviderEmail, password: "Password1!");

        var result = await f.Controller.ExternalLoginRegister();

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AccountController.ExternalLoginLink), redirect.ActionName);
    }

    [Fact]
    public async Task ExternalLoginRegister_NoAccountForEmail_ShowsRegistrationForm()
    {
        var f = new ExternalFixture();

        var result = await f.Controller.ExternalLoginRegister();

        var view = Assert.IsType<ViewResult>(result);
        Assert.Equal("ExternalLogin", view.ViewName);
        var model = Assert.IsType<ExternalLoginViewModel>(view.Model);
        Assert.Equal(ProviderEmail, model.Email);
    }

    [Fact]
    public async Task ExternalLoginConfirmation_GoogleVerifiedEmailUnchanged_ConfirmsWithoutEmail()
    {
        var f = new ExternalFixture(emailVerified: "True");

        await f.Controller.ExternalLoginConfirmation(NewAccount(ProviderEmail));

        f.UserManager.Verify(
            m => m.CreateAsync(It.Is<ApplicationUser>(u => u.EmailConfirmed)), Times.Once);
        VerifyConfirmationEmailSent(f, Times.Never());
    }

    [Fact]
    public async Task ExternalLoginConfirmation_GoogleVerifiedButEmailEdited_SendsConfirmationEmail()
    {
        var f = new ExternalFixture(emailVerified: "true");

        await f.Controller.ExternalLoginConfirmation(NewAccount("other@example.com"));

        f.UserManager.Verify(
            m => m.CreateAsync(It.Is<ApplicationUser>(u => !u.EmailConfirmed)), Times.Once);
        VerifyConfirmationEmailSent(f, Times.Once(), "other@example.com");
    }

    [Fact]
    public async Task ExternalLoginConfirmation_GoogleEmailNotVerified_SendsConfirmationEmail()
    {
        var f = new ExternalFixture(emailVerified: "false");

        await f.Controller.ExternalLoginConfirmation(NewAccount(ProviderEmail));

        f.UserManager.Verify(
            m => m.CreateAsync(It.Is<ApplicationUser>(u => !u.EmailConfirmed)), Times.Once);
        VerifyConfirmationEmailSent(f, Times.Once(), ProviderEmail);
    }

    [Fact]
    public async Task ExternalLoginConfirmation_UntrustedProviderClaimsVerified_SendsConfirmationEmail()
    {
        var f = new ExternalFixture(provider: "Facebook", emailVerified: "true");

        await f.Controller.ExternalLoginConfirmation(NewAccount(ProviderEmail));

        f.UserManager.Verify(
            m => m.CreateAsync(It.Is<ApplicationUser>(u => !u.EmailConfirmed)), Times.Once);
        VerifyConfirmationEmailSent(f, Times.Once(), ProviderEmail);
    }

    [Fact]
    public async Task ExternalLoginConfirmation_AccountCreated_SetsNewAccountNotice()
    {
        var f = new ExternalFixture();

        await f.Controller.ExternalLoginConfirmation(NewAccount(ProviderEmail));

        Assert.Equal(Provider, f.Controller.TempData[AccountController.NewExternalAccountProviderKey]);
    }

    [Fact]
    public async Task ExternalLoginLink_LinkedToExistingAccount_NoNewAccountNotice()
    {
        var f = new ExternalFixture();
        f.AddUser("club@example.com", password: "Password1!");

        await f.Controller.ExternalLoginLink(
            new ExternalLoginLinkViewModel { Email = "club@example.com", Password = "Password1!" });

        Assert.False(f.Controller.TempData.ContainsKey(AccountController.NewExternalAccountProviderKey));
    }

    [Fact]
    public async Task ExternalLoginRegister_RegistrationOff_NotFound()
    {
        var f = new ExternalFixture(registrationEnabled: false);

        var result = await f.Controller.ExternalLoginRegister();

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task ExternalLoginConfirmation_RegistrationOff_NotFoundAndNoAccountCreated()
    {
        var f = new ExternalFixture(registrationEnabled: false);

        var result = await f.Controller.ExternalLoginConfirmation(NewAccount(ProviderEmail));

        Assert.IsType<NotFoundResult>(result);
        f.UserManager.Verify(m => m.CreateAsync(It.IsAny<ApplicationUser>()), Times.Never);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ExternalLoginLink_Get_OffersProviderRegistrationOnlyWhenOn(bool registrationEnabled)
    {
        var f = new ExternalFixture(registrationEnabled: registrationEnabled);

        var result = await f.Controller.ExternalLoginLink();

        var model = Assert.IsType<ExternalLoginLinkViewModel>(Assert.IsType<ViewResult>(result).Model);
        Assert.Equal(registrationEnabled, model.CanRegisterWithProvider);
    }

    [Fact]
    public async Task ExternalLoginLink_RegistrationOff_StillLinksWithPassword()
    {
        var f = new ExternalFixture(registrationEnabled: false);
        var user = f.AddUser("club@example.com", password: "Password1!");

        await f.Controller.ExternalLoginLink(
            new ExternalLoginLinkViewModel { Email = "club@example.com", Password = "Password1!" });

        f.UserManager.Verify(m => m.AddLoginAsync(user, f.Info), Times.Once);
    }

    [Fact]
    public async Task JwtToken_WrongPassword_CountsTowardLockout()
    {
        var f = new ExternalFixture();
        f.SignInManager
            .Setup(m => m.PasswordSignInAsync(ProviderEmail, "wrong", false, It.IsAny<bool>()))
            .ReturnsAsync(SignInResult.Failed);

        await Assert.ThrowsAsync<System.ApplicationException>(() => f.Controller.JwtToken(
            new LoginViewModel { Email = ProviderEmail, Password = "wrong" }));

        f.SignInManager.Verify(m => m.PasswordSignInAsync(ProviderEmail, "wrong", false, true), Times.Once);
    }

    private static ExternalLoginViewModel NewAccount(string email) =>
        new() { Email = email, FirstName = "Pat", LastName = "Sailor" };

    private static void VerifyConfirmationEmailSent(ExternalFixture f, Times times, string to = null)
    {
        f.EmailSender.Verify(
            m => m.SendEmailAsync(
                It.Is<string>(address => to == null || address == to),
                "Confirm your SailScores account",
                It.IsAny<string>()),
            times);
    }

    /// <summary>
    /// An AccountController with external sign-in turned on and a pending Google sign-in
    /// for <see cref="ProviderEmail"/>. Users exist only once added with <see cref="AddUser"/>.
    /// </summary>
    private sealed class ExternalFixture
    {
        public Mock<UserManager<ApplicationUser>> UserManager { get; } = CreateUserManagerMock();
        public Mock<SignInManager<ApplicationUser>> SignInManager { get; }
        public Mock<IAuthenticationService> AuthenticationService { get; } = new();
        public ExternalLoginInfo Info { get; }
        public AccountController Controller { get; }

        public Mock<IEmailSender> EmailSender { get; } = new();

        public ExternalFixture(
            string givenName = null,
            string surname = null,
            string provider = Provider,
            string emailVerified = null,
            bool registrationEnabled = true)
        {
            SignInManager = CreateSignInManagerMock(UserManager);
            var claims = new List<Claim> { new(ClaimTypes.Email, ProviderEmail) };
            if (emailVerified != null)
            {
                claims.Add(new Claim("email_verified", emailVerified));
            }
            if (givenName != null)
            {
                claims.Add(new Claim(ClaimTypes.GivenName, givenName));
            }
            if (surname != null)
            {
                claims.Add(new Claim(ClaimTypes.Surname, surname));
            }
            Info = new ExternalLoginInfo(
                new ClaimsPrincipal(new ClaimsIdentity(claims, Provider)),
                provider, ProviderKey, provider);
            SignInManager
                .Setup(m => m.GetExternalLoginInfoAsync(It.IsAny<string>()))
                .ReturnsAsync(Info);
            UserManager
                .Setup(m => m.AddLoginAsync(It.IsAny<ApplicationUser>(), It.IsAny<UserLoginInfo>()))
                .ReturnsAsync(IdentityResult.Success);
            UserManager
                .Setup(m => m.UpdateAsync(It.IsAny<ApplicationUser>()))
                .ReturnsAsync(IdentityResult.Success);
            SignInManager
                .Setup(m => m.CheckPasswordSignInAsync(
                    It.IsAny<ApplicationUser>(), It.IsAny<string>(), It.IsAny<bool>()))
                .ReturnsAsync(SignInResult.Failed);

            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string>
                {
                    [AppSettingsService.ExternalIdentityProvidersEnabledKey] = "true",
                    [AppSettingsService.ExternalIdentityRegistrationEnabledKey] =
                        registrationEnabled ? "true" : "false"
                })
                .Build();
            Controller = new AccountController(
                UserManager.Object,
                SignInManager.Object,
                EmailSender.Object,
                new Mock<IAuthorizationService>().Object,
                Mock.Of<ILogger<AccountController>>(),
                new Mock<ITurnstileService>().Object,
                new AppSettingsService(configuration),
                new RedirectHelper(new AppSettingsService(configuration)));

            var services = new ServiceCollection();
            services.AddSingleton(AuthenticationService.Object);
            Controller.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    RequestServices = services.BuildServiceProvider()
                }
            };
            var url = new Mock<IUrlHelper>();
            url.Setup(u => u.Action(It.IsAny<UrlActionContext>())).Returns("https://sailscores.test/confirm");
            Controller.Url = url.Object;
            UserManager
                .Setup(m => m.CreateAsync(It.IsAny<ApplicationUser>()))
                .ReturnsAsync(IdentityResult.Success);
            Controller.TempData = new TempDataDictionary(
                Controller.HttpContext, Mock.Of<ITempDataProvider>());
        }

        /// <summary>An account the pending Google sign-in is already linked to.</summary>
        public ApplicationUser AddLinkedUser(string firstName, string lastName)
        {
            var user = new ApplicationUser
            {
                Id = "linked", Email = "linked@example.com", UserName = "linked@example.com",
                FirstName = firstName, LastName = lastName
            };
            UserManager.Setup(m => m.FindByLoginAsync(Provider, ProviderKey)).ReturnsAsync(user);
            SignInManager
                .Setup(m => m.ExternalLoginSignInAsync(Provider, ProviderKey, false, true))
                .ReturnsAsync(SignInResult.Success);
            return user;
        }

        public ApplicationUser AddUser(string email, string password, bool twoFactor = false)
        {
            var user = new ApplicationUser { Id = email, Email = email, UserName = email };
            UserManager.Setup(m => m.FindByEmailAsync(email)).ReturnsAsync(user);
            UserManager.Setup(m => m.HasPasswordAsync(user)).ReturnsAsync(password != null);
            UserManager.Setup(m => m.GetTwoFactorEnabledAsync(user)).ReturnsAsync(twoFactor);
            UserManager.Setup(m => m.GetLoginsAsync(user)).ReturnsAsync(new List<UserLoginInfo>());
            if (password != null)
            {
                SignInManager
                    .Setup(m => m.CheckPasswordSignInAsync(user, password, It.IsAny<bool>()))
                    .ReturnsAsync(SignInResult.Success);
            }
            return user;
        }
    }

    private static Mock<UserManager<ApplicationUser>> CreateUserManagerMock()
    {
        var userStoreMock = new Mock<IUserStore<ApplicationUser>>();
        return new Mock<UserManager<ApplicationUser>>(
            userStoreMock.Object,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null);
    }

    private static Mock<SignInManager<ApplicationUser>> CreateSignInManagerMock(
        Mock<UserManager<ApplicationUser>> userManagerMock)
    {
        return new Mock<SignInManager<ApplicationUser>>(
            userManagerMock.Object,
            Mock.Of<IHttpContextAccessor>(),
            Mock.Of<IUserClaimsPrincipalFactory<ApplicationUser>>(),
            Mock.Of<IOptions<IdentityOptions>>(),
            Mock.Of<ILogger<SignInManager<ApplicationUser>>>(),
            Mock.Of<IAuthenticationSchemeProvider>(),
            Mock.Of<IUserConfirmation<ApplicationUser>>());
    }

    private static void SetHttpContext(Controller controller, string turnstileToken)
    {
        var httpContext = new DefaultHttpContext();
        httpContext.Connection.RemoteIpAddress = IPAddress.Loopback;
        httpContext.Request.Form = new FormCollection(
            new Dictionary<string, StringValues>
            {
                ["cf-turnstile-response"] = turnstileToken
            });

        controller.ControllerContext = new ControllerContext
        {
            HttpContext = httpContext
        };
    }
}
