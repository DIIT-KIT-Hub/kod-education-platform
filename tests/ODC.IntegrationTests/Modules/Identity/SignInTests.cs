using System.Net;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using ODC.Modules.Identity.Auth.Activation.Commands.SetActivationPassword;
using ODC.Modules.Identity.Auth.Activation.Commands.StartActivation;
using ODC.Modules.Identity.Auth.Activation.Commands.VerifyActivationCode;
using ODC.Modules.Identity.Auth.Commands.SignIn;
using ODC.Modules.Identity.Auth.Dtos;
using ODC.Modules.People.Users.Queries.GetUser;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Infrastructure.Identity.TwoFactor;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.IntegrationTests.Modules.Identity;

/// <summary>
/// The sign-in through the real endpoints and cookies: password, the mandatory authenticator, single-use codes, the
/// lockout and the photo requirement.
/// </summary>
/// <param name="app">The application.</param>
[Collection(IntegrationCollection.Name)]
public sealed class SignInTests(OdcApplication app)
{
    [Fact]
    public async Task First_sign_in_enrolls_an_authenticator_and_then_asks_for_its_codes()
    {
        using var first = await app.Accounts.SignInAsync(Demo.Engineer);
        Assert.Equal(Demo.Engineer, first.Context?.User?.Email);
        Assert.NotNull(first.Context?.User?.PhotoId);

        using var second = app.CreateApiClient();
        var login = await second.PostAsync<LoginResponseDto>("/api/v1/auth/login", new LoginRequestDto(Demo.Engineer, app.DemoPassword, RememberMe: false));
        Assert.Equal(SignInStep.TwoFactor, login.Next);
        await app.Accounts.CompleteSecondFactorAsync(second, Demo.Engineer, login.Next);
        Assert.Equal(Demo.Engineer, second.Context?.User?.Email);
    }

    [Fact]
    public async Task An_authenticator_code_works_only_once()
    {
        using var first = await app.Accounts.SignInAsync(Demo.HeadOfIt);

        using var second = app.CreateApiClient();
        await second.PostAsync<LoginResponseDto>("/api/v1/auth/login", new LoginRequestDto(Demo.HeadOfIt, app.DemoPassword, RememberMe: false));
        using var replayed = await second.PostAsync("/api/v1/auth/login/two-factor", new CodeRequestDto(app.Accounts.LastCode(Demo.HeadOfIt), RememberMe: false));

        Assert.Equal(HttpStatusCode.BadRequest, replayed.StatusCode);
        Assert.Null((await second.RefreshContextAsync()).User);
    }

    [Fact]
    public async Task A_wrong_password_and_an_unknown_address_get_the_same_answer()
    {
        using var client = app.CreateApiClient();

        using var wrong = await client.PostAsync("/api/v1/auth/login", new LoginRequestDto(Demo.Clerk, "Not-The-Password-1", RememberMe: false));
        using var unknown = await client.PostAsync("/api/v1/auth/login", new LoginRequestDto("nobody@odc.local", "Not-The-Password-1", RememberMe: false));

        Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
        Assert.Equal(await Detail(wrong), await Detail(unknown));
    }

    [Fact]
    public async Task A_NUL_character_is_refused_with_400_before_it_reaches_the_database()
    {
        using var anonymous = app.CreateApiClient();
        using var login = await anonymous.PostAsync("/api/v1/auth/login", new LoginRequestDto("nobody\0@example.com", "Not-The-Password-1", RememberMe: false));
        Assert.Equal(HttpStatusCode.BadRequest, login.StatusCode);
        Assert.Equal("invalid_characters", await ApiClient.ProblemCodeAsync(login));

        using var engineer = await app.Accounts.SignInAsync(Demo.Engineer);
        using var search = await engineer.GetAsync("/api/v1/documents?search=%00");
        Assert.Equal(HttpStatusCode.BadRequest, search.StatusCode);
        Assert.Equal("invalid_characters", await ApiClient.ProblemCodeAsync(search));
    }

