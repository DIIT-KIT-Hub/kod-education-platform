using System.Net;
using System.Net.Http.Headers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.SavedRoutes.Dtos;
using ODC.Modules.Integrations.ApiKeys.Dtos;
using ODC.Modules.Integrations.Webhooks.Commands.UpdateWebhook;
using ODC.Modules.Integrations.Webhooks.Domain;
using ODC.Modules.Integrations.Webhooks.Dtos;
using ODC.Modules.People.Users.Commands.SetUserStatus;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Shared.Domain.Access;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Paging;

namespace ODC.IntegrationTests.Modules.Integrations;

/// <summary>
/// API keys and webhooks over HTTP: a program with a key works as its owner within the key's scopes, at the addresses open
/// to keys and in the key's organization alone, and stops with the key, the account or its sign-ins.
/// </summary>
/// <param name="app">The application.</param>
[Collection(IntegrationCollection.Name)]
public sealed class IntegrationTests(OdcApplication app)
{
    /// <summary>
    /// The addresses of one's own keys.
    /// </summary>
    private const string Keys = "/api/v1/integrations/api-keys";

    /// <summary>
    /// The password of the people of the tests.
    /// </summary>
    private const string Password = "Quiet-Lantern-Harbour-58";

    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_key_reads_what_its_scopes_and_its_owner_allow_and_nothing_else()
    {
        using var owner = await PersonAsync("key.reader@odc.local");
        var key = await owner.PostAsync<CreatedApiKeyDto>(Keys, new ApiKeyRequestDto("Облік", [Permissions.Documents.View], 30));
        using var program = Program(key.Token);

        Assert.Equal(HttpStatusCode.OK, await StatusAsync(program, HttpMethod.Get, "/api/v1/documents"));
        Assert.Equal(HttpStatusCode.OK, await StatusAsync(program, HttpMethod.Get, "/o/ORG/api/v1/documents"));

        // The owner may read the structure and write documents, the key may not.
        await RefusedAsync(program, HttpMethod.Get, "/api/v1/organization-units", HttpStatusCode.Forbidden, "permission_required");
        await RefusedAsync(program, HttpMethod.Post, "/api/v1/saved-routes", HttpStatusCode.Forbidden, "permission_required");

        // Another organization is not there, and the other addresses are closed to keys.
        await RefusedAsync(program, HttpMethod.Get, "/o/FUND/api/v1/documents", HttpStatusCode.NotFound, "organization_not_found");
        foreach (var path in new[] { "/api/v1/auth/context", "/api/v1/profile", Keys, "/api/v1/users", "/api/v1/chats", "/api/v1/integrations/webhooks" })
        {
            await RefusedAsync(program, HttpMethod.Get, path, HttpStatusCode.Forbidden, "api_key_not_allowed");
        }
    }

    [Fact]
    public async Task A_change_with_a_key_needs_no_antiforgery_token_and_a_change_with_cookies_still_does()
    {
        using var owner = await PersonAsync("key.writer@odc.local");
        var key = await owner.PostAsync<CreatedApiKeyDto>(Keys, new ApiKeyRequestDto("Облік", [Permissions.Documents.View, Permissions.Documents.Create], 30));
        using var program = Program(key.Token);
        var route = new SavedRouteRequestDto("Маршрут програми", false, null, null, null, [new() { Participants = [new() { UserId = owner.Context!.User!.Id, Role = ParticipantRole.Sign }] }], false);

        using (var created = await program.SendJsonAsync(HttpMethod.Post, "/api/v1/saved-routes", route, antiforgery: false))
        {
            Assert.True(created.IsSuccessStatusCode, await created.Content.ReadAsStringAsync(Token));
        }

        using var refused = await owner.SendJsonAsync(HttpMethod.Post, "/api/v1/saved-routes", route with { Name = "Маршрут сторінки" }, antiforgery: false);
        Assert.Equal("antiforgery", await ApiClient.ProblemCodeAsync(refused));
    }

