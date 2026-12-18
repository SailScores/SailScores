# External Authentication — Setup & Testing Guide

SailScores supports external OAuth / OIDC identity providers (Google, Microsoft, Apple and
Facebook) in addition to local email/password accounts. Two feature settings turn the
feature on, and a provider is only registered (and its button only appears) when its
`ClientId` / `AppId` is present in configuration.

---

## Table of contents

1. [Architecture overview](#architecture-overview)
2. [Configuration](#configuration)
   - [Feature settings](#feature-settings)
   - [Storing secrets safely](#storing-secrets-safely)
   - [Google](#google)
   - [Microsoft Account](#microsoft-account)
   - [Apple (Sign in with Apple)](#apple-sign-in-with-apple)
   - [Facebook](#facebook)
   - [Sign-in button logos](#sign-in-button-logos)
3. [Redirect / callback URLs per environment](#redirect--callback-urls-per-environment)
4. [How to switch between environments](#how-to-switch-between-environments)
5. [Testing authentication](#testing-authentication)
6. [Account linking behaviour](#account-linking-behaviour)
7. [Name and email handling](#name-and-email-handling)

---

## Architecture overview

```
Browser
  │  POST /Account/ExternalLogin?provider=Google
  ▼
AccountController.ExternalLogin()
  │  Challenge(properties, "Google")
  ▼
Google OAuth consent screen
  │  redirects to /signin-google (ASP.NET Core middleware)
  ▼
AccountController.ExternalLoginCallback()
  ├─ login already linked → ExternalLoginSignInAsync → fill blank names → redirect
  └─ not linked → /Account/ExternalLoginLink
       ├─ POST email + password → AddLoginAsync to that account → sign in → redirect
       │    (refused when the account has two-factor on)
       └─ "New to SailScores?"
            ├─ registration setting on  → /Account/ExternalLoginRegister
            │    → POST /Account/ExternalLoginConfirmation
            │    → create ApplicationUser → AddLoginAsync → sign in
            └─ registration setting off → the password Register page
```

A matching email is **never** linked automatically. SailScores doesn't confirm emails at
registration, and not every provider verifies the email it sends, so linking needs the
account's password (or a signed-in user on My Account > External logins).

Existing accounts are never modified beyond the link itself: the external login is _added_
as a row in `AspNetUserLogins`, and only blank names are filled in.

---

## Configuration

### Feature settings

| Setting | Default | Effect |
|---|---|---|
| `Features:ExternalIdentityProviders` | `false` | Master switch. Off: no provider is registered, no buttons, and the link pages return 404. |
| `Features:ExternalIdentityRegistration` | `false` | Needs the master switch too. On: an unlinked external sign-in can create a new SailScores account. Off: linking works (link page and My Account > External logins), "New to SailScores?" goes to the password Register page, `ExternalLoginRegister` and `ExternalLoginConfirmation` return 404, and Register hides the provider buttons. |

The planned rollout: turn on `ExternalIdentityProviders` with registration off, so existing
users link at their own pace; turn registration on later.

### Storing secrets safely

**Never commit real credentials to source control.**

| Environment | Storage mechanism |
|-------------|-------------------|
| Local development | [.NET User Secrets](https://learn.microsoft.com/aspnet/core/security/app-secrets) |
| Staging / Production | Azure App Service → Configuration → Application Settings |

#### Local secrets — quick-start commands

```powershell
# Run from the SailScores.Web directory, or pass --project SailScores.Web
dotnet user-secrets init

dotnet user-secrets set "Features:ExternalIdentityProviders" "true"

# Google
dotnet user-secrets set "Authentication:Google:ClientId"     "<your-client-id>"
dotnet user-secrets set "Authentication:Google:ClientSecret" "<your-client-secret>"

# Microsoft
dotnet user-secrets set "Authentication:Microsoft:ClientId"     "<your-client-id>"
dotnet user-secrets set "Authentication:Microsoft:ClientSecret" "<your-client-secret>"

# Apple
dotnet user-secrets set "Authentication:Apple:ClientId"    "com.sailscores.auth"
dotnet user-secrets set "Authentication:Apple:TeamId"      "<10-char-team-id>"
dotnet user-secrets set "Authentication:Apple:KeyId"       "<10-char-key-id>"
dotnet user-secrets set "Authentication:Apple:PrivateKey"  "<contents of the .p8 file>"

# Facebook
dotnet user-secrets set "Authentication:Facebook:AppId"     "<your-app-id>"
dotnet user-secrets set "Authentication:Facebook:AppSecret" "<your-app-secret>"
```

For Azure App Service use the same key names with `__` in place of `:`:

```
Features__ExternalIdentityProviders  = true
Authentication__Google__ClientId     = <value>
Authentication__Google__ClientSecret = <value>
...
```

**Deployment slots.** A setting marked _Deployment slot setting_ stays with its slot when
stage and production are swapped. Leave provider credentials unmarked (or set them on both
slots) if they should follow the build into production; mark a setting only when the two
slots should differ, such as trying a feature switch on stage first.

---

### Google

#### Register the application

1. Go to [Google Cloud Console → APIs & Services → Credentials](https://console.cloud.google.com/apis/credentials).
2. **Create credentials → OAuth 2.0 Client ID**.
3. Application type: **Web application**.
4. Add **Authorised redirect URIs** (see table below).
5. Enable the **Google People API** in the same project so profile/name claims
   are included in the token response.
6. Copy the **Client ID** and **Client Secret**.

#### Required OAuth scopes

`openid`, `email`, `profile` — the handler requests these automatically.

#### Claim mapping

| Google claim | ASP.NET Core ClaimType |
|---|---|
| `email` | `ClaimTypes.Email` |
| `given_name` | `ClaimTypes.GivenName` |
| `family_name` | `ClaimTypes.Surname` |
| `email_verified` | `email_verified` (trusted; see [Name and email handling](#name-and-email-handling)) |

---

### Microsoft Account

#### Register the application

1. Go to [Azure Portal → App registrations](https://portal.azure.com/#view/Microsoft_AAD_RegisteredApps).
2. **New registration**.
3. Supported account types: **Accounts in any organizational directory (Any Azure
   AD directory - Multitenant) and personal Microsoft accounts** — this allows
   both personal (MSA) and work/school (Entra ID) sign-in.
4. Add **Redirect URIs** (Platform: Web) — see table below.
5. Under **Certificates & secrets → Client secrets**, create a new secret.
6. Copy the **Application (client) ID** and the secret value.

The domain is verified through `SailScores.Web/.well-known/microsoft-identity-association.json`.

#### Claim mapping

| Microsoft claim | ASP.NET Core ClaimType |
|---|---|
| `email` / `preferred_username` | `ClaimTypes.Email` |
| `given_name` | `ClaimTypes.GivenName` |
| `family_name` | `ClaimTypes.Surname` |

Microsoft's email isn't trusted as verified: a work account carries whatever address its
organization set.

---

### Apple (Sign in with Apple)

Apple Sign In has several requirements that differ from the other providers.

#### Prerequisites

- An active [Apple Developer](https://developer.apple.com) membership.
- The callback URL **must use HTTPS**, on a domain registered with the Services ID.
  Apple doesn't allow `localhost`; for local development use [ngrok](https://ngrok.com) or
  another HTTPS tunnel and register that URL.

#### Register the application

1. Log in to [Apple Developer → Certificates, Identifiers & Profiles](https://developer.apple.com/account/resources).
2. **Identifiers → App IDs → +** — create an App ID and enable
   **Sign in with Apple**.
3. **Identifiers → Services IDs → +** — create a Services ID
   (e.g. `com.sailscores.auth`). This becomes your **ClientId** (not the App ID).
   - Enable **Sign in with Apple** on the Services ID and click **Configure**.
   - Domains: `stage.sailscores.com`, `www.sailscores.com` (and `sailscores.com` if it's
     served). Return URLs: see the table below; they must match exactly.
4. **Keys → +** — create a key, enable **Sign in with Apple**, and click
   **Configure**. Associate it with the App ID created above.
   - Download the `.p8` private-key file **once** (it cannot be re-downloaded).
   - Note the **Key ID** (10-character string).
5. Note your **Team ID** (visible in the top-right of the Developer portal).

#### Settings

| Setting | Value |
|---|---|
| `Authentication:Apple:ClientId` | The Services ID |
| `Authentication:Apple:TeamId` | The Team ID |
| `Authentication:Apple:KeyId` | The key's Key ID |
| `Authentication:Apple:PrivateKey` | The contents of the `.p8` file |

Apple is registered when `ClientId` is set (`Startup.ConfigureExternalAuthentication`). A
missing `PrivateKey` shows up at sign-in, not at startup.

#### Storing the private key

Store the whole `.p8` file, including the `-----BEGIN PRIVATE KEY-----` and
`-----END PRIVATE KEY-----` lines. The value is passed unchanged to .NET's PEM reader
(`ECDsa.ImportFromPem`), which accepts the key with real line breaks, with spaces in place
of the line breaks, or with no separators at all (checked 2026-12-10). So pasting the file
into the Azure portal works even if the portal flattens it to one line.

A literal `\n` (backslash, n) is **not** accepted: the import fails. In the portal's
_Advanced edit_ JSON, a `\n` escape inside the string is a real line break, which is fine.

#### Domain verification

Only if the Apple portal asks for it: Apple then wants a file served at

```
https://<yourdomain>/.well-known/apple-developer-domain-association.txt
```

SailScores already serves the `.well-known` folder (see the static-files middleware in
`Startup.cs`). Place the file downloaded from Apple in `SailScores.Web/.well-known/`,
commit it and deploy.

#### Private email relay

Users may hide their email; SailScores then gets an `@privaterelay.appleid.com` address,
stored as-is. Apple forwards mail to those addresses only from registered senders: under
**Services → Sign in with Apple for Email Communication**, register the domain (or address)
SailScores sends from, with SPF and preferably DKIM. Without this, confirmation and
password-reset emails to relay addresses are dropped.

#### Important Apple-specific behaviour

- **Name is only sent on the first sign-in.** On later sign-ins the name claims are absent
  and the stored names are kept. To test a first sign-in again with the same Apple ID,
  remove SailScores under the Apple ID's **Sign in with Apple** settings first.
- Apple's `email_verified` is trusted (see [Name and email handling](#name-and-email-handling)).

#### Claim mapping

| Apple JWT claim | ASP.NET Core ClaimType |
|---|---|
| `email` | `ClaimTypes.Email` |
| `given_name` (first login only) | `ClaimTypes.GivenName` |
| `family_name` (first login only) | `ClaimTypes.Surname` |

---

### Facebook

#### Register the application

1. Go to [Facebook Developers → My Apps](https://developers.facebook.com/apps).
2. Create an app of type **Consumer**.
3. Add the **Facebook Login** product.
4. Under **Facebook Login → Settings**, add Valid OAuth Redirect URIs
   (see table below).
5. Under **App Settings → Basic**, copy the **App ID** and **App Secret**, and fill in what
   Facebook needs before the app can go live:
   - **Privacy Policy URL:** `https://www.sailscores.com/Home/Privacy`
   - **User data deletion:** choose the instructions URL and give
     `https://www.sailscores.com/Home/Privacy#deleting-your-data`. That section explains
     removing the Facebook link (My Account > External logins) and asking for deletion by
     email.
   - App icon and category.
6. Under **App Review → Permissions and Features**, check that `email` and `public_profile`
   have standard access. They need no review.
7. Switch the app from **Development** to **Live** mode. In Development mode only people
   with a role on the app (admins, developers, testers) can sign in, which is useful for
   trying it on stage first.

#### Settings

| Setting | Value |
|---|---|
| `Authentication:Facebook:AppId` | App ID |
| `Authentication:Facebook:AppSecret` | App Secret |

#### Claim mapping

The handler asks the Graph API for `first_name`, `last_name` and `email`
(`Startup.ConfigureExternalAuthentication`).

| Facebook field | ASP.NET Core ClaimType |
|---|---|
| `email` | `ClaimTypes.Email` |
| `first_name` | `ClaimTypes.GivenName` |
| `last_name` | `ClaimTypes.Surname` |

Facebook sends no `email_verified` claim, so its email is never treated as verified: a new
account's address is confirmed by email. An account made with a phone number may have no
email at all; the user then types one on the new-account page.

---

### Sign-in button logos

All four buttons are white with a gray outline, each with its provider's own logo file in
`SailScores.Web/wwwroot/images/`. Providers check these at app review, so don't swap a logo
for an icon font or recolor it.

| Provider | File | Source |
|---|---|---|
| Google | `google-logo.png` | The "G" cut, at its own size, from the icon-only Light button (PNG @4x) in Google's [sign-in assets](https://developers.google.com/identity/branding-guidelines). The SVG there draws its colors with embedded HTML, which Safari may not show in an image. |
| Microsoft | none | Drawn in CSS: the four colored squares. |
| Apple | `sign-in-with-apple-logo.svg` | Unchanged from Apple Design Resources. |
| Facebook | `facebook-logo.png` | The primary logo from Meta's [brand asset pack](https://www.meta.com/brand/resources/facebook/logo/), scaled to 96px. Meta allows only the whole circle, never the bare "f", at least 16px wide. |

The Google and Apple files have white backgrounds, so those buttons stay white on hover.

---

## Redirect / callback URLs per environment

Register the redirect URI for each environment in each provider's developer portal before
testing. The default ASP.NET Core callback paths are used throughout.

| Environment | Base URL | Google | Microsoft | Apple | Facebook |
|---|---|---|---|---|---|
| **Local** | `https://localhost:5001` | `/signin-google` | `/signin-microsoft` | `/signin-apple` ¹ | `/signin-facebook` |
| **Staging** | `https://stage.sailscores.com` | `/signin-google` | `/signin-microsoft` | `/signin-apple` | `/signin-facebook` |
| **Production** | `https://www.sailscores.com` | `/signin-google` | `/signin-microsoft` | `/signin-apple` | `/signin-facebook` |

> ¹ Apple does **not** support `localhost` redirect URIs. Use an ngrok tunnel
>   (e.g. `https://abcd1234.ngrok.io`) for local development and register that URL.

Full example for production:

```
https://www.sailscores.com/signin-google
https://www.sailscores.com/signin-microsoft
https://www.sailscores.com/signin-apple
https://www.sailscores.com/signin-facebook
```

---

## How to switch between environments

ASP.NET Core configuration is layered. The application reads, in order:

1. `appsettings.json` — shared defaults (both feature settings off, **empty** credential
   values)
2. `appsettings.{Environment}.json` — environment-specific overrides
3. User Secrets — local developer secrets (not committed to source control)
4. Environment variables — Azure App Service Application Settings

To activate a provider **only** in production but not locally, simply leave
User Secrets empty for that provider and populate the Azure App Service
Application Settings instead.

To run with staging credentials locally:

```powershell
$env:ASPNETCORE_ENVIRONMENT = "Staging"
dotnet run --project SailScores.Web
```

and populate `appsettings.Staging.json` (git-ignored if it contains secrets) or
User Secrets with the staging provider credentials.

---

## Testing authentication

### General checklist

- [ ] `Features:ExternalIdentityProviders` is `true`; `Features:ExternalIdentityRegistration`
      as wanted.
- [ ] Provider registered with the redirect URI for the target environment.
- [ ] `ClientId` / `AppId` present in the relevant configuration layer.
- [ ] Application running on HTTPS (required by all providers).
- [ ] For Apple: the private key stored as described above; the sending domain registered
      for the private email relay.

### Testing each provider locally

#### Google, Microsoft & Facebook (localhost)

These providers allow `localhost` redirect URIs. A Facebook app in Development mode signs in
only people with a role on it. Add
`https://localhost:5001/signin-<provider>` to the respective developer portal,
set credentials in User Secrets, and run:

```powershell
cd SailScores.Web
dotnet run
```

Navigate to `https://localhost:5001/Account/Login` and click the provider button.

#### Apple (requires HTTPS tunnel)

1. Install [ngrok](https://ngrok.com) and start a tunnel:
   ```powershell
   ngrok http https://localhost:5001
   ```
2. Note the HTTPS forwarding URL (e.g. `https://abcd1234.ngrok.io`).
3. Add the tunnel's domain and `https://abcd1234.ngrok.io/signin-apple` as a return URL in
   the Apple Services ID configuration.
4. Set credentials in User Secrets and run the application.

Testing on stage is usually simpler.

### Verifying account linking

1. Sign out. Click a provider button and sign in with a provider login that isn't linked
   to any SailScores account.
2. Expect the link page: "Log in and link <provider>". If the provider's email matches a
   SailScores account, the page says so and offers no new account.
3. Enter that account's email and password. Expect to be signed in, with a row in
   `AspNetUserLogins` for the provider. Sign out and sign in with the provider again: no
   link page this time.
4. An account with two-factor on is refused on the link page, with a note to log in and
   link the provider from the account page instead.
5. Signed in with a password: **My Account > External logins** adds and removes providers.
6. A matching email alone never links: try a provider whose email matches an account, and
   expect the link page, not a sign-in.

### Verifying new accounts (registration setting on)

1. On the link page, follow "New to SailScores? Create an account".
2. Expect the new account to be signed in, a one-time notice suggesting linking instead if
   SailScores was used before with another login, and:
   - names from the provider, or the Update Profile page when the provider sent none;
   - a confirmation email unless Google or Apple verified the same email address.
3. With the setting off, "New to SailScores?" goes to the password Register page, and
   `/Account/ExternalLoginRegister` returns 404.

### Verifying names

1. Sign in with a linked provider whose name differs from the SailScores account's. Expect
   the SailScores name to stay as it is.
2. An account with a blank first or last name gets it from the provider's claims.

---

## Account linking behaviour

| Scenario | Behaviour |
|---|---|
| External login already linked (provider + key) | Sign in; fill blank names from claims |
| Not linked; email matches an account | Link page says the account exists; link with its password. No new account offered |
| Not linked; the matching account has no password | Link page names the providers it uses: sign in with one of those, then link on My Account |
| Not linked; no matching account | Link page, plus "New to SailScores?" (Create an account, or the password Register page when registration is off) |
| Account has two-factor on | Linking on the link page refused; link from My Account after logging in |

Links are stored in the standard ASP.NET Core Identity table `AspNetUserLogins`. A user can
have several external logins (e.g. Google **and** Apple) linked to the same
`ApplicationUser`.

---

## Name and email handling

SailScores requires `FirstName`, `LastName`, and `Email` to be present on every
`ApplicationUser` record (used for permissions checks and "last updated by"
metadata).

| Scenario | Resolution |
|---|---|
| Provider supplies `given_name` + `family_name` | Used for a new account; for an existing account, only to fill a blank name |
| Provider supplies only `name` (full name) | Split on the first space: `[0]` → FirstName, `[1…]` → LastName |
| Name already in SailScores | Never overwritten: it's the user's to change |
| Provider supplies no name (e.g. Apple after first login) | Existing stored values are retained |
| New account with no name available | Placeholder values; the user is sent to Update Profile |
| New account's email | Confirmed without an email when Google or Apple sends `email_verified` = true for the same address; otherwise a confirmation email is sent |
| Apple relay email | Stored as-is; needs the sending domain registered with Apple |
