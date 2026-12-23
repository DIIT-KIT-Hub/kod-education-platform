using System.Net;
using System.Text.Json.Nodes;
using ODC.Modules.Identity.Auth.Commands.ConfirmStepUpWithPasskey;
using ODC.Modules.Identity.Auth.Commands.SignInWithPasskey;
using ODC.Modules.Identity.Auth.Dtos;
using ODC.Modules.Identity.Profile.Commands.AddPasskey;
using ODC.Modules.Identity.Profile.Queries.ListPasskeys;
using ODC.Modules.People.Audit.Queries.ListAuditEntries;
using ODC.Modules.People.Users.Queries.GetUser;
using ODC.SharedKernel.Paging;

namespace ODC.IntegrationTests.Modules.Identity;

/// <summary>
/// Passkeys through the real endpoints and cookies, with an authenticator written for the tests: adding one needs the
/// authenticator's code, it signs in without the password and the code, every challenge answers once and only for what it
/// was issued, and neither a removed passkey nor one of a reset account signs in.
/// </summary>
/// <param name="app">The application.</param>
[Collection(IntegrationCollection.Name)]
public sealed class PasskeyTests(OdcApplication app)
{
    /// <summary>
    /// The passkeys of the signed-in person.
    /// </summary>
    private const string Passkeys = "/api/v1/profile/passkeys";

    /// <summary>
    /// The password of the accounts.
    /// </summary>
    private const string Password = "Passkey-Lantern-Harbour-26";

    [Fact]
    public async Task A_passkey_signs_in_without_the_password_and_the_code()
    {
        const string email = "passkey.owner@odc.local";
        var id = await CreateAccountAsync(email);
        using var owner = await app.Accounts.ActivateAsync(email, Password);
        using var passkey = new SoftwarePasskey();

        // A valid session alone adds nothing, and a code is used once.
        using var wrongCode = await owner.PostAsync(Passkeys + "/options", new StepUpRequestDto("000000"));
        Assert.Equal(HttpStatusCode.BadRequest, wrongCode.StatusCode);
        var creation = await OptionsAsync(owner, email);
        Assert.Equal("localhost", JsonNode.Parse(creation)!["rp"]!["id"]!.GetValue<string>());
        Assert.Equal("required", JsonNode.Parse(creation)!["authenticatorSelection"]!["userVerification"]!.GetValue<string>());
        Assert.Equal("required", JsonNode.Parse(creation)!["authenticatorSelection"]!["residentKey"]!.GetValue<string>());
        var answer = passkey.Register(creation);
        await ApiClient.ExpectAsync(await owner.PostAsync(Passkeys, new NewPasskeyRequestDto(answer, "  Робочий ноутбук  ")), HttpStatusCode.NoContent);

        var added = Assert.Single(await owner.GetAsync<List<PasskeyDto>>(Passkeys));
        Assert.Equal("Робочий ноутбук", added.Name);
        Assert.Null(added.LastUsedAt);
        Assert.Contains("Робочий ноутбук", (await app.Mailbox.WaitForAsync(email)).TextBody, StringComparison.Ordinal);

        // The answer was used: the challenge is gone.
        using var again = await owner.PostAsync(Passkeys, new NewPasskeyRequestDto(answer, "Ще раз"));
        Assert.Equal("passkey_not_added", await ApiClient.ProblemCodeAsync(again));

        using var elsewhere = app.CreateApiClient();
        using var signedIn = await SignInAsync(elsewhere, passkey);
        Assert.Equal(HttpStatusCode.NoContent, signedIn.StatusCode);
        Assert.Equal(email, (await elsewhere.RefreshContextAsync()).User?.Email);
        Assert.NotNull(Assert.Single(await elsewhere.GetAsync<List<PasskeyDto>>(Passkeys)).LastUsedAt);

        using var admin = await app.Accounts.AdminAsync();
        Assert.Equal(1, (await admin.GetAsync<UserDetailsDto>($"/api/v1/users/{id}")).PasskeyCount);
        var trail = await admin.GetAsync<PagedResult<AuditEntryDto>>($"/api/v1/audit-entries?trail=platform&Search={Uri.EscapeDataString("Робочий ноутбук")}&PageSize=20");
        Assert.Equal(["auth.passkey-added", "auth.sign-in"], trail.Items.Select(static e => e.Action).Order(StringComparer.Ordinal));
        var unnamed = await admin.GetAsync<PagedResult<AuditEntryDto>>("/api/v1/audit-entries?trail=platform&category=data&PageSize=100");
        var nameless = unnamed.Items.Where(static e => e.Details?.Contains("Passkey", StringComparison.Ordinal) == true).SelectMany(static e => e.Changes ?? []);

        // What every sign-in and every code leaves without a name of its own: the account's moment of change and the marker
        // of the code used. A passkey itself never changes there.
        Assert.All(nameless, static c => Assert.True(
            (c.Entity, string.Join(',', c.Changed ?? [])) is ("User", "UpdatedAt") or ("IdentityUserToken", "Value"),
            $"{c.Entity} {c.State}: {string.Join(", ", c.Changed ?? [])}"));

        // Removed: it signs in no more, and the owner hears of it.
        await ApiClient.ExpectAsync(await owner.DeleteAsync($"{Passkeys}/{added.Id}"), HttpStatusCode.NoContent);
        Assert.Empty(await owner.GetAsync<List<PasskeyDto>>(Passkeys));
        Assert.Contains("видалено ключ доступу", (await app.Mailbox.WaitForAsync(email)).TextBody, StringComparison.Ordinal);
        using var removed = await SignInAsync(app.CreateApiClient(), passkey);
        Assert.Equal("passkey_failed", await ApiClient.ProblemCodeAsync(removed));
    }

