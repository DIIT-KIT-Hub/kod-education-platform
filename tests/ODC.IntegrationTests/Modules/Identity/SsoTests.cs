using System.Net;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ODC.Modules.Identity.Auth.Dtos;
using ODC.Modules.Identity.Auth.Sso.Commands.StartSso;
using ODC.Modules.Identity.Auth.Sso.Dtos;
using ODC.Modules.Identity.Auth.Sso.Queries.ListSignInProviders;
using ODC.Modules.Identity.Auth.Sso.Queries.ListSsoProviders;
using ODC.Modules.Identity.Auth.Sso.Services;
using ODC.Modules.Identity.Profile.Queries.ListSignInLinks;
using ODC.Modules.People.Audit.Dtos;
using ODC.Modules.People.Users.Commands.SetUserStatus;
using ODC.Modules.People.Users.Queries.ListUserSignInLinks;
using ODC.Platform.Endpoints;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Domain.Access;
using ODC.SharedKernel.Paging;

namespace ODC.IntegrationTests.Modules.Identity;

/// <summary>
/// The sign-in through the provider of an organization, with a provider in the test's process: it takes the place of the
/// password alone, the authenticator is asked for as ever; the answer counts once and in the browser that asked; an account is
/// linked, activated or refused by the rules, and only a platform administrator with a fresh confirmation sets a provider up.
/// </summary>
/// <param name="app">The application.</param>
[Collection(IntegrationCollection.Name)]
public sealed class SsoTests(OdcApplication app)
{
    /// <summary>
    /// The administration of the providers.
    /// </summary>
    private const string Providers = "/api/v1/sign-in-providers";

    /// <summary>
    /// The person's own links.
    /// </summary>
    private const string Links = "/api/v1/profile/sign-in-links";

    /// <summary>
    /// The password of the accounts that have one.
    /// </summary>
    private const string Password = "Provider-Lantern-Harbour-26";