    [Fact]
    public async Task With_a_key_in_the_header_the_cookies_count_for_nothing_and_none_is_written()
    {
        using var owner = await PersonAsync("key.cookies@odc.local");
        var key = await owner.PostAsync<CreatedApiKeyDto>(Keys, new ApiKeyRequestDto("Облік", [Permissions.Documents.View], 30));

        // The owner's browser is signed in; the header of a key that never was wins, and is refused.
        using (var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/documents"))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key.Token[..^4] + "AAAA");
            using var response = await owner.Http.SendAsync(request, Token);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            Assert.False(response.Headers.Contains("Set-Cookie"));
        }

        // The access token is past its life: with a key nothing renews it.
        app.Clock.Advance(TimeSpan.FromMinutes(7));
        using (var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/documents"))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key.Token);
            using var response = await owner.Http.SendAsync(request, Token);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.False(response.Headers.Contains("Set-Cookie"));
        }

        // The sign-in itself goes on.
        Assert.NotNull((await owner.RefreshContextAsync()).User);
    }

    [Fact]
    public async Task A_key_stops_when_it_is_revoked_or_expires_or_its_owner_is_blocked()
    {
        using var owner = await PersonAsync("key.ends@odc.local");
        var id = owner.Context!.User!.Id;
        var revoked = await CreateAsync(owner, 30);
        var expired = await CreateAsync(owner, 1);
        var blocked = await CreateAsync(owner, 30);
        await ApiClient.ExpectAsync(await owner.DeleteAsync($"{Keys}/{revoked.Id}"), HttpStatusCode.NoContent);
        await StoppedAsync(revoked.Token);
        await StoppedAsync("odc_pat_unknown");

        app.Clock.Advance(TimeSpan.FromDays(1) + TimeSpan.FromMinutes(1));
        await StoppedAsync(expired.Token);
        using (var program = Program(blocked.Token))
        {
            Assert.Equal(HttpStatusCode.OK, await StatusAsync(program, HttpMethod.Get, "/api/v1/documents"));
        }

        using var admin = await app.Accounts.AdminAsync();
        await ApiClient.ExpectAsync(await admin.PutAsync($"/api/v1/users/{id}/status", new UserStatusRequestDto(false)), HttpStatusCode.NoContent);
        await StoppedAsync(blocked.Token);

        // Unblocking brings no key back: the account's stamp is another one.
        await ApiClient.ExpectAsync(await admin.PutAsync($"/api/v1/users/{id}/status", new UserStatusRequestDto(true)), HttpStatusCode.NoContent);
        await StoppedAsync(blocked.Token);
    }

    [Fact]
    public async Task A_new_key_needs_a_fresh_confirmation_and_an_administrator_sees_and_revokes_only_the_organizations_keys()
    {
        using var owner = await PersonAsync("key.owner@odc.local");
        var key = await CreateAsync(owner, 30);
        app.Clock.Advance(TimeSpan.FromMinutes(11));
        using (var refused = await owner.PostAsync(Keys, new ApiKeyRequestDto("Ще один", [Permissions.Documents.View], 30)))
        {
            Assert.Equal("step_up_required", await ApiClient.ProblemCodeAsync(refused));
        }

        using var fund = await app.Accounts.SignInAsync(Demo.FundHr);
        Assert.DoesNotContain(await fund.GetAsync<List<ApiKeyDto>>($"{Keys}/all"), k => k.Id == key.Id);
        await ApiClient.ExpectAsync(await fund.DeleteAsync($"{Keys}/all/{key.Id}"), HttpStatusCode.NotFound);
        await ApiClient.ExpectAsync(await fund.DeleteAsync($"{Keys}/{key.Id}"), HttpStatusCode.NotFound);

        using var hr = await app.Accounts.SignInAsync(Demo.Hr);
        Assert.Contains(await hr.GetAsync<List<ApiKeyDto>>($"{Keys}/all"), k => k.Id == key.Id);
        await ApiClient.ExpectAsync(await hr.DeleteAsync($"{Keys}/all/{key.Id}"), HttpStatusCode.NoContent);
        await StoppedAsync(key.Token);
    }

