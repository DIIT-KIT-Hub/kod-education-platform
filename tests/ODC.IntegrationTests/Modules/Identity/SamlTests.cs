using System.Net;
using Microsoft.AspNetCore.WebUtilities;
using ODC.Modules.Identity.Auth.Dtos;
using ODC.Modules.Identity.Auth.Saml.Dtos;
using ODC.Modules.Identity.Auth.Saml.Queries.ReadSamlMetadata;
using ODC.Modules.Identity.Auth.Sso.Commands.StartSso;
using ODC.Modules.Identity.Auth.Sso.Domain;
using ODC.Modules.Identity.Auth.Sso.Dtos;
using ODC.Modules.Identity.Auth.Sso.Queries.ListSignInProviders;
using ODC.Modules.Identity.Auth.Sso.Queries.ListSsoProviders;
using ODC.Modules.Identity.Auth.Sso.Services;
using ODC.Modules.People.Audit.Dtos;
using ODC.Modules.People.Users.Queries.ListUserSignInLinks;
using ODC.Platform.Endpoints;
using ODC.Platform.Shared.Domain.Access;
using ODC.SharedKernel.Paging;

namespace ODC.IntegrationTests.Modules.Identity;

/// <summary>
/// The sign-in through a SAML 2.0 provider: the page of the provider posts a signed assertion, which takes the place of the
/// password alone and follows the rules of every other provider (<see cref="SsoTests"/>); an answer counts once, in the
/// browser that asked, and only for the request it asked with.
/// </summary>
/// <param name="app">The application.</param>
[Collection(IntegrationCollection.Name)]
public sealed class SamlTests(OdcApplication app) : IDisposable
{
    /// <summary>
    /// The administration of the providers.
    /// </summary>
    private const string Providers = "/api/v1/sign-in-providers";

    /// <summary>
    /// Where the provider's page posts the answer.
    /// </summary>
    private const string Acs = "/api/v1/auth/sso/saml/acs";

    /// <summary>
    /// The provider.
    /// </summary>
    private readonly FakeSamlProvider _server = new(app.Clock);

    /// <inheritdoc />
    public void Dispose() => _server.Dispose();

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
        var address = (await ApiClient.ReadAsync<SsoStartDto>(start)).AuthorizationUrl;

        // The one cookie that comes with a form another site posts.
        var cookie = Assert.Single(start.Headers.GetValues("Set-Cookie"), static c => c.StartsWith(SsoCeremonies.PostedCookieName + "=", StringComparison.Ordinal)).ToLowerInvariant();
        string[] attributes = ["path=/", "secure", "httponly", "samesite=none"];
        Assert.All(attributes, attribute => Assert.Contains(attribute, cookie, StringComparison.Ordinal));
        var asked = FakeSamlProvider.Read(address);
        Assert.Equal(("https://localhost" + Acs, "https://localhost/api/v1/auth/sso/saml/metadata"), (asked.AcsUrl, asked.ServiceId));

        var next = await AnswerAsync(browser, _server.Approve(address, "invited-1", email));
        Assert.Equal("/account/setup-authenticator", next.Path);
        Assert.Equal("/documents?tab=mine", next.Query["returnUrl"]);
        Assert.Equal("1", next.Query["rememberMe"]);

        // Nobody is signed in before the second factor.
        Assert.Null((await browser.RefreshContextAsync()).User);
        await app.Accounts.EnrollAsync(browser, email);
        Assert.Equal(email, (await browser.RefreshContextAsync()).User?.Email);

        // The next time the authenticator's code; another person of the provider with the same address is not this one.
        Assert.Equal("/account/login-2fa", (await TryAsync(provider, "invited-1", email)).Path);
        Assert.Equal("sso_failed", (await TryAsync(provider, "invited-2", email)).Query["sso"]);

        var trail = await admin.GetAsync<PagedResult<AuditEntryDto>>($"/api/v1/audit-entries?trail=platform&Action=auth.&PageSize=100");
        Assert.Contains(trail.Items, e => e.Action == "auth.sso-linked" && e.UserId == id);
        Assert.Contains(trail.Items, e => e.Action == "auth.sign-in" && e.UserId == id && e.Details!.Contains("(SAML 2.0)", StringComparison.Ordinal));
        Assert.Single(await admin.GetAsync<List<UserSignInLinkDto>>($"/api/v1/users/{id}/sign-in-links"));