    [Fact]
    public async Task A_sign_in_is_refused_unless_the_answer_is_this_browsers_this_sites_and_a_verified_persons()
    {
        const string email = "passkey.hostile@odc.local";
        await CreateAccountAsync(email);
        using var owner = await app.Accounts.ActivateAsync(email, Password);
        using var passkey = new SoftwarePasskey { Counter = 5 };
        await AddAsync(owner, email, passkey);

        // Another site, a host of another site, a device that did not ask the person, another account named, another key.
        passkey.Origin = "https://localhost.example.com";
        await RefusedAsync(passkey);
        passkey.Origin = "http://localhost";
        await RefusedAsync(passkey);
        passkey.Origin = "https://localhost";
        passkey.Host = "example.com";
        await RefusedAsync(passkey);
        passkey.Host = "localhost";
        passkey.VerifiesPerson = false;
        await RefusedAsync(passkey);
        passkey.VerifiesPerson = true;
        var handle = passkey.UserHandle;
        passkey.UserHandle = System.Buffers.Text.Base64Url.EncodeToString(System.Text.Encoding.UTF8.GetBytes(Guid.NewGuid().ToString()));
        await RefusedAsync(passkey);
        passkey.UserHandle = handle;
        using var unknown = new SoftwarePasskey { UserHandle = handle };
        await RefusedAsync(unknown);

        // The counter did not grow since the registration: a copy of the key.
        await RefusedAsync(passkey);
        passkey.Counter = 6;

        // An answer sent by another browser, sent twice, sent too late, or no answer at all.
        using var mine = app.CreateApiClient();
        var options = (await mine.PostAsync<PasskeyOptionsDto>("/api/v1/auth/login/passkey/options", null)).Options;
        Assert.DoesNotContain("allowCredentials\":[{", options, StringComparison.Ordinal);
        var answer = new PasskeySignInRequestDto(passkey.SignIn(options), RememberMe: false);
        using var other = app.CreateApiClient();
        Assert.Equal("passkey_failed", await ApiClient.ProblemCodeAsync(await other.PostAsync("/api/v1/auth/login/passkey", answer)));
        var cookie = mine.Cookies.GetCookies(new Uri("https://localhost"))["__Host-Http-odc.passkey"]!.Value;
        await ApiClient.ExpectAsync(await mine.PostAsync("/api/v1/auth/login/passkey", answer), HttpStatusCode.NoContent);
        using var copy = app.CreateApiClient();
        copy.Cookies.Add(new Uri("https://localhost"), new Cookie("__Host-Http-odc.passkey", cookie, "/") { Secure = true });
        Assert.Equal("passkey_failed", await ApiClient.ProblemCodeAsync(await copy.PostAsync("/api/v1/auth/login/passkey", answer)));

        passkey.Counter = 7;
        using var late = app.CreateApiClient();
        var lateAnswer = passkey.SignIn((await late.PostAsync<PasskeyOptionsDto>("/api/v1/auth/login/passkey/options", null)).Options);
        app.Clock.Advance(TimeSpan.FromMinutes(6));
        Assert.Equal("passkey_failed", await ApiClient.ProblemCodeAsync(await late.PostAsync("/api/v1/auth/login/passkey", new PasskeySignInRequestDto(lateAnswer, RememberMe: false))));
        foreach (var nonsense in new[] { "{}", "null", "[]", "not json" })
        {
            using var client = app.CreateApiClient();
            await client.PostAsync<PasskeyOptionsDto>("/api/v1/auth/login/passkey/options", null);
            Assert.Equal("passkey_failed", await ApiClient.ProblemCodeAsync(await client.PostAsync("/api/v1/auth/login/passkey", new PasskeySignInRequestDto(nonsense, RememberMe: false))));
        }
    }

