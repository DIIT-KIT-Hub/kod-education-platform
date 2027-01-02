using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ODC.Modules.Integrations.ApiKeys.Dtos;
using ODC.Modules.Integrations.ApiKeys.Services;
using ODC.Modules.Integrations.Mcp.Queries.AnswerMcpMessage;
using ODC.Modules.Notifications.Notifications.Dtos;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Shared.Domain.Access;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Paging;

namespace ODC.IntegrationTests.Modules.Integrations;

/// <summary>
/// The MCP address over HTTP: who gets in, and what each tool reads as the owner of the key through the whole pipeline.
/// </summary>
/// <param name="app">The application.</param>
[Collection(IntegrationCollection.Name)]
public sealed class McpTests(OdcApplication app)
{
    /// <summary>
    /// The address.
    /// </summary>
    private const string Mcp = "/api/v1/mcp";

    /// <summary>
    /// The addresses of one's own keys.
    /// </summary>
    private const string Keys = "/api/v1/integrations/api-keys";

    /// <summary>
    /// A message that asks nothing of the data.
    /// </summary>
    private const string Ping = """{"jsonrpc":"2.0","id":1,"method":"ping"}""";

    /// <summary>
    /// The password of the people of the tests.
    /// </summary>
    private const string Password = "Quiet-Lantern-Harbour-58";

    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Only_a_key_with_the_scope_gets_in_and_until_it_is_revoked()
    {
        using var owner = await PersonAsync("mcp.access@odc.local");
        var key = await KeyAsync(owner, Permissions.Documents.View, ApiKeyScopes.Mcp);
        var narrow = await KeyAsync(owner, Permissions.Documents.View);

        // Nobody, and the owner's browser: its cookies count for nothing here, an antiforgery token beside them neither.
        using var nobody = app.CreateApiClient();
        await RefusedAsync(await PostAsync(nobody, Ping), HttpStatusCode.Unauthorized, "unauthenticated");
        using (var body = new StringContent(Ping, Encoding.UTF8, "application/json"))
        {
            await RefusedAsync(await owner.SendAsync(HttpMethod.Post, Mcp, body), HttpStatusCode.Unauthorized, "unauthenticated");
        }

        using var without = Program(narrow.Token);
        await RefusedAsync(await PostAsync(without, Ping), HttpStatusCode.Forbidden, "api_key_not_allowed");

        using var program = Program(key.Token);
        using (var answer = await PostAsync(program, Ping))
        {
            await ApiClient.ExpectAsync(answer, HttpStatusCode.OK);
            Assert.Equal("application/json", answer.Content.Headers.ContentType?.MediaType);
            Assert.False(answer.Headers.Contains("Set-Cookie"));
        }

        await ApiClient.ExpectAsync(await owner.DeleteAsync($"{Keys}/{key.Id}"), HttpStatusCode.NoContent);
        await RefusedAsync(await PostAsync(program, Ping), HttpStatusCode.Unauthorized, "unauthenticated");
    }

    [Fact]
    public async Task The_transport_refuses_streams_other_sites_versions_and_bodies_it_does_not_take()
    {
        using var owner = await PersonAsync("mcp.transport@odc.local");
        using var program = Program((await KeyAsync(owner, Permissions.Documents.View, ApiKeyScopes.Mcp)).Token);

        foreach (var method in new[] { HttpMethod.Get, HttpMethod.Delete })
        {
            using var refused = await program.SendAsync(method, Mcp, antiforgery: false);
            Assert.Equal(HttpStatusCode.MethodNotAllowed, refused.StatusCode);
            Assert.Equal(["POST"], refused.Content.Headers.Allow);
        }

        await RefusedAsync(await PostAsync(program, Ping, ("Origin", "https://evil.example.com")), HttpStatusCode.Forbidden, "mcp_origin");
        await RefusedAsync(await PostAsync(program, Ping, (AnswerMcpMessageEndpoint.VersionHeader, "2024-11-05")), HttpStatusCode.BadRequest, "mcp_protocol_version");
        await RefusedAsync(await PostAsync(program, new string(' ', AnswerMcpMessageEndpoint.MaxBody) + Ping), HttpStatusCode.RequestEntityTooLarge, "mcp_too_large");
        using (var text = new StringContent(Ping, Encoding.UTF8, "text/plain"))
        {
            await RefusedAsync(await program.SendAsync(HttpMethod.Post, Mcp, text, antiforgery: false), HttpStatusCode.UnsupportedMediaType, "unsupported_media_type");
        }

        using var own = await PostAsync(program, Ping, ("Origin", "https://localhost"), (AnswerMcpMessageEndpoint.VersionHeader, "2025-03-26"));
        await ApiClient.ExpectAsync(own, HttpStatusCode.OK);
        using var silent = await PostAsync(program, """{"jsonrpc":"2.0","method":"notifications/initialized"}""");
        Assert.Equal((HttpStatusCode.Accepted, string.Empty), (silent.StatusCode, await silent.Content.ReadAsStringAsync(Token)));
    }

