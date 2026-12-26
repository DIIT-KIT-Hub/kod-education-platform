using System.Net;
using ODC.Modules.Identity.Auth.Activation.Commands.SetActivationPassword;
using ODC.Modules.Identity.Auth.Activation.Commands.StartActivation;
using ODC.Modules.Identity.Auth.Activation.Commands.VerifyActivationCode;
using ODC.Modules.Identity.Auth.Commands.ChangePassword;
using ODC.Modules.Identity.Auth.Commands.SetLanguage;
using ODC.Modules.Identity.Auth.Commands.SignIn;
using ODC.Modules.Identity.Auth.Dtos;
using ODC.Modules.Identity.Profile.Dtos;

namespace ODC.IntegrationTests.Modules.Identity;

/// <summary>
/// An account through the real endpoints and cookies: the recovery codes in place of the authenticator, the pending
/// sign-in, a wrong code while enrolling, the interface language and colours, and a password change.
/// </summary>
/// <param name="app">The application.</param>
[Collection(IntegrationCollection.Name)]
public sealed class AccountTests(OdcApplication app)
{
    [Fact]
    public async Task A_recovery_code_stands_in_for_the_authenticator_once()
    {
        const string email = "recovery.codes@odc.local";
        const string password = "Recovery-Lantern-Harbour-26";
        await CreateAccountAsync(email);

        using var first = app.CreateApiClient();
        Assert.Equal("no_pending_sign_in", await ApiClient.ProblemCodeAsync(await first.GetAsync("/api/v1/auth/login/pending")));
        var login = await StartActivationAsync(first, email, password);
        Assert.Equal(SignInStep.Setup, login.Next);
        Assert.False((await first.GetAsync<PendingSignInResponseDto>("/api/v1/auth/login/pending")).TwoFactorEnabled);

        // A code before the key was shown has nothing to enroll; a wrong one keeps the key a draft, and the same key
        // with the right code is enrolled.
        using var withoutKey = await first.PostAsync("/api/v1/auth/login/authenticator", new CodeRequestDto("000000", RememberMe: false));
        Assert.Equal("no_pending_sign_in", await ApiClient.ProblemCodeAsync(withoutKey));
        var key = (await first.GetAsync<AuthenticatorSetupResponseDto>("/api/v1/auth/login/authenticator")).SharedKey;
        using var wrongEnrolment = await first.PostAsync("/api/v1/auth/login/authenticator", new CodeRequestDto("000000", RememberMe: false));
        Assert.Equal(HttpStatusCode.BadRequest, wrongEnrolment.StatusCode);
        Assert.Equal(key, (await first.GetAsync<AuthenticatorSetupResponseDto>("/api/v1/auth/login/authenticator")).SharedKey);
        var codes = await app.Accounts.EnrollAsync(first, email);
        Assert.NotEmpty(codes);

        using var second = app.CreateApiClient();
        Assert.Equal(SignInStep.TwoFactor, (await second.PostAsync<LoginResponseDto>("/api/v1/auth/login", new LoginRequestDto(email, password, RememberMe: false))).Next);
        Assert.True((await second.GetAsync<PendingSignInResponseDto>("/api/v1/auth/login/pending")).TwoFactorEnabled);
        using var wrong = await second.PostAsync("/api/v1/auth/login/recovery", new CodeRequestDto("NOT-A-CODE", RememberMe: false));
        Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        Assert.Null((await second.RefreshContextAsync()).User);

        using var right = await second.PostAsync("/api/v1/auth/login/recovery", new CodeRequestDto(codes[0].Insert(2, " "), RememberMe: false));
        Assert.Equal(HttpStatusCode.NoContent, right.StatusCode);
        Assert.Equal(email, (await second.RefreshContextAsync()).User?.Email);

        using var third = app.CreateApiClient();
        await third.PostAsync<LoginResponseDto>("/api/v1/auth/login", new LoginRequestDto(email, password, RememberMe: false));
        using var reused = await third.PostAsync("/api/v1/auth/login/recovery", new CodeRequestDto(codes[0], RememberMe: false));
        Assert.Equal(HttpStatusCode.BadRequest, reused.StatusCode);
        Assert.Null((await third.RefreshContextAsync()).User);
    }