    [Fact]
    public async Task Removing_a_passkey_needs_a_fresh_confirmation_which_a_passkey_gives_too()
    {
        // Audit AUTH-04: a session left open was enough to take the owner's passkey away.
        const string email = "passkey.step.up@odc.local";
        await CreateAccountAsync(email);
        using var owner = await app.Accounts.ActivateAsync(email, Password);
        using var passkey = new SoftwarePasskey();
        await AddAsync(owner, email, passkey);
        var id = Assert.Single(await owner.GetAsync<List<PasskeyDto>>(Passkeys)).Id;
        app.Clock.Advance(TimeSpan.FromMinutes(11));

        using var refused = await owner.DeleteAsync($"{Passkeys}/{id}");
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        Assert.Equal("step_up_required", await ApiClient.ProblemCodeAsync(refused));

        // The challenge of a sign-in confirms nothing here.
        var signIn = await owner.PostAsync<PasskeyOptionsDto>("/api/v1/auth/login/passkey/options", null);
        using var mixed = await owner.PostAsync("/api/v1/auth/step-up/passkey", new PasskeyStepUpRequestDto(passkey.SignIn(signIn.Options)));
        Assert.Equal("passkey_failed", await ApiClient.ProblemCodeAsync(mixed));

        var options = await owner.PostAsync<PasskeyOptionsDto>("/api/v1/auth/step-up/passkey/options", null);
        await ApiClient.ExpectAsync(await owner.PostAsync("/api/v1/auth/step-up/passkey", new PasskeyStepUpRequestDto(passkey.SignIn(options.Options))), HttpStatusCode.NoContent);
        await ApiClient.ExpectAsync(await owner.DeleteAsync($"{Passkeys}/{id}"), HttpStatusCode.NoContent);
        Assert.Empty(await owner.GetAsync<List<PasskeyDto>>(Passkeys));
    }

    [Fact]
    public async Task A_challenge_of_a_sign_in_adds_no_passkey_and_one_passkey_belongs_to_one_account()
    {
        const string email = "passkey.first@odc.local";
        const string second = "passkey.second@odc.local";
        await CreateAccountAsync(email);
        await CreateAccountAsync(second);
        using var owner = await app.Accounts.ActivateAsync(email, Password);
        using var other = await app.Accounts.ActivateAsync(second, Password);
        using var passkey = new SoftwarePasskey();

        // The challenge of a sign-in needs no code, so it must not stand in for the one the code was asked for.
        var options = JsonNode.Parse((await owner.PostAsync<PasskeyOptionsDto>("/api/v1/auth/login/passkey/options", null)).Options)!;
        options["user"] = new JsonObject { ["id"] = "YQ" };
        using var withoutCode = await owner.PostAsync(Passkeys, new NewPasskeyRequestDto(passkey.Register(options.ToJsonString()), "Без коду"));
        Assert.Equal("passkey_not_added", await ApiClient.ProblemCodeAsync(withoutCode));

        // A device that did not verify the person is no second factor.
        passkey.VerifiesPerson = false;
        using var unverified = await owner.PostAsync(Passkeys, new NewPasskeyRequestDto(passkey.Register(await OptionsAsync(owner, email)), "Без перевірки"));
        Assert.Equal("passkey_not_added", await ApiClient.ProblemCodeAsync(unverified));
        passkey.VerifiesPerson = true;
        await AddAsync(owner, email, passkey);

        using var taken = await other.PostAsync(Passkeys, new NewPasskeyRequestDto(passkey.Register(await OptionsAsync(other, second)), "Чужий"));
        Assert.Equal("passkey_not_added", await ApiClient.ProblemCodeAsync(taken));
        Assert.Empty(await other.GetAsync<List<PasskeyDto>>(Passkeys));

        // Nobody removes a passkey of another account.
        var mine = Assert.Single(await owner.GetAsync<List<PasskeyDto>>(Passkeys));
        using var foreign = await other.DeleteAsync($"{Passkeys}/{mine.Id}");
        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        Assert.Single(await owner.GetAsync<List<PasskeyDto>>(Passkeys));
    }