    [Fact]
    public async Task Every_tool_reads_what_the_owner_sees_and_another_organizations_document_is_not_found()
    {
        using var owner = await PersonAsync("mcp.reader@odc.local");
        using var program = Program((await KeyAsync(owner, Permissions.Documents.View, Permissions.Documents.Create, ApiKeyScopes.Mcp)).Token);
        using var engineer = await app.Accounts.SignInAsync(Demo.Engineer);
        var title = $"Записка {Guid.NewGuid():N}";
        var id = await DocumentRegistry.SubmitAsync(engineer, title, "Текст файлу", owner.Context!.User!.Id);
        var unread = await UnreadAsync(owner);

        var listed = await ReadAsync(program, "list_documents", new { search = title });
        Assert.Equal(id, Assert.Single(listed.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid());
        Assert.Contains((await ReadAsync(program, "list_awaiting_me", new { })).GetProperty("items").EnumerateArray(), d => d.GetProperty("id").GetGuid() == id);

        var card = await ReadAsync(program, "get_document", new { id });
        Assert.Equal((title, "InSigning"), (card.GetProperty("title").GetString(), card.GetProperty("status").GetString()));
        var asked = card.GetProperty("stages")[0].GetProperty("participants")[0];
        Assert.Equal(("Sign", "Pending", true), (asked.GetProperty("role").GetString(), asked.GetProperty("state").GetString(), asked.GetProperty("isMe").GetBoolean()));
        Assert.NotEmpty((await ReadAsync(program, "get_document_history", new { id })).GetProperty("items").EnumerateArray());
        Assert.Equal(64, (await ReadAsync(program, "get_verification", new { id })).GetProperty("fileSha256").GetString()!.Length);
        Assert.NotEmpty((await ReadAsync(program, "list_document_types", new { })).GetProperty("items").EnumerateArray());
        Assert.Equal(JsonValueKind.Array, (await ReadAsync(program, "list_saved_routes", new { })).GetProperty("items").ValueKind);

        // A program that reads the document is not its owner opening it.
        Assert.Equal(unread, await UnreadAsync(owner));

        using var head = await app.Accounts.SignInAsync(Demo.FundHead);
        using var employee = await app.Accounts.SignInAsync(Demo.FundEmployee);
        var foreign = await DocumentRegistry.SubmitAsync(head, title, "Документ фонду", employee.Context!.User!.Id);
        foreach (var tool in new[] { "get_document", "get_document_history", "get_verification" })
        {
            Assert.Equal(await RefusalAsync(program, tool, Guid.NewGuid()), await RefusalAsync(program, tool, foreign));
        }

        Assert.Single((await ReadAsync(program, "list_documents", new { search = title })).GetProperty("items").EnumerateArray());
    }

    [Fact]
    public async Task The_trail_names_a_tool_of_a_key_once_a_minute()
    {
        using var owner = await PersonAsync("mcp.audit@odc.local");
        var key = await KeyAsync(owner, Permissions.Documents.View, ApiKeyScopes.Mcp);
        using var program = Program(key.Token);

        await ReadAsync(program, "list_documents", new { search = "Кошторис" });
        await ReadAsync(program, "list_documents", new { });
        await ReadAsync(program, "list_awaiting_me", new { });
        Assert.Equal(["list_awaiting_me", "list_documents"], await RecordedAsync(key.Id));

        app.Clock.Advance(TimeSpan.FromSeconds(61));
        await ReadAsync(program, "list_documents", new { });
        Assert.Equal(["list_awaiting_me", "list_documents", "list_documents"], await RecordedAsync(key.Id));
    }

    [Fact]
    public async Task A_program_that_reads_a_document_with_a_key_leaves_the_owners_notifications_unread()
    {
        // Review R10-E02: the REST address marked them read, the tool of the assistant did not.
        using var owner = await PersonAsync("key.quiet@odc.local");
        using var program = Program((await KeyAsync(owner, Permissions.Documents.View)).Token);
        using var engineer = await app.Accounts.SignInAsync(Demo.Engineer);
        var before = await UnreadAsync(owner);
        var id = await DocumentRegistry.SubmitAsync(engineer, $"Записка {Guid.NewGuid():N}", "Текст файлу", owner.Context!.User!.Id);
        for (var i = 0; i < 50 && await UnreadAsync(owner) == before; i++)
        {
            await Task.Delay(100, Token);
        }

        var unread = await UnreadAsync(owner);
        Assert.True(unread > before, "The owner was told of the document.");

        using var card = await program.GetAsync($"/api/v1/documents/{id}");
        await ApiClient.ExpectAsync(card, HttpStatusCode.OK);
        await Task.Delay(500, Token);

        Assert.Equal(unread, await UnreadAsync(owner));
    }

    /// <summary>
    /// Creates a key.
    /// </summary>
    /// <param name="owner">The owner's browser.</param>
    /// <param name="scopes">The scopes.</param>
    /// <returns>The key.</returns>
    private static Task<CreatedApiKeyDto> KeyAsync(ApiClient owner, params string[] scopes)
        => owner.PostAsync<CreatedApiKeyDto>(Keys, new ApiKeyRequestDto("Асистент", scopes, 30));

    /// <summary>
    /// Sends a message.
    /// </summary>
    /// <param name="program">The program.</param>
    /// <param name="body">The body.</param>
    /// <param name="headers">More headers.</param>
    /// <returns>The answer.</returns>
    private static async Task<HttpResponseMessage> PostAsync(ApiClient program, string body, params (string Name, string Value)[] headers)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Mcp) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        foreach (var (name, value) in headers)
        {
            request.Headers.Add(name, value);
        }