    [Theory]
    [InlineData("/app/documents?page=2", "/documents?page=2")]
    [InlineData("/app", "/")]
    [InlineData("/app//evil.example/x", "/")]
    [InlineData("/app/\\evil.example", "/")]
    public async Task Former_addresses_redirect_only_within_the_site(string address, string target)
    {
        using var anonymous = app.CreateApiClient();

        using var response = await anonymous.GetAsync(address);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(target, response.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task Wrong_passwords_slow_down_their_source_and_leave_the_owner_alone()
    {
        using var guesser = app.CreateApiClient();
        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var wrong = await guesser.PostAsync("/api/v1/auth/login", new LoginRequestDto(Demo.LockedOut, "Not-The-Password-1", RememberMe: false));
            Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        }

        // That client now waits, even with the right password; the owner, from another address, signs in as usual.
        using var delayed = await guesser.PostAsync("/api/v1/auth/login", new LoginRequestDto(Demo.LockedOut, app.DemoPassword, RememberMe: false));
        Assert.Equal(HttpStatusCode.TooManyRequests, delayed.StatusCode);
        Assert.Equal("sign_in_delayed", await ApiClient.ProblemCodeAsync(delayed));
        Assert.Null((await guesser.RefreshContextAsync()).User);

        using var owner = await app.Accounts.SignInAsync(Demo.LockedOut);
        Assert.NotNull(owner.Context?.User);
    }

    [Fact]
    public async Task The_api_waits_for_the_profile_photo()
    {
        // A new account: the demo ones may already have a photo from another test.
        const string email = "no.photo.yet@odc.local";
        using (var admin = await app.Accounts.AdminAsync())
        {
            await UserAdministration.CreateUserAsync(admin, email, "HR", ODC.Platform.Shared.Domain.Access.SystemRoles.Employee);
            await app.Mailbox.WaitForAsync(email);
        }

        using var client = await app.Accounts.ActivateAsync(email, "Photo-Comes-Later-7", withPhoto: false);

        using var blocked = await client.GetAsync("/api/v1/documents");
        Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode);
        using var signInStillWorks = await client.GetAsync("/api/v1/auth/context");
        Assert.Equal(HttpStatusCode.OK, signInStillWorks.StatusCode);

        await Accounts.EnsurePhotoAsync(client);
        using var allowed = await client.GetAsync("/api/v1/documents");
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
    }

    [Fact]
    public async Task Parallel_wrong_passwords_of_one_client_pass_only_the_free_attempts()
    {
        // Review R1-T01: the wait was checked before the password was hashed and the failure counted after it, so
        // parallel requests all got through. Every attempt is reserved first now.
        using var guesser = app.CreateApiClient();
        await guesser.RefreshContextAsync();
        var answers = await Task.WhenAll(Enumerable.Range(0, 12).Select(async _ =>
        {
            using var response = await guesser.PostAsync("/api/v1/auth/login", new LoginRequestDto("parallel.guess@odc.local", "Not-The-Password-1", RememberMe: false));
            return response.StatusCode;
        }));

        Assert.Equal(5, answers.Count(static a => a == HttpStatusCode.BadRequest));
        Assert.Equal(7, answers.Count(static a => a == HttpStatusCode.TooManyRequests));
    }

    [Fact]
    public async Task Every_spelling_of_an_address_counts_toward_one_wait()
    {
        // Review R1-T03: the Kelvin sign finds the same account as a K, so it shares the counter.
        using var guesser = app.CreateApiClient();
        foreach (var spelling in new[] { "kelvin.guess@odc.local", "Kelvin.guess@odc.local", "KELVIN.GUESS@odc.local", "Kelvin.guess@odc.local", "kelvin.guess@odc.local" })
        {
            using var wrong = await guesser.PostAsync("/api/v1/auth/login", new LoginRequestDto(spelling, "Not-The-Password-1", RememberMe: false));
            Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        }

        using var waits = await guesser.PostAsync("/api/v1/auth/login", new LoginRequestDto("Kelvin.guess@odc.local", "Not-The-Password-1", RememberMe: false));
        Assert.Equal(HttpStatusCode.TooManyRequests, waits.StatusCode);
    }