    [Theory]
    [InlineData("password-resets", "passkey.password@odc.local")]
    [InlineData("authenticator", "passkey.authenticator@odc.local")]
    public async Task An_administrators_reset_removes_the_passkeys(string reset, string email)
    {
        var id = await CreateAccountAsync(email);
        using var owner = await app.Accounts.ActivateAsync(email, Password);
        using var passkey = new SoftwarePasskey();
        await AddAsync(owner, email, passkey);

        using var admin = await app.Accounts.AdminAsync();
        using var done = reset == "authenticator"
            ? await admin.DeleteAsync($"/api/v1/users/{id}/authenticator")
            : await admin.PostAsync($"/api/v1/users/{id}/{reset}", null);
        Assert.True(done.IsSuccessStatusCode);
        Assert.Contains("ключі доступу, якщо Ви їх додавали, видалено", (await app.Mailbox.WaitForAsync(email)).TextBody, StringComparison.Ordinal);
        Assert.Equal(0, (await admin.GetAsync<UserDetailsDto>($"/api/v1/users/{id}")).PasskeyCount);
        await RefusedAsync(passkey);
    }

    [Fact]
    public async Task A_blocked_account_does_not_sign_in_and_ended_sessions_leave_the_passkey()
    {
        const string email = "passkey.blocked@odc.local";
        var id = await CreateAccountAsync(email);
        using var owner = await app.Accounts.ActivateAsync(email, Password);
        using var passkey = new SoftwarePasskey();
        await AddAsync(owner, email, passkey);

        using var admin = await app.Accounts.AdminAsync();
        await ApiClient.ExpectAsync(await admin.DeleteAsync($"/api/v1/users/{id}/sessions"), HttpStatusCode.NoContent);
        using var elsewhere = app.CreateApiClient();
        using var signedIn = await SignInAsync(elsewhere, passkey);
        Assert.Equal(HttpStatusCode.NoContent, signedIn.StatusCode);

        await ApiClient.ExpectAsync(await admin.PutAsync($"/api/v1/users/{id}/status", new ODC.Modules.People.Users.Commands.SetUserStatus.UserStatusRequestDto(false)), HttpStatusCode.NoContent);
        await RefusedAsync(passkey);
    }

    /// <summary>
    /// Signs in with a passkey.
    /// </summary>
    /// <param name="client">The browser.</param>
    /// <param name="passkey">The passkey.</param>
    /// <returns>The answer.</returns>
    private static async Task<HttpResponseMessage> SignInAsync(ApiClient client, SoftwarePasskey passkey)
    {
        var options = await client.PostAsync<PasskeyOptionsDto>("/api/v1/auth/login/passkey/options", null);
        return await client.PostAsync("/api/v1/auth/login/passkey", new PasskeySignInRequestDto(passkey.SignIn(options.Options), RememberMe: false));
    }

    /// <summary>
    /// Expects a new browser's sign-in with a passkey to be refused like every other.
    /// </summary>
    /// <param name="passkey">The passkey.</param>
    /// <returns>A task.</returns>
    private async Task RefusedAsync(SoftwarePasskey passkey)
    {
        using var client = app.CreateApiClient();
        using var response = await SignInAsync(client, passkey);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("passkey_failed", await ApiClient.ProblemCodeAsync(response));
        Assert.Null((await client.RefreshContextAsync()).User);
    }

    /// <summary>
    /// Confirms the authenticator's code and reads the options of a new passkey.
    /// </summary>
    /// <param name="owner">The signed-in person.</param>
    /// <param name="email">Their e-mail.</param>
    /// <returns>The options.</returns>
    private async Task<string> OptionsAsync(ApiClient owner, string email)
        => (await owner.PostAsync<PasskeyOptionsDto>(Passkeys + "/options", new StepUpRequestDto(app.Accounts.NextCode(email)))).Options;

    /// <summary>
    /// Adds a passkey and takes the notice out of the mailbox.
    /// </summary>
    /// <param name="owner">The signed-in person.</param>
    /// <param name="email">Their e-mail.</param>
    /// <param name="passkey">The passkey.</param>
    /// <returns>A task.</returns>
    private async Task AddAsync(ApiClient owner, string email, SoftwarePasskey passkey)
    {
        var answer = passkey.Register(await OptionsAsync(owner, email));
        await ApiClient.ExpectAsync(await owner.PostAsync(Passkeys, new NewPasskeyRequestDto(answer, "Телефон")), HttpStatusCode.NoContent);
        await app.Mailbox.WaitForAsync(email);
    }

    /// <summary>
    /// Creates an account waiting for activation and takes its invitation out of the mailbox.
    /// </summary>
    /// <param name="email">The e-mail.</param>
    /// <returns>The account.</returns>
    private async Task<Guid> CreateAccountAsync(string email)
    {
        using var admin = await app.Accounts.AdminAsync();
        var id = await UserAdministration.CreateUserAsync(admin, email, "ORG", ODC.Platform.Shared.Domain.Access.SystemRoles.Employee);
        await app.Mailbox.WaitForAsync(email);
        return id;
    }
}