        return await program.Http.SendAsync(request, Token);
    }

    /// <summary>
    /// Checks a refusal of the transport.
    /// </summary>
    /// <param name="response">The answer.</param>
    /// <param name="status">The status due.</param>
    /// <param name="code">The code due.</param>
    /// <returns>A task.</returns>
    private static async Task RefusedAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        using (response)
        {
            Assert.Equal((status, code), (response.StatusCode, await ApiClient.ProblemCodeAsync(response)));
        }
    }

    /// <summary>
    /// Calls a tool.
    /// </summary>
    /// <param name="program">The program.</param>
    /// <param name="tool">The tool.</param>
    /// <param name="arguments">The arguments.</param>
    /// <returns>The result.</returns>
    private static async Task<JsonElement> CallAsync(ApiClient program, string tool, object arguments)
    {
        var message = JsonSerializer.Serialize(new { jsonrpc = "2.0", id = 1, method = "tools/call", @params = new { name = tool, arguments } });
        using var response = await PostAsync(program, message);
        await ApiClient.ExpectAsync(response, HttpStatusCode.OK);
        return JsonElement.Parse(await response.Content.ReadAsStringAsync(Token)).GetProperty("result");
    }

    /// <summary>
    /// Calls a tool that answers.
    /// </summary>
    /// <param name="program">The program.</param>
    /// <param name="tool">The tool.</param>
    /// <param name="arguments">The arguments.</param>
    /// <returns>What it read.</returns>
    private static async Task<JsonElement> ReadAsync(ApiClient program, string tool, object arguments)
    {
        var result = await CallAsync(program, tool, arguments);
        Assert.True(result.TryGetProperty("structuredContent", out var read), result.GetRawText());
        return read;
    }

    /// <summary>
    /// Calls a tool that refuses.
    /// </summary>
    /// <param name="program">The program.</param>
    /// <param name="tool">The tool.</param>
    /// <param name="id">The document.</param>
    /// <returns>The refusal.</returns>
    private static async Task<string> RefusalAsync(ApiClient program, string tool, Guid id)
    {
        var result = await CallAsync(program, tool, new { id });
        Assert.True(result.GetProperty("isError").GetBoolean());
        return result.GetRawText();
    }

    /// <summary>
    /// How many notifications a person has not read.
    /// </summary>
    /// <param name="person">Their browser.</param>
    /// <returns>The number.</returns>
    private static async Task<int> UnreadAsync(ApiClient person)
        => (await person.GetAsync<PagedResult<NotificationDto>>("/api/v1/notifications?UnreadOnly=true")).TotalCount;

    /// <summary>
    /// The tools the organization's trail names for a key.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <returns>The tools, sorted.</returns>
    private Task<List<string>> RecordedAsync(Guid key)
        => app.InScopeAsync(async services =>
        {
            var organization = (await services.GetRequiredService<OrganizationRegistry>().FindByCodeAsync("ORG", Token))!;
            var id = key.ToString();
            return await services.GetRequiredService<OrganizationScopes>().RunAsync(
                organization,
                inside => inside.GetRequiredService<OrganizationDbContext>().AuditEntries
                    .Where(e => e.Action == AuditActions.McpCalled && e.EntityId == id)
                    .Select(static e => e.Details!)
                    .Order()
                    .ToListAsync(Token));
        });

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
}