    [Fact]
    public async Task Guessing_from_everywhere_locks_new_devices_but_never_the_owners_own_browser()
    {
        // Review L2: thirty wrong passwords from thirty addresses locked the account for everyone, the owner included.
        // Now the owner's browser, known from an earlier sign-in, signs in during the lock; any other device does not.
        const string email = "known.device@odc.local";
        const string password = "Known-Device-Password-5";
        Guid id;
        using (var admin = await app.Accounts.AdminAsync())
        {
            id = await UserAdministration.CreateUserAsync(admin, email, "ORG", ODC.Platform.Shared.Domain.Access.SystemRoles.Employee);
            await app.Mailbox.WaitForAsync(email);
        }

        using var owner = await app.Accounts.ActivateAsync(email, password);
        for (var i = 0; i < 30; i++)
        {
            using var guesser = app.CreateApiClient();
            using var wrong = await guesser.PostAsync("/api/v1/auth/login", new LoginRequestDto(email, $"Wrong-Password-{i}", RememberMe: false));
            Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        }

        // A new device with the right password gets the answer of a wrong one.
        using var stranger = app.CreateApiClient();
        using var refused = await stranger.PostAsync("/api/v1/auth/login", new LoginRequestDto(email, password, RememberMe: false));
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);

        // The owner's browser signs in as usual.
        var login = await owner.PostAsync<LoginResponseDto>("/api/v1/auth/login", new LoginRequestDto(email, password, RememberMe: false));
        await app.Accounts.CompleteSecondFactorAsync(owner, email, login.Next);
        Assert.Equal(email, owner.Context?.User?.Email);