    [Fact]
    public async Task An_invited_person_is_activated_by_the_provider_and_still_needs_the_authenticator()
    {
        using var admin = await app.Accounts.AdminAsync();
        var domain = NewDomain();
        var provider = await CreateProviderAsync(admin, domain);
        var email = $"invited@{domain}";
        var id = await UserAdministration.CreateUserAsync(admin, email, "ORG", SystemRoles.Employee);
        await app.Mailbox.WaitForAsync(email);

        using var browser = app.CreateApiClient();
        Assert.Contains(await browser.GetAsync<List<SsoProviderDto>>("/api/v1/auth/sso/providers"), p => p.Id == provider);
        using var start = await browser.PostAsync($"/api/v1/auth/sso/{provider}/start", new SsoStartRequestDto("/documents?tab=mine", RememberMe: true));
        var url = (await ApiClient.ReadAsync<SsoStartDto>(start)).AuthorizationUrl;

        // The one cookie that comes back with a navigation from another site.
        var cookie = Assert.Single(start.Headers.GetValues("Set-Cookie"), static c => c.StartsWith(SsoCeremonies.CookieName + "=", StringComparison.Ordinal)).ToLowerInvariant();
        string[] attributes = ["path=/", "secure", "httponly", "samesite=lax"];
        Assert.All(attributes, attribute => Assert.Contains(attribute, cookie, StringComparison.Ordinal));

        var next = await AnswerAsync(browser, app.IdentityProvider.Approve(url, "invited-1", email));
        Assert.Equal("/account/setup-authenticator", next.Path);
        Assert.Equal("/documents?tab=mine", next.Query["returnUrl"]);
        Assert.Equal("1", next.Query["rememberMe"]);

        // Nobody is signed in before the second factor.
        Assert.Null((await browser.RefreshContextAsync()).User);
        await app.Accounts.EnrollAsync(browser, email);
        Assert.Equal(email, (await browser.RefreshContextAsync()).User?.Email);
        var notice = await app.Mailbox.WaitForAsync(email);
        Assert.Contains("вхід через провайдера", notice.Subject, StringComparison.Ordinal);
        await Accounts.EnsurePhotoAsync(browser);

        // The next time the authenticator's code.
        using var elsewhere = app.CreateApiClient();
        var again = await SignInAsync(elsewhere, provider, "invited-1", email);
        Assert.Equal("/account/login-2fa", again.Path);
        await app.Accounts.CompleteSecondFactorAsync(elsewhere, email, SignInStep.TwoFactor);
        Assert.Equal(email, elsewhere.Context?.User?.Email);

        // Another person of the provider with the same address is not this one.
        using var stranger = app.CreateApiClient();
        Assert.Equal("sso_failed", (await SignInAsync(stranger, provider, "invited-2", email)).Query["sso"]);

        var trail = await admin.GetAsync<PagedResult<AuditEntryDto>>($"/api/v1/audit-entries?trail=platform&Action=auth.&PageSize=100");
        Assert.Contains(trail.Items, e => e.Action == "auth.sso-linked" && e.UserId == id);
        Assert.Contains(trail.Items, e => e.Action == "auth.account-activated" && e.UserId == id);

        // Both completed sign-ins name the provider they began at.
        var signedIn = trail.Items.Where(e => e.Action == "auth.sign-in" && e.UserId == id).Select(static e => e.Details).ToList();
        Assert.Equal(2, signedIn.Count);
        Assert.All(signedIn, static details => Assert.Matches("^Вхід через «.+» \\(OpenID Connect\\) \\+ (новий )?автентифікатор$", details));

        // The owner sees the link and detaches it; so does the administrator on the card.
        var link = Assert.Single(await elsewhere.GetAsync<List<SignInLinkDto>>(Links));
        Assert.Equal(provider.ToString(), link.Provider);
        Assert.Single(await admin.GetAsync<List<UserSignInLinkDto>>($"/api/v1/users/{id}/sign-in-links"));
        await ApiClient.ExpectAsync(await elsewhere.DeleteAsync($"{Links}/{link.Provider}"), HttpStatusCode.NoContent);
        await ApiClient.ExpectAsync(await elsewhere.DeleteAsync($"{Links}/{link.Provider}"), HttpStatusCode.NotFound);
        Assert.Empty(await admin.GetAsync<List<UserSignInLinkDto>>($"/api/v1/users/{id}/sign-in-links"));

        await DeleteProviderAsync(admin, provider);
    }