    [Fact]
    public async Task The_language_is_kept_in_the_profile_of_a_user_and_in_a_cookie_of_a_visitor()
    {
        using var visitor = app.CreateApiClient();
        Assert.Equal("uk", (await visitor.RefreshContextAsync()).Language);
        using var unsupported = await visitor.PostAsync("/api/v1/auth/language", new LanguageRequestDto("xx"));
        Assert.Equal(HttpStatusCode.BadRequest, unsupported.StatusCode);
        Assert.False(unsupported.Headers.Contains("Set-Cookie"));
        using (var remembered = await visitor.PostAsync("/api/v1/auth/language", new LanguageRequestDto("en")))
        {
            Assert.Equal(HttpStatusCode.NoContent, remembered.StatusCode);
            var cookie = Assert.Single(remembered.Headers.GetValues("Set-Cookie"));
            Assert.StartsWith("__Host-Http-odc.lang=en;", cookie, StringComparison.Ordinal);
            Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        }

        Assert.Equal("en", (await visitor.RefreshContextAsync()).Language);

        // The profile is a signed-in person's alone.
        await ApiClient.ExpectAsync(await visitor.PutAsync("/api/v1/auth/language", new LanguageRequestDto("uk")), HttpStatusCode.Unauthorized);
        Assert.Equal("en", (await visitor.RefreshContextAsync()).Language);

        const string email = "language.choice@odc.local";
        await CreateAccountAsync(email);
        using (var user = await app.Accounts.ActivateAsync(email, "Language-Lantern-Harbour-26"))
        {
            await ApiClient.ExpectAsync(await user.PutAsync("/api/v1/auth/language", new LanguageRequestDto("EN")), HttpStatusCode.NoContent);
            Assert.Equal("en", (await user.RefreshContextAsync()).Language);

            // What a public page remembers in the browser changes nothing of an account.
            await ApiClient.ExpectAsync(await user.PostAsync("/api/v1/auth/language", new LanguageRequestDto("uk")), HttpStatusCode.NoContent);
            Assert.Equal("en", (await user.RefreshContextAsync()).Language);
        }

        // Another browser of the same person follows the profile, not a cookie.
        using var elsewhere = await app.Accounts.SignInAsync(email, "Language-Lantern-Harbour-26");
        Assert.Equal("en", elsewhere.Context?.Language);
        using var english = await elsewhere.GetAsync($"/api/v1/documents/{Guid.NewGuid()}");
        Assert.Equal(HttpStatusCode.NotFound, english.StatusCode);
        Assert.DoesNotContain("Документ", await english.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_colours_of_the_interface_are_kept_in_the_profile_and_follow_the_person()
    {
        const string email = "interface.colors@odc.local";
        const string password = "Colours-Lantern-Harbour-26";
        var ocean = new PaletteDto("#0B5CAD", "#eaf2fb", "#ffffff", "#0b1f33");
        using var visitor = app.CreateApiClient();
        await visitor.RefreshContextAsync();
        await ApiClient.ExpectAsync(await visitor.PutAsync("/api/v1/profile/colors", new InterfaceColorsDto(ocean, null)), HttpStatusCode.Unauthorized);

        await CreateAccountAsync(email);
        using (var user = await app.Accounts.ActivateAsync(email, password))
        {
            Assert.Equal(new InterfaceColorsDto(null, null), (await user.RefreshContextAsync()).User?.Colors);
            using var invalid = await user.PutAsync("/api/v1/profile/colors", new InterfaceColorsDto(ocean with { Text = "red" }, null));
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
            using var tooLong = await user.PutAsync("/api/v1/profile/colors", new InterfaceColorsDto(ocean with { Text = "#0b1f33ff" }, null));
            Assert.Equal("validation", await ApiClient.ProblemCodeAsync(tooLong));
            Assert.Equal(new InterfaceColorsDto(null, null), (await user.RefreshContextAsync()).User?.Colors);
            await ApiClient.ExpectAsync(await user.PutAsync("/api/v1/profile/colors", new InterfaceColorsDto(ocean, null)), HttpStatusCode.NoContent);
        }

        using var elsewhere = await app.Accounts.SignInAsync(email, password);
        Assert.Equal(new InterfaceColorsDto(ocean with { Accent = "#0b5cad" }, null), elsewhere.Context?.User?.Colors);
        await ApiClient.ExpectAsync(await elsewhere.PutAsync("/api/v1/profile/colors", new InterfaceColorsDto(null, null)), HttpStatusCode.NoContent);
        Assert.Equal(new InterfaceColorsDto(null, null), (await elsewhere.RefreshContextAsync()).User?.Colors);
    }

    [Fact]
    public async Task A_password_change_needs_the_current_one_and_keeps_this_browser_signed_in()
    {
        const string email = "password.change@odc.local";
        await CreateAccountAsync(email);
        using var user = await app.Accounts.ActivateAsync(email, "Password-Before-2026");

        using var wrong = await user.PostAsync("/api/v1/auth/password", new ChangePasswordRequestDto("Not-The-Password-1", "Password-After-2026"));
        Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        using var weak = await user.PostAsync("/api/v1/auth/password", new ChangePasswordRequestDto("Password-Before-2026", "short"));
        Assert.Equal(HttpStatusCode.BadRequest, weak.StatusCode);
        await ApiClient.ExpectAsync(await user.PostAsync("/api/v1/auth/password", new ChangePasswordRequestDto("Password-Before-2026", "Password-After-2026")), HttpStatusCode.NoContent);

        // This browser stays signed in and may still change things (its tokens were issued again).
        Assert.Equal(email, (await user.RefreshContextAsync()).User?.Email);
        await ApiClient.ExpectAsync(await user.PutAsync("/api/v1/auth/language", new LanguageRequestDto("uk")), HttpStatusCode.NoContent);

        using var old = await app.CreateApiClient().PostAsync("/api/v1/auth/login", new LoginRequestDto(email, "Password-Before-2026", RememberMe: false));
        Assert.Equal(HttpStatusCode.BadRequest, old.StatusCode);
        using var signedIn = await app.Accounts.SignInAsync(email, "Password-After-2026");
        Assert.Equal(email, signedIn.Context?.User?.Email);
    }

    /// <summary>
    /// Creates an account waiting for activation in the first organization and takes its invitation out of the mailbox.
    /// </summary>
    /// <param name="email">The e-mail.</param>
    /// <returns>A task.</returns>
    private async Task CreateAccountAsync(string email)
    {
        using var admin = await app.Accounts.AdminAsync();
        await UserAdministration.CreateUserAsync(admin, email, "ORG", ODC.Platform.Shared.Domain.Access.SystemRoles.Employee);
        await app.Mailbox.WaitForAsync(email);
    }

    /// <summary>
    /// Activates an account up to the second factor: the code from the e-mail and the new password.
    /// </summary>
    /// <param name="client">The browser.</param>
    /// <param name="email">The e-mail.</param>
    /// <param name="password">The new password.</param>
    /// <returns>The step the server asks for next.</returns>
    private async Task<LoginResponseDto> StartActivationAsync(ApiClient client, string email, string password)
    {
        await ApiClient.ExpectAsync(await client.PostAsync("/api/v1/auth/activation", new ActivationStartRequestDto(email)), HttpStatusCode.OK, HttpStatusCode.NoContent);
        var code = await app.Mailbox.WaitForCodeAsync(email);
        await client.PostAsync<ActivationVerifiedResponseDto>("/api/v1/auth/activation/code", new ActivationCodeRequestDto(code));
        return await client.PostAsync<LoginResponseDto>("/api/v1/auth/activation/password", new NewPasswordRequestDto(password));
    }
}
