using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using ODC.Modules.Integrations.Scim.Connections.Dtos;
using ODC.Modules.People.Roles.Dtos;
using ODC.Modules.People.Users.Queries.GetUser;
using ODC.Platform.Shared.Domain.Access;

namespace ODC.IntegrationTests.Modules.Integrations;

/// <summary>
/// SCIM 2.0 over HTTP: the life of a person in the messages of an identity system, and what the token of a connection opens
/// and does not.
/// </summary>
/// <param name="app">The application.</param>
[Collection(IntegrationCollection.Name)]
public sealed class ScimTests(OdcApplication app)
{
    /// <summary>
    /// The addresses of the protocol.
    /// </summary>
    private const string Scim = "/api/v1/scim/v2";

    /// <summary>
    /// The addresses of the connections.
    /// </summary>
    private const string Connections = "/api/v1/integrations/scim-connections";

    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_person_lives_from_the_first_message_to_the_last()
    {
        using var admin = await app.Accounts.AdminAsync();
        using var directory = Directory((await ConnectAsync(admin, "ORG")).Token);
        var email = $"scim-{Guid.NewGuid():N}@example.com";

        using var created = await SendAsync(directory, HttpMethod.Post, $"{Scim}/Users", Person(email, "e-1"));
        var person = await ReadAsync(created, HttpStatusCode.Created);
        var id = person.GetProperty("id").GetString()!;
        Assert.EndsWith($"/o/ORG{Scim}/Users/{id}", created.Headers.Location?.ToString(), StringComparison.Ordinal);
        var version = created.Headers.ETag!;
        Assert.True(version.IsWeak);
        Assert.Equal(version.ToString(), person.GetProperty("meta").GetProperty("version").GetString());

        // The card says where the person came from.
        var card = await admin.GetAsync<UserDetailsDto>($"/o/ORG/api/v1/users/{id}");
        Assert.True(card.ProvisionedBy?.IsKept);

        using (var again = await SendAsync(directory, HttpMethod.Post, $"{Scim}/Users", Person(email, "e-1")))
        {
            await RefusedAsync(again, HttpStatusCode.Conflict, "uniqueness");
        }

        using (var found = await SendAsync(directory, HttpMethod.Get, $"{Scim}/Users?filter={Uri.EscapeDataString($"userName eq \"{email}\"")}"))
        {
            var list = await ReadAsync(found, HttpStatusCode.OK);
            Assert.Equal((1, 1), (list.GetProperty("totalResults").GetInt32(), list.GetProperty("startIndex").GetInt32()));
            Assert.Equal(id, list.GetProperty("Resources")[0].GetProperty("id").GetString());
        }

        using (var known = await SendAsync(directory, HttpMethod.Get, $"{Scim}/Users/{id}", null, ("If-None-Match", version.ToString())))
        {
            Assert.Equal(HttpStatusCode.NotModified, known.StatusCode);
        }

        using (var patched = await SendAsync(directory, HttpMethod.Patch, $"{Scim}/Users/{id}", Patch("""{ "op": "Replace", "path": "active", "value": "False" }"""), ("If-Match", version.ToString())))
        {
            Assert.False((await ReadAsync(patched, HttpStatusCode.OK)).GetProperty("active").GetBoolean());
        }

        using (var stale = await SendAsync(directory, HttpMethod.Put, $"{Scim}/Users/{id}", Person(email, "e-1"), ("If-Match", version.ToString())))
        {
            await RefusedAsync(stale, HttpStatusCode.PreconditionFailed, null);
        }

        using (var replaced = await SendAsync(directory, HttpMethod.Put, $"{Scim}/Users/{id}", Person(email, "e-2")))
        {
            Assert.Equal("e-2", (await ReadAsync(replaced, HttpStatusCode.OK)).GetProperty("externalId").GetString());
        }

        using (var removed = await SendAsync(directory, HttpMethod.Delete, $"{Scim}/Users/{id}"))
        {
            Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        }

        using var gone = await SendAsync(directory, HttpMethod.Get, $"{Scim}/Users/{id}");
        await RefusedAsync(gone, HttpStatusCode.NotFound, null);
        Assert.False((await admin.GetAsync<UserDetailsDto>($"/o/ORG/api/v1/users/{id}")).IsActive);
    }