    [Fact]
    public async Task An_answer_counts_once_and_only_in_the_browser_that_asked()
    {
        using var admin = await app.Accounts.AdminAsync();
        var domain = NewDomain();
        var provider = await CreateProviderAsync(admin, domain);
        var email = $"answers@{domain}";
        await UserAdministration.CreateUserAsync(admin, email, "ORG", SystemRoles.Employee);

        using var browser = app.CreateApiClient();
        var answer = app.IdentityProvider.Approve(await StartAsync(browser, provider), "answers-1", email);

        // Another browser, another state, the provider's own refusal: nothing of the answer comes back in the address.
        using var another = app.CreateApiClient();
        Assert.Equal("sso_failed", (await AnswerAsync(another, answer)).Query["sso"]);
        Assert.Equal("sso_failed", (await AnswerAsync(browser, "/api/v1/auth/sso/callback?code=1&state=wrong")).Query["sso"]);
        Assert.Equal("sso_failed", (await AnswerAsync(browser, "/api/v1/auth/sso/callback")).Query["sso"]);

        // The right answer still counts, once.
        var cookies = browser.Cookies.GetCookieHeader(new Uri("https://localhost"));
        Assert.Equal("/account/setup-authenticator", (await AnswerAsync(browser, answer)).Path);
        using var replayed = app.CreateApiClient();
        foreach (var pair in cookies.Split("; "))
        {
            var parts = pair.Split('=', 2);
            replayed.Cookies.Add(new Uri("https://localhost"), new Cookie(parts[0], parts[1], "/") { Secure = true });
        }

        Assert.Equal("sso_failed", (await AnswerAsync(replayed, answer)).Query["sso"]);

        using var refused = app.CreateApiClient();
        var state = QueryHelpers.ParseQuery(new Uri(await StartAsync(refused, provider)).Query)["state"].ToString();
        var told = await AnswerAsync(refused, $"/api/v1/auth/sso/callback?error=access_denied&error_description=reflected&state={state}");
        Assert.Equal("sso_failed", told.Query["sso"]);
        Assert.Equal("sso", Assert.Single(told.Query.Keys));

        // Later than ten minutes.
        using var late = app.CreateApiClient();
        var tooLate = app.IdentityProvider.Approve(await StartAsync(late, provider), "answers-1", email);
        app.Clock.Advance(SsoCeremonies.Lifetime + TimeSpan.FromSeconds(1));
        Assert.Equal("sso_failed", (await AnswerAsync(late, tooLate)).Query["sso"]);

        // A provider that does not answer.
        using var unlucky = app.CreateApiClient();
        app.IdentityProvider.IsDown = true;
        try
        {
            Assert.Equal("sso_unavailable", (await SignInAsync(unlucky, provider, "answers-1", email)).Query["sso"]);
        }
        finally
        {
            app.IdentityProvider.IsDown = false;
        }

        using var hostile = app.CreateApiClient();
        Assert.Equal("sso_failed", (await SignInAsync(hostile, provider, "answers-1", email, static claims => claims["email_verified"] = false)).Query["sso"]);

        using var fresh = await app.Accounts.AdminAsync();
        await DeleteProviderAsync(fresh, provider);
        using var gone = await browser.PostAsync($"/api/v1/auth/sso/{provider}/start", new SsoStartRequestDto(null, null));
        Assert.Equal(HttpStatusCode.NotFound, gone.StatusCode);
    }

    [Fact]
    public async Task Only_an_active_account_with_a_proved_address_and_without_the_platforms_powers_is_linked()
    {
        const string email = "sso.linked@odc.local";
        using var admin = await app.Accounts.AdminAsync();
        var id = await UserAdministration.CreateUserAsync(admin, email, "ORG", SystemRoles.Employee);
        await app.Mailbox.WaitForAsync(email);
        using var owner = await app.Accounts.ActivateAsync(email, Password);
        var provider = await CreateProviderAsync(admin, "odc.local");

        // Nobody is made an account, and whoever runs the provider becomes no administrator of the platform.
        Assert.Equal("sso_no_account", (await TryAsync(provider, "nobody", $"nobody-{Guid.NewGuid():N}@odc.local")).Query["sso"]);
        Assert.Equal("sso_failed", (await TryAsync(provider, "administrator", OdcApplication.AdminEmail)).Query["sso"]);

        // An address nobody proved may be somebody else's.
        await SetConfirmedAsync(id, confirmed: false);
        Assert.Equal("sso_failed", (await TryAsync(provider, "linked", email)).Query["sso"]);
        await SetConfirmedAsync(id, confirmed: true);
        Assert.Equal("/account/login-2fa", (await TryAsync(provider, "linked", email)).Path);

        // The identifier decides from then on, whatever address the provider names.
        Assert.Equal("/account/login-2fa", (await TryAsync(provider, "linked", "renamed@odc.local")).Path);

        using var block = await admin.PutAsync($"/api/v1/users/{id}/status", new UserStatusRequestDto(false));
        await ApiClient.ExpectAsync(block, HttpStatusCode.NoContent);
        Assert.Equal("sso_failed", (await TryAsync(provider, "linked", email)).Query["sso"]);

        // A domain taken from the provider takes the links of its people.
        await ApiClient.ExpectAsync(await SignInProviderAdministration.UpdateAsync(admin, provider, Settings(NewDomain(), secret: null)), HttpStatusCode.NoContent);
        Assert.Empty(await admin.GetAsync<List<UserSignInLinkDto>>($"/api/v1/users/{id}/sign-in-links"));
        await DeleteProviderAsync(admin, provider);
    }