        // The administrator sees the lock on the card (review R1-T05) and ends it.
        using var administrator = await app.Accounts.AdminAsync();
        var card = await administrator.GetAsync<UserDetailsDto>($"/api/v1/users/{id}");
        Assert.NotNull(card.NewDevicesLockedUntil);
        await ApiClient.ExpectAsync(await administrator.DeleteAsync($"/api/v1/users/{id}/sessions"), HttpStatusCode.NoContent);
        Assert.NotNull((await administrator.GetAsync<UserDetailsDto>($"/api/v1/users/{id}")).NewDevicesLockedUntil);
        await ApiClient.ExpectAsync(await administrator.DeleteAsync($"/api/v1/users/{id}/lockout"), HttpStatusCode.NoContent);
        Assert.Null((await administrator.GetAsync<UserDetailsDto>($"/api/v1/users/{id}")).NewDevicesLockedUntil);
        using var later = app.CreateApiClient();
        var unlocked = await later.PostAsync<LoginResponseDto>("/api/v1/auth/login", new LoginRequestDto(email, password, RememberMe: false));
        Assert.Equal(SignInStep.TwoFactor, unlocked.Next);
    }

    [Fact]
    public async Task A_completed_pending_sign_in_cannot_be_used_again()
    {
        // Review I1: the token of the password step stayed valid after the sign-in it completed, so a copy of it gave a
        // second session with the next code.
        using (await app.Accounts.SignInAsync(Demo.Deputy))
        {
        }

        using var client = app.CreateApiClient();
        await client.PostAsync<LoginResponseDto>("/api/v1/auth/login", new LoginRequestDto(Demo.Deputy, app.DemoPassword, RememberMe: false));
        var pending = client.Cookies.GetCookies(new Uri("https://localhost"))[JwtDefaults.TwoFactorCookie]!;
        await ApiClient.ExpectAsync(await client.PostAsync("/api/v1/auth/login/two-factor", new CodeRequestDto(app.Accounts.NextCode(Demo.Deputy), RememberMe: false)), HttpStatusCode.NoContent);

        using var copy = app.CreateApiClient();
        copy.Cookies.Add(new Cookie(pending.Name, pending.Value, "/", "localhost") { Secure = true, HttpOnly = true });
        await copy.RefreshContextAsync();
        using var replayed = await copy.PostAsync("/api/v1/auth/login/two-factor", new CodeRequestDto(app.Accounts.NextCode(Demo.Deputy), RememberMe: false));
        Assert.Equal(HttpStatusCode.Unauthorized, replayed.StatusCode);
        Assert.Equal("no_pending_sign_in", await ApiClient.ProblemCodeAsync(replayed));
        Assert.Null((await copy.RefreshContextAsync()).User);
    }

    [Fact]
    public async Task A_completed_sign_in_forgets_the_wrong_codes_before_it()
    {
        // Review I1: wrong enrolment codes stayed counted after the sign-in and added up into a lockout later.
        const string email = "wrong.code.first@odc.local";
        using (var admin = await app.Accounts.AdminAsync())
        {
            await UserAdministration.CreateUserAsync(admin, email, "ORG", ODC.Platform.Shared.Domain.Access.SystemRoles.Employee);
            await app.Mailbox.WaitForAsync(email);
        }

        using var client = app.CreateApiClient();
        await ApiClient.ExpectAsync(await client.PostAsync("/api/v1/auth/activation", new ActivationStartRequestDto(email)), HttpStatusCode.OK, HttpStatusCode.NoContent);
        await client.PostAsync<ActivationVerifiedResponseDto>("/api/v1/auth/activation/code", new ActivationCodeRequestDto(await app.Mailbox.WaitForCodeAsync(email)));
        var login = await client.PostAsync<LoginResponseDto>("/api/v1/auth/activation/password", new NewPasswordRequestDto("Wrong-Code-First-3"));
        Assert.Equal(SignInStep.Setup, login.Next);
        var setup = await client.GetAsync<AuthenticatorSetupResponseDto>("/api/v1/auth/login/authenticator");
        var right = Totp.Compute(Totp.DecodeBase32(setup.SharedKey)!, Totp.TimeStep(app.Clock.GetUtcNow())).ToString("D6", System.Globalization.CultureInfo.InvariantCulture);
        using var wrong = await client.PostAsync("/api/v1/auth/login/authenticator", new CodeRequestDto(right == "000000" ? "111111" : "000000", RememberMe: false));
        Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        Assert.Equal(1, await AccessFailedCountAsync(email));

        await app.Accounts.EnrollAsync(client, email);

        Assert.Equal(0, await AccessFailedCountAsync(email));
    }

    [Fact]
    public async Task Parallel_wrong_codes_of_many_pending_sign_ins_check_no_more_than_five()
    {
        // Review R1-Q01: the hold was per pending sign-in and Identity counted failures in memory, so every right password
        // gave a new pending sign-in and parallel codes lost their counts: about fifty guesses instead of five.
        const string email = "parallel.codes@odc.local";
        const string password = "Parallel-Codes-Password-8";
        await CreateAccountAsync(email);
        using (await app.Accounts.ActivateAsync(email, password))
        {
        }

        var pending = new List<ApiClient>();
        try
        {
            for (var i = 0; i < 12; i++)
            {
                var client = app.CreateApiClient();
                pending.Add(client);
                var login = await client.PostAsync<LoginResponseDto>("/api/v1/auth/login", new LoginRequestDto(email, password, RememberMe: false));
                Assert.Equal(SignInStep.TwoFactor, login.Next);
            }

            // A used code: always wrong.
            var wrong = app.Accounts.LastCode(email);
            var answers = await Task.WhenAll(pending.Select(async client =>
            {
                using var response = await client.PostAsync("/api/v1/auth/login/two-factor", new CodeRequestDto(wrong, RememberMe: false));
                return response.StatusCode == HttpStatusCode.BadRequest ? "wrong" : await ApiClient.ProblemCodeAsync(response);
            }));

            Assert.Equal(4, answers.Count(static a => a == "wrong"));
            Assert.Equal(8, answers.Count(static a => a == "locked_out"));
            Assert.Equal(5, await AccessFailedCountAsync(email));

            // The owner hears of the lock once, however many requests ran into it (review R1-V03), and once that somebody
            // knows the password (audit AUTH-03).
            string?[] notices = [(await app.Mailbox.WaitForAsync(email)).Subject, (await app.Mailbox.WaitForAsync(email)).Subject];
            Assert.Equal(["Вхід до КОД тимчасово заблоковано", "Невдала спроба входу до КОД із Вашим паролем"], notices.Order(StringComparer.Ordinal));
            await app.MailSettledAsync();
            Assert.False(app.Mailbox.HasMailTo(email));

            // Even the right code is refused now, in every pending sign-in.
            using var right = await pending[0].PostAsync("/api/v1/auth/login/two-factor", new CodeRequestDto(app.Accounts.NextCode(email), RememberMe: false));
            Assert.Equal("locked_out", await ApiClient.ProblemCodeAsync(right));
            Assert.Null((await pending[0].RefreshContextAsync()).User);
        }
        finally
        {
            pending.ForEach(static client => client.Dispose());
        }
    }

    [Fact]
    public async Task A_new_pending_sign_in_after_the_right_password_does_not_renew_the_wrong_codes()
    {
        const string email = "fresh.token@odc.local";
        const string password = "Fresh-Token-Password-6";
        await CreateAccountAsync(email);
        using (await app.Accounts.ActivateAsync(email, password))
        {
        }

        using var client = app.CreateApiClient();
        var wrong = app.Accounts.LastCode(email);
        await client.PostAsync<LoginResponseDto>("/api/v1/auth/login", new LoginRequestDto(email, password, RememberMe: false));
        for (var i = 0; i < 4; i++)
        {
            using var guess = await client.PostAsync("/api/v1/auth/login/two-factor", new CodeRequestDto(wrong, RememberMe: false));
            Assert.Equal(HttpStatusCode.BadRequest, guess.StatusCode);
        }

        // The right password again: a new pending sign-in, but the same allowance — one code left.
        await client.PostAsync<LoginResponseDto>("/api/v1/auth/login", new LoginRequestDto(email, password, RememberMe: false));
        using var fifth = await client.PostAsync("/api/v1/auth/login/two-factor", new CodeRequestDto(wrong, RememberMe: false));
        Assert.Equal("locked_out", await ApiClient.ProblemCodeAsync(fifth));
        Assert.Equal(5, await AccessFailedCountAsync(email));

        // Locked out: the password step answers like a wrong password.
        using var again = await client.PostAsync("/api/v1/auth/login", new LoginRequestDto(email, password, RememberMe: false));
        Assert.Equal(HttpStatusCode.BadRequest, again.StatusCode);
    }

    [Fact]
    public async Task A_known_device_is_judged_by_its_own_allowance_which_lasts_until_the_next_sign_in()
    {
        // Review R1-Q03: the owner's own browser waited like an anonymous source after five wrong passwords. Review R1-Q02:
        // a stolen device cookie bought ten guesses every hour for half a year; now ten for its whole life.
        const string email = "own.allowance@odc.local";
        const string password = "Own-Allowance-Password-2";
        await CreateAccountAsync(email);
        using var owner = await app.Accounts.ActivateAsync(email, password);

        // Signed out, the browser stays known. (The attempts of a signed-in person count against RateLimits:Account, 20 a
        // minute of real time, wherever they come from.)
        using (var signOut = await owner.PostAsync("/api/v1/auth/logout", null))
        {
            await ApiClient.ExpectAsync(signOut, HttpStatusCode.NoContent, HttpStatusCode.OK);
        }

        await owner.RefreshContextAsync();

        // The known browser: ten wrong passwords, none of them waits.
        for (var i = 0; i < 10; i++)
        {
            using var wrong = await owner.PostAsync("/api/v1/auth/login", new LoginRequestDto(email, $"Wrong-Password-{i}", RememberMe: false));
            Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        }

        // Its allowance is used up: from now on it counts as unknown, slowed down like any source. The same browser goes on
        // from another address at each step (a laptop in another network): one address may post only so many sign-in
        // requests a minute of real time (RateLimits:AnonymousAccount), which the test clock does not move.
        using var second = await MovedElsewhereAsync(owner);
        await ExpectSourceWaitsAsync(second, email);

        // An hour later (and the source's wait over) it is still unknown: the allowance does not come back.
        app.Clock.Advance(TimeSpan.FromHours(2));
        using var third = await MovedElsewhereAsync(second);
        await ExpectSourceWaitsAsync(third, email);

        // A completed sign-in makes it known again, with a fresh allowance.
        app.Clock.Advance(TimeSpan.FromMinutes(5));
        using var fourth = await MovedElsewhereAsync(third);
        var login = await fourth.PostAsync<LoginResponseDto>("/api/v1/auth/login", new LoginRequestDto(email, password, RememberMe: false));
        await app.Accounts.CompleteSecondFactorAsync(fourth, email, login.Next);
        for (var i = 0; i < 7; i++)
        {
            using var wrong = await fourth.PostAsync("/api/v1/auth/login", new LoginRequestDto(email, $"Wrong-Again-{i}", RememberMe: false));
            Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        }
    }

    [Fact]
    public async Task Requests_without_a_sign_in_are_refused()
    {
        using var client = app.CreateApiClient();

        using var response = await client.GetAsync("/api/v1/documents");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    /// <summary>
    /// Reads the <c>detail</c> of a problem details answer.
    /// </summary>
    /// <param name="response">The response.</param>
    /// <returns>The detail.</returns>
    private static async Task<string> Detail(HttpResponseMessage response)
    {
        using var document = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return document.RootElement.GetProperty("detail").GetString() ?? string.Empty;
    }

    /// <summary>
    /// Expects a client to be slowed down like an unknown source: five wrong passwords answered, the sixth told to wait.
    /// </summary>
    /// <param name="client">The client.</param>
    /// <param name="email">The address it types.</param>
    /// <returns>A task.</returns>
    private static async Task ExpectSourceWaitsAsync(ApiClient client, string email)
    {
        for (var i = 0; i < 5; i++)
        {
            using var wrong = await client.PostAsync("/api/v1/auth/login", new LoginRequestDto(email, $"Unknown-Wrong-{i}", RememberMe: false));
            Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        }

        using var waits = await client.PostAsync("/api/v1/auth/login", new LoginRequestDto(email, "Unknown-Wrong-Last", RememberMe: false));
        Assert.Equal(HttpStatusCode.TooManyRequests, waits.StatusCode);
        Assert.Equal("sign_in_delayed", await ApiClient.ProblemCodeAsync(waits));
    }

    /// <summary>
    /// The same browser at another remote address: a new client with every cookie of the given one (the device cookie
    /// too) and a fresh antiforgery token.
    /// </summary>
    /// <param name="browser">The browser.</param>
    /// <returns>The browser at its new address.</returns>
    private async Task<ApiClient> MovedElsewhereAsync(ApiClient browser)
    {
        var moved = app.CreateApiClient();
        foreach (Cookie cookie in browser.Cookies.GetAllCookies())
        {
            moved.Cookies.Add(cookie);
        }

        await moved.RefreshContextAsync();
        return moved;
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
    /// Reads the wrong second-factor codes counted on an account.
    /// </summary>
    /// <param name="email">The account's e-mail.</param>
    /// <returns>The count.</returns>
    private Task<int> AccessFailedCountAsync(string email)
        => app.InScopeAsync(async services => (await services.GetRequiredService<UserManager<User>>().FindByEmailAsync(email))!.AccessFailedCount);
}