    [Fact]
    public async Task A_webhook_of_one_organization_is_unknown_in_another()
    {
        using var admin = await app.Accounts.AdminAsync();
        var body = new WebhookRequestDto($"Облік {Guid.NewGuid():N}", "https://hooks.example.test/odc", [WebhookEvents.Signed], IsActive: false);
        var webhook = await admin.PostAsync<WebhookSecretDto>("/o/FUND/api/v1/integrations/webhooks", body);

        Assert.DoesNotContain(await admin.GetAsync<List<WebhookDto>>("/o/ORG/api/v1/integrations/webhooks"), w => w.Id == webhook.Id);
        await ApiClient.ExpectAsync(await admin.PutAsync($"/o/ORG/api/v1/integrations/webhooks/{webhook.Id}", new UpdateWebhookRequestDto(body.Name, body.Url, body.Events, body.IsActive, "1")), HttpStatusCode.NotFound);
        await ApiClient.ExpectAsync(await admin.PostAsync($"/o/ORG/api/v1/integrations/webhooks/{webhook.Id}/secret", null), HttpStatusCode.NotFound);
        Assert.Empty((await admin.GetAsync<PagedResult<WebhookDeliveryDto>>($"/o/FUND/api/v1/integrations/webhooks/{webhook.Id}/deliveries")).Items);
        await ApiClient.ExpectAsync(await admin.DeleteAsync($"/o/FUND/api/v1/integrations/webhooks/{webhook.Id}"), HttpStatusCode.NoContent);
    }

    /// <summary>
    /// Creates a key that reads documents.
    /// </summary>
    /// <param name="owner">The owner's browser.</param>
    /// <param name="days">Its lifetime.</param>
    /// <returns>The key.</returns>
    private static Task<CreatedApiKeyDto> CreateAsync(ApiClient owner, int days)
        => owner.PostAsync<CreatedApiKeyDto>(Keys, new ApiKeyRequestDto($"Ключ {days}", [Permissions.Documents.View], days));

    /// <summary>
    /// The status of an answer.
    /// </summary>
    /// <param name="program">The program.</param>
    /// <param name="method">The method.</param>
    /// <param name="path">The address.</param>
    /// <returns>The status.</returns>
    private static async Task<HttpStatusCode> StatusAsync(ApiClient program, HttpMethod method, string path)
    {
        using var response = await program.SendAsync(method, path, antiforgery: false);
        return response.StatusCode;
    }

    /// <summary>
    /// Checks a refusal.
    /// </summary>
    /// <param name="program">The program.</param>
    /// <param name="method">The method.</param>
    /// <param name="path">The address.</param>
    /// <param name="status">The status due.</param>
    /// <param name="code">The code due.</param>
    /// <returns>A task.</returns>
    private static async Task RefusedAsync(ApiClient program, HttpMethod method, string path, HttpStatusCode status, string code)
    {
        using var response = await program.SendAsync(method, path, antiforgery: false);
        Assert.Equal((path, status, code), (path, response.StatusCode, await ApiClient.ProblemCodeAsync(response)));
    }

    /// <summary>
    /// A person of the first organization who may have keys, signed in.
    /// </summary>
    /// <param name="email">The e-mail.</param>
    /// <returns>Their browser.</returns>
    private async Task<ApiClient> PersonAsync(string email)
    {
        using var admin = await app.Accounts.AdminAsync();
        await UserAdministration.CreateUserAsync(admin, email, "ORG", SystemRoles.Employee);
        await app.Mailbox.WaitForAsync(email);
        var user = await UserAdministration.FindAsync(admin, email);
        await app.InScopeAsync(async services =>
        {
            // The permission individually: no predefined role gives it.
            var organizations = services.GetRequiredService<OrganizationRegistry>();
            var organization = (await organizations.FindByCodeAsync("ORG", Token))!;
            var scopes = services.GetRequiredService<OrganizationScopes>();
            await scopes.RunAsync(organization, async inside =>
            {
                var db = inside.GetRequiredService<OrganizationDbContext>();
                var member = await db.Members.Include(static m => m.PermissionOverrides).SingleAsync(m => m.Id == user!.Id, Token);
                member.SetPermissionOverrides([Permissions.Integrations.Use], []);
                return await db.SaveChangesAsync(Token);
            });
            return true;
        });
        return await app.Accounts.ActivateAsync(email, Password);
    }

    /// <summary>
    /// A program that sends a key and keeps no cookies of a sign-in.
    /// </summary>
    /// <param name="token">The key.</param>
    /// <returns>The client.</returns>
    private ApiClient Program(string token)
    {
        var program = app.CreateApiClient();
        program.Http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return program;
    }

    /// <summary>
    /// Checks that a key lets nobody in, with the one answer every such key gets.
    /// </summary>
    /// <param name="token">The key.</param>
    /// <returns>A task.</returns>
    private async Task StoppedAsync(string token)
    {
        using var program = Program(token);
        await RefusedAsync(program, HttpMethod.Get, "/api/v1/documents", HttpStatusCode.Unauthorized, "unauthenticated");
    }
}