    [Fact]
    public async Task The_token_opens_the_protocol_of_its_organization_and_nothing_else()
    {
        using var admin = await app.Accounts.AdminAsync();
        var connection = await ConnectAsync(admin, "ORG");
        using var directory = Directory(connection.Token);
        using var fund = Directory((await ConnectAsync(admin, "FUND")).Token);

        using (var own = await SendAsync(directory, HttpMethod.Get, $"/o/ORG{Scim}/ServiceProviderConfig"))
        {
            Assert.True((await ReadAsync(own, HttpStatusCode.OK)).GetProperty("patch").GetProperty("supported").GetBoolean());
        }

        using (var foreign = await SendAsync(directory, HttpMethod.Get, $"/o/FUND{Scim}/Users"))
        {
            await RefusedAsync(foreign, HttpStatusCode.NotFound, null);
        }

        // A person of the fund's connection is unknown to the connection of the organization.
        using var created = await SendAsync(fund, HttpMethod.Post, $"{Scim}/Users", Person($"scim-{Guid.NewGuid():N}@example.com", "f-1"));
        var id = (await ReadAsync(created, HttpStatusCode.Created)).GetProperty("id").GetString();
        foreach (var method in new[] { HttpMethod.Get, HttpMethod.Delete })
        {
            using var unknown = await SendAsync(directory, method, $"{Scim}/Users/{id}");
            await RefusedAsync(unknown, HttpStatusCode.NotFound, null);
        }

        foreach (var path in new[] { "/api/v1/users", "/api/v1/auth/context", "/api/v1/documents", Connections })
        {
            using var closed = await SendAsync(directory, HttpMethod.Get, path);
            Assert.Equal((path, HttpStatusCode.Unauthorized), (path, closed.StatusCode));
        }

        // A browser's cookies count for nothing at the addresses of the protocol.
        using (var browser = await SendAsync(admin, HttpMethod.Get, $"{Scim}/Users"))
        {
            await RefusedAsync(browser, HttpStatusCode.Unauthorized, null);
        }

        await ApiClient.ExpectAsync(await admin.DeleteAsync($"/o/ORG{Connections}/{connection.Id}"), HttpStatusCode.NoContent);
        using var ended = await SendAsync(directory, HttpMethod.Get, $"{Scim}/Users");
        await RefusedAsync(ended, HttpStatusCode.Unauthorized, null);
    }

    [Fact]
    public async Task A_message_that_is_not_of_the_protocol_is_refused_in_its_form()
    {
        using var admin = await app.Accounts.AdminAsync();
        using var directory = Directory((await ConnectAsync(admin, "ORG")).Token);

        using (var broken = await SendAsync(directory, HttpMethod.Post, $"{Scim}/Users", "{"))
        {
            await RefusedAsync(broken, HttpStatusCode.BadRequest, "invalidSyntax");
        }

        using (var filter = await SendAsync(directory, HttpMethod.Get, $"{Scim}/Users?filter=title%20pr"))
        {
            await RefusedAsync(filter, HttpStatusCode.BadRequest, "invalidFilter");
        }

        using var unknown = await SendAsync(directory, HttpMethod.Get, $"{Scim}/Users/not-an-identifier");
        await RefusedAsync(unknown, HttpStatusCode.NotFound, null);
    }