    [Fact]
    public async Task Only_a_platform_administrator_with_a_fresh_confirmation_sets_a_provider_up()
    {
        using var director = await app.Accounts.SignInAsync(Demo.Director);
        using var refused = await director.GetAsync(Providers);
        Assert.Equal("permission_required", await ApiClient.ProblemCodeAsync(refused));

        using var admin = await app.Accounts.AdminAsync();
        var domain = NewDomain();
        var provider = await CreateProviderAsync(admin, domain);

        // The secret is never shown, and the address to register is the cabinet's one.
        using var list = await admin.GetAsync(Providers);
        Assert.DoesNotContain(FakeIdentityProvider.ClientSecret, await list.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
        var providers = await ApiClient.ReadAsync<SignInProvidersDto>(list);
        Assert.Equal("https://localhost/api/v1/auth/sso/callback", providers.RedirectUri);
        Assert.Equal([domain], Assert.Single(providers.Items, p => p.Id == provider).Domains);

        using var taken = await admin.PostAsync(Providers, Settings(domain));
        Assert.Equal("sign_in_provider_domain_taken", await ApiClient.ProblemCodeAsync(taken));
        using var unreachable = await admin.PostAsync(Providers, Settings(NewDomain()) with { Issuer = "https://nobody.example" });
        Assert.Equal("sign_in_provider_unreachable", await ApiClient.ProblemCodeAsync(unreachable));
        using var withoutSecret = await admin.PostAsync(Providers, Settings(NewDomain(), secret: null));
        Assert.Equal("sign_in_provider_secret", await ApiClient.ProblemCodeAsync(withoutSecret));

        // Another client is another relation with the provider: the former secret does not go to it.
        using var another = await SignInProviderAdministration.UpdateAsync(admin, provider, Settings(domain, secret: null) with { ClientId = "another-client" });
        Assert.Equal("sign_in_provider_secret", await ApiClient.ProblemCodeAsync(another));

        // Turned off, nobody signs in with it.
        await ApiClient.ExpectAsync(await SignInProviderAdministration.UpdateAsync(admin, provider, Settings(domain, secret: null) with { IsEnabled = false }), HttpStatusCode.NoContent);
        using var visitor = app.CreateApiClient();
        Assert.DoesNotContain(await visitor.GetAsync<List<SsoProviderDto>>("/api/v1/auth/sso/providers"), p => p.Id == provider);

        app.Clock.Advance(TimeSpan.FromMinutes(11));
        using var stale = await admin.DeleteAsync($"{Providers}/{provider}");
        Assert.Equal("step_up_required", await ApiClient.ProblemCodeAsync(stale));
        await app.Accounts.ConfirmAsync(admin, OdcApplication.AdminEmail);
        await DeleteProviderAsync(admin, provider);
    }

    /// <summary>
    /// A domain no other test uses.
    /// </summary>
    /// <returns>The domain.</returns>
    private static string NewDomain() => $"d{Guid.NewGuid():N}.example";

    /// <summary>
    /// The settings of a provider.
    /// </summary>
    /// <param name="domain">The domain.</param>
    /// <param name="secret">The secret.</param>
    /// <returns>The body.</returns>
    private static SignInProviderRequestDto Settings(string domain, string? secret = FakeIdentityProvider.ClientSecret)
        => new($"Провайдер {Guid.NewGuid():N}", FakeIdentityProvider.Issuer, FakeIdentityProvider.ClientId, secret, [domain], IsEnabled: true);

    /// <summary>
    /// Sets a provider up.
    /// </summary>
    /// <param name="admin">The platform administrator.</param>
    /// <param name="domain">The domain.</param>
    /// <returns>The provider.</returns>
    private static async Task<Guid> CreateProviderAsync(ApiClient admin, string domain)
        => (await admin.PostAsync<CreatedIdDto>(Providers, Settings(domain))).Id;

    /// <summary>
    /// Deletes a provider: the host and its limit of ten serve every test.
    /// </summary>
    /// <param name="admin">The platform administrator.</param>
    /// <param name="provider">The provider.</param>
    /// <returns>A task.</returns>
    private static async Task DeleteProviderAsync(ApiClient admin, Guid provider)
        => await ApiClient.ExpectAsync(await admin.DeleteAsync($"{Providers}/{provider}"), HttpStatusCode.NoContent);

    /// <summary>
    /// Begins a sign-in.
    /// </summary>
    /// <param name="browser">The browser.</param>
    /// <param name="provider">The provider.</param>
    /// <returns>The provider's address.</returns>
    private static async Task<string> StartAsync(ApiClient browser, Guid provider)
        => (await browser.PostAsync<SsoStartDto>($"/api/v1/auth/sso/{provider}/start", new SsoStartRequestDto(null, null))).AuthorizationUrl;

    /// <summary>
    /// Brings the provider's answer to the cabinet.
    /// </summary>
    /// <param name="browser">The browser.</param>
    /// <param name="path">The path and the query.</param>
    /// <returns>The page the browser is sent to and its query.</returns>
    private static async Task<(string Path, Dictionary<string, string> Query)> AnswerAsync(ApiClient browser, string path)
    {
        using var response = await browser.GetAsync(path);
        await ApiClient.ExpectAsync(response, HttpStatusCode.Redirect);
        var parts = response.Headers.Location!.OriginalString.Split('?', 2);
        var query = QueryHelpers.ParseQuery(parts.Length > 1 ? parts[1] : string.Empty);
        return (parts[0], query.ToDictionary(static p => p.Key, static p => p.Value.ToString(), StringComparer.Ordinal));
    }

    /// <summary>
    /// Signs a person in at the provider.
    /// </summary>
    /// <param name="browser">The browser.</param>
    /// <param name="provider">The provider.</param>
    /// <param name="subject">The person's identifier there.</param>
    /// <param name="email">The address the provider names.</param>
    /// <param name="change">Changes the claims.</param>
    /// <returns>The page the browser is sent to and its query.</returns>
    private async Task<(string Path, Dictionary<string, string> Query)> SignInAsync(ApiClient browser, Guid provider, string subject, string email, Action<JsonObject>? change = null)
        => await AnswerAsync(browser, app.IdentityProvider.Approve(await StartAsync(browser, provider), subject, email, change));

    /// <summary>
    /// Signs a person in at the provider with a browser of its own.
    /// </summary>
    /// <param name="provider">The provider.</param>
    /// <param name="subject">The person's identifier there.</param>
    /// <param name="email">The address the provider names.</param>
    /// <returns>The page the browser is sent to and its query.</returns>
    private async Task<(string Path, Dictionary<string, string> Query)> TryAsync(Guid provider, string subject, string email)
    {
        using var browser = app.CreateApiClient();
        return await SignInAsync(browser, provider, subject, email);
    }

    /// <summary>
    /// Marks the address of an account proved or not.
    /// </summary>
    /// <param name="id">The account.</param>
    /// <param name="confirmed">Whether its owner proved it.</param>
    /// <returns>A task.</returns>
    private Task<int> SetConfirmedAsync(Guid id, bool confirmed)
        => app.InScopeAsync(services => services.GetRequiredService<MasterDbContext>().Users
            .Where(u => u.Id == id)
            .ExecuteUpdateAsync(s => s.SetProperty(static u => u.EmailConfirmed, confirmed), TestContext.Current.CancellationToken));
}