        await DeleteProviderAsync(admin, provider);
    }

    [Fact]
    public async Task An_answer_counts_once_for_its_request_and_only_in_the_browser_that_asked()
    {
        using var admin = await app.Accounts.AdminAsync();
        var domain = NewDomain();
        var provider = await CreateProviderAsync(admin, domain);
        var email = $"answers@{domain}";
        await UserAdministration.CreateUserAsync(admin, email, "ORG", SystemRoles.Employee);

        using var browser = app.CreateApiClient();
        var answer = _server.Approve(await StartAsync(browser, provider), "answers-1", email);

        // Another browser, another state, nothing at all: the sign-in of this browser still stands.
        using var another = app.CreateApiClient();
        Assert.Equal("sso_failed", (await AnswerAsync(another, answer)).Query["sso"]);
        Assert.Equal("sso_failed", (await AnswerAsync(browser, new(answer) { ["RelayState"] = "wrong" })).Query["sso"]);
        Assert.Equal("sso_failed", (await AnswerAsync(browser, new(StringComparer.Ordinal) { ["Other"] = "1" })).Query["sso"]);

        // The right answer counts, once.
        var cookies = browser.Cookies.GetCookieHeader(new Uri("https://localhost"));
        Assert.Equal("/account/setup-authenticator", (await AnswerAsync(browser, answer)).Path);
        using var replayed = app.CreateApiClient();
        foreach (var pair in cookies.Split("; "))
        {
            var parts = pair.Split('=', 2);
            replayed.Cookies.Add(new Uri("https://localhost"), new Cookie(parts[0], parts[1], "/") { Secure = true });
        }

        Assert.Equal("sso_failed", (await AnswerAsync(replayed, answer)).Query["sso"]);

        // The same assertion for another sign-in of the same browser: it names the former request.
        var state = FakeSamlProvider.Read(await StartAsync(browser, provider)).RelayState;
        Assert.Equal("sso_failed", (await AnswerAsync(browser, new(answer) { ["RelayState"] = state })).Query["sso"]);

        // Later than ten minutes.
        using var late = app.CreateApiClient();
        var tooLate = _server.Approve(await StartAsync(late, provider), "answers-1", email);
        app.Clock.Advance(SsoCeremonies.Lifetime + TimeSpan.FromSeconds(1));
        Assert.Equal("sso_failed", (await AnswerAsync(late, tooLate)).Query["sso"]);

        using var fresh = await app.Accounts.AdminAsync();
        await DeleteProviderAsync(fresh, provider);
    }

    [Fact]
    public async Task Nobody_is_made_an_account_or_an_administrator()
    {
        using var admin = await app.Accounts.AdminAsync();
        var provider = await CreateProviderAsync(admin, "odc.local");

        Assert.Equal("sso_no_account", (await TryAsync(provider, "nobody", $"nobody-{Guid.NewGuid():N}@odc.local")).Query["sso"]);
        Assert.Equal("sso_failed", (await TryAsync(provider, "administrator", OdcApplication.AdminEmail)).Query["sso"]);
        await DeleteProviderAsync(admin, provider);
    }

    [Fact]
    public async Task An_administrator_sets_a_provider_up_from_its_metadata()
    {
        using var director = await app.Accounts.SignInAsync(Demo.Director);
        using var refused = await director.PostAsync($"{Providers}/saml-metadata", new SamlMetadataRequestDto(_server.WriteMetadata(), null));
        Assert.Equal("permission_required", await ApiClient.ProblemCodeAsync(refused));

        using var admin = await app.Accounts.AdminAsync();
        var read = await admin.PostAsync<SamlMetadataDto>($"{Providers}/saml-metadata", new SamlMetadataRequestDto(_server.WriteMetadata(), null));
        Assert.Equal((FakeSamlProvider.EntityId, FakeSamlProvider.SsoUrl), (read.EntityId, read.SsoUrl));
        using var unreadable = await admin.PostAsync($"{Providers}/saml-metadata", new SamlMetadataRequestDto("<a/>", null));
        Assert.Equal("saml_metadata", await ApiClient.ProblemCodeAsync(unreadable));
        using var inside = await admin.PostAsync($"{Providers}/saml-metadata", new SamlMetadataRequestDto(null, "https://127.0.0.1/metadata"));
        Assert.Equal("saml_metadata", await ApiClient.ProblemCodeAsync(inside));

        // No secret is asked for; the certificate is shown as it was pinned.
        var domain = NewDomain();
        var provider = await CreateProviderAsync(admin, domain);
        var providers = await admin.GetAsync<SignInProvidersDto>(Providers);
        Assert.Equal("https://localhost" + Acs, providers.Saml.AcsUrl);
        var shown = Assert.Single(providers.Items, p => p.Id == provider);
        Assert.Equal(IdentityProviderKind.Saml, shown.Kind);
        Assert.Equal(_server.Certificate, Assert.Single(shown.Saml!.Certificates).Content);

        using var without = await admin.PostAsync(Providers, Settings(NewDomain()) with { Saml = null });
        Assert.Equal(HttpStatusCode.BadRequest, without.StatusCode);
        using var another = await SignInProviderAdministration.UpdateAsync(admin, provider, Settings(domain) with { Kind = IdentityProviderKind.OpenIdConnect, Issuer = FakeIdentityProvider.Issuer, ClientId = "id" });
        Assert.Equal(HttpStatusCode.BadRequest, another.StatusCode);
        await ApiClient.ExpectAsync(await SignInProviderAdministration.UpdateAsync(admin, provider, Settings(domain) with { IsEnabled = false }), HttpStatusCode.NoContent);

        // The cabinet's own metadata are for anybody.
        using var visitor = app.CreateApiClient();
        using var metadata = await visitor.GetAsync("/api/v1/auth/sso/saml/metadata");
        Assert.Equal("application/samlmetadata+xml", metadata.Content.Headers.ContentType?.MediaType);
        Assert.Contains("https://localhost" + Acs, await metadata.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
        await DeleteProviderAsync(admin, provider);
    }

    /// <summary>
    /// A domain no other test uses.
    /// </summary>
    /// <returns>The domain.</returns>
    private static string NewDomain() => $"s{Guid.NewGuid():N}.example";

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
    /// Posts the provider's answer to the cabinet as its page does, without an antiforgery token.
    /// </summary>
    /// <param name="browser">The browser.</param>
    /// <param name="fields">The fields of the form.</param>
    /// <returns>The page the browser is sent to and its query.</returns>
    private static async Task<(string Path, Dictionary<string, string> Query)> AnswerAsync(ApiClient browser, Dictionary<string, string> fields)
    {
        using var form = new FormUrlEncodedContent(fields);
        using var response = await browser.SendAsync(HttpMethod.Post, Acs, form, antiforgery: false);
        await ApiClient.ExpectAsync(response, HttpStatusCode.Redirect);
        var parts = response.Headers.Location!.OriginalString.Split('?', 2);
        var query = QueryHelpers.ParseQuery(parts.Length > 1 ? parts[1] : string.Empty);
        return (parts[0], query.ToDictionary(static p => p.Key, static p => p.Value.ToString(), StringComparer.Ordinal));
    }

    /// <summary>
    /// The settings of the provider.
    /// </summary>
    /// <param name="domain">The domain.</param>
    /// <returns>The body.</returns>
    private SignInProviderRequestDto Settings(string domain) => new(
        $"Провайдер {Guid.NewGuid():N}",
        FakeSamlProvider.EntityId,
        null,
        null,
        [domain],
        IsEnabled: true,
        IdentityProviderKind.Saml,
        Saml: new SamlSettingsRequestDto(FakeSamlProvider.SsoUrl, [_server.Certificate], null, FakeSamlProvider.EmailAttribute));

    /// <summary>
    /// Sets the provider up.
    /// </summary>
    /// <param name="admin">The platform administrator.</param>
    /// <param name="domain">The domain.</param>
    /// <returns>The provider.</returns>
    private async Task<Guid> CreateProviderAsync(ApiClient admin, string domain)
        => (await admin.PostAsync<CreatedIdDto>(Providers, Settings(domain))).Id;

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
        return await AnswerAsync(browser, _server.Approve(await StartAsync(browser, provider), subject, email));
    }
}