    /// <summary>
    /// A whole person.
    /// </summary>
    /// <param name="email">The address.</param>
    /// <param name="externalId">The identifier in the identity system.</param>
    /// <returns>The message.</returns>
    private static string Person(string email, string externalId)
        => $$"""{ "schemas": ["urn:ietf:params:scim:schemas:core:2.0:User"], "userName": "{{email}}", "externalId": "{{externalId}}", "active": true, "name": { "familyName": "Каталожна", "givenName": "Олена" } }""";

    /// <summary>
    /// A message of changes.
    /// </summary>
    /// <param name="operations">The operations.</param>
    /// <returns>The message.</returns>
    private static string Patch(string operations)
        => $$"""{ "schemas": ["urn:ietf:params:scim:api:messages:2.0:PatchOp"], "Operations": [{{operations}}] }""";

    /// <summary>
    /// Sends a message as an identity system does.
    /// </summary>
    /// <param name="client">The client.</param>
    /// <param name="method">The method.</param>
    /// <param name="path">The address.</param>
    /// <param name="body">The body, if any.</param>
    /// <param name="header">A header more, if any.</param>
    /// <returns>The answer.</returns>
    private static async Task<HttpResponseMessage> SendAsync(ApiClient client, HttpMethod method, string path, string? body = null, (string Name, string Value)? header = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (body is not null)
        {
            request.Content = new StringContent(body, Encoding.UTF8, "application/scim+json");
        }

        if (header is { } more)
        {
            request.Headers.TryAddWithoutValidation(more.Name, more.Value);
        }

        return await client.Http.SendAsync(request, Token);
    }

    /// <summary>
    /// Reads an answer of the protocol.
    /// </summary>
    /// <param name="response">The answer.</param>
    /// <param name="status">The status it must have.</param>
    /// <returns>The body.</returns>
    private static async Task<JsonElement> ReadAsync(HttpResponseMessage response, HttpStatusCode status)
    {
        var text = await response.Content.ReadAsStringAsync(Token);
        Assert.True(response.StatusCode == status, $"{(int)response.StatusCode}: {text}");
        Assert.Equal("application/scim+json", response.Content.Headers.ContentType?.MediaType);
        return JsonElement.Parse(text);
    }

    /// <summary>
    /// Checks a refusal in the form of the protocol.
    /// </summary>
    /// <param name="response">The answer.</param>
    /// <param name="status">The status it must have.</param>
    /// <param name="type">The kind of the error, if the protocol has one for it.</param>
    /// <returns>A task.</returns>
    private static async Task RefusedAsync(HttpResponseMessage response, HttpStatusCode status, string? type)
    {
        var error = await ReadAsync(response, status);
        Assert.Equal("urn:ietf:params:scim:api:messages:2.0:Error", error.GetProperty("schemas")[0].GetString());
        Assert.Equal(((int)status).ToString(CultureInfo.InvariantCulture), error.GetProperty("status").GetString());
        Assert.Equal(type, error.TryGetProperty("scimType", out var kind) ? kind.GetString() : null);
    }

    /// <summary>
    /// Makes a connection that gives the role of an employee.
    /// </summary>
    /// <param name="admin">The administrator.</param>
    /// <param name="organization">The code of the organization.</param>
    /// <returns>The connection with its token.</returns>
    private static async Task<ScimTokenDto> ConnectAsync(ApiClient admin, string organization)
    {
        var options = await admin.GetAsync<ScimOptionsDto>($"/o/{organization}{Connections}/options");
        var roles = await admin.GetAsync<List<RoleOptionDto>>($"/o/{organization}/api/v1/users/roles");
        var employee = roles.Single(static r => r.Code == SystemRoles.Employee).Id;
        return await admin.PostAsync<ScimTokenDto>($"/o/{organization}{Connections}", new ScimConnectionRequestDto("Каталог", options.Units[0].Id, employee, 30));
    }

    /// <summary>
    /// The client of an identity system.
    /// </summary>
    /// <param name="token">Its token.</param>
    /// <returns>The client.</returns>
    private ApiClient Directory(string token)
    {
        var client = app.CreateApiClient();
        client.Http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }
}
