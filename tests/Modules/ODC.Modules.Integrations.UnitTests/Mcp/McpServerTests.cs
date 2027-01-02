using System.Text;
using System.Text.Json;
using System.Threading.RateLimiting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Contracts.Services;
using ODC.Modules.Integrations.ApiKeys.Options;
using ODC.Modules.Integrations.Mcp.Services;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Integrations.UnitTests.Mcp;

/// <summary>
/// The Model Context Protocol: what the server answers to each message, what a tool takes, and what reaches the audit trail and
/// the log.
/// </summary>
public sealed class McpServerTests : IClassFixture<PostgresDatabase>, IDisposable
{
    /// <summary>
    /// The API key that asks.
    /// </summary>
    private static readonly Guid Key = Guid.Parse("7f0c2f5e-41a5-4d5e-9d0b-0a8f4a4b1c99");

    /// <summary>
    /// The organizations and people.
    /// </summary>
    private readonly TwoOrganizations _cabinet;

    /// <summary>
    /// The documents.
    /// </summary>
    private readonly ScriptedDocuments _documents = new();

    /// <summary>
    /// The audit trail.
    /// </summary>
    private readonly RecordingAudit _audit = new();

    /// <summary>
    /// The log of the server.
    /// </summary>
    private readonly RecordingLogger<McpServer> _log = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="McpServerTests"/> class.
    /// </summary>
    /// <param name="database">The databases.</param>
    public McpServerTests(PostgresDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        database.Reset();
        _cabinet = new TwoOrganizations(database.MasterOptions, database.OrganizationOptions);
    }

    /// <inheritdoc />
    public void Dispose() => _cabinet.Dispose();

    [Theory]
    [InlineData("2025-06-18", "2025-06-18")]
    [InlineData("2025-03-26", "2025-03-26")]
    [InlineData("2024-11-05", "2025-06-18")]
    public async Task The_handshake_agrees_on_a_version_and_warns_of_untrusted_texts(string asked, string agreed)
    {
        var result = Result(await AskAsync(Request("initialize", $$"""{"protocolVersion":"{{asked}}","clientInfo":{"name":"t","version":"1"},"capabilities":{} }""")));

        Assert.Equal(agreed, result.GetProperty("protocolVersion").GetString());
        Assert.Equal("ODC", result.GetProperty("serverInfo").GetProperty("name").GetString());
        Assert.Equal(["tools"], result.GetProperty("capabilities").EnumerateObject().Select(static p => p.Name));
        Assert.Contains("untrusted", result.GetProperty("instructions").GetString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("{", 400, -32700)]
    [InlineData("""{"jsonrpc":"2.0","jsonrpc":"2.0","id":1,"method":"ping"}""", 400, -32700)]
    [InlineData("""{"jsonrpc":"2.0","id":1,"method":"ping","params":{"a":"\u0000"}}""", 400, -32700)]
    [InlineData("""{"jsonrpc":"2.0","id":1,"method":"ping","params":{"a":"\ud800"}}""", 400, -32700)]
    [InlineData("""{"id":1,"method":"ping"}""", 400, -32600)]
    [InlineData("""{"jsonrpc":"2.0","id":null,"method":"ping"}""", 400, -32600)]
    [InlineData("""{"jsonrpc":"2.0","id":1,"method":5}""", 400, -32600)]
    [InlineData("[]", 400, -32600)]
    [InlineData("7", 400, -32600)]
    [InlineData("""{"jsonrpc":"2.0","id":1,"method":"resources/list"}""", 200, -32601)]
    [InlineData("""{"jsonrpc":"2.0","id":1,"method":"ping","params":[]}""", 200, -32602)]
    [InlineData("""{"jsonrpc":"2.0","id":1,"method":"initialize"}""", 200, -32602)]
    [InlineData("""{"jsonrpc":"2.0","id":1,"method":"tools/list","params":{"cursor":"x"}}""", 200, -32602)]
    [InlineData("""{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"sign_document"}}""", 200, -32602)]
    public async Task A_message_the_server_cannot_take_gets_the_error_of_the_protocol(string body, int status, int code)
    {
        var answer = await AskAsync(body);

        Assert.Equal((status, code), (answer.Status, Json(answer).GetProperty("error").GetProperty("code").GetInt32()));
        Assert.Equal(0, _documents.Reads);
        Assert.Empty(_audit.Entries);
    }

    [Theory]
    [InlineData("""{"jsonrpc":"2.0","method":"notifications/initialized"}""")]
    [InlineData("""{"jsonrpc":"2.0","method":"tools/call","params":{"name":"list_documents"}}""")]
    [InlineData("""{"jsonrpc":"2.0","id":1,"result":{}}""")]
    [InlineData("""[{"jsonrpc":"2.0","method":"notifications/initialized"}]""")]
    public async Task What_needs_no_answer_gets_none_and_runs_nothing(string body)
    {
        var answer = await AskAsync(body);

        Assert.Equal((202, true), (answer.Status, answer.Body is null));
        Assert.Equal(0, _documents.Reads);
    }

    [Fact]
    public async Task A_batch_answers_each_request_by_its_identifier_and_takes_no_handshake()
    {
        var handshake = Request("initialize", """{"protocolVersion":"2025-06-18"}""", "\"two\"");
        var answer = await AskAsync($$"""[{{Request("ping")}},{"jsonrpc":"2.0","method":"notifications/initialized"},{{handshake}},5]""");

        Assert.Equal(200, answer.Status);
        var parts = Json(answer).EnumerateArray().ToList();
        Assert.Equal(3, parts.Count);
        Assert.Equal((1, "{}"), (parts[0].GetProperty("id").GetInt32(), parts[0].GetProperty("result").GetRawText()));
        Assert.Equal(("two", -32600), (parts[1].GetProperty("id").GetString(), parts[1].GetProperty("error").GetProperty("code").GetInt32()));
        Assert.Equal((JsonValueKind.Null, -32600), (parts[2].GetProperty("id").ValueKind, parts[2].GetProperty("error").GetProperty("code").GetInt32()));

        var tooMany = await AskAsync($"[{string.Join(',', Enumerable.Repeat(Request("ping"), McpServer.MaxBatch + 1))}]");
        Assert.Equal(400, tooMany.Status);
    }

    [Fact]
    public async Task A_batch_takes_as_many_messages_of_the_limit_as_it_has()
    {
        // Security test S5-02: a batch of ten counted as one request, so a key asked ten times its limit.
        using var limits = Limits(10);
        await using var address = Address(limits);
        const string Silent = """{"jsonrpc":"2.0","method":"notifications/initialized"}""";

        // Four messages, one of which needs no answer: the address takes the first, the batch the other three.
        Assert.True(Enter(address));
        Assert.Equal(200, (await AskAsync(limits, Batch(Request("ping"), Silent, Request("ping"), Request("ping")))).Status);

        // Six are left of the ten.
        Assert.True(Enter(address));
        Assert.Equal(200, (await AskAsync(limits, Batch([.. Enumerable.Repeat(Request("ping"), 6)]))).Status);
        Assert.False(Enter(address));

        // Another key has a window of its own.
        Assert.True(Enter(address, Guid.NewGuid()));
    }

    [Fact]
    public async Task A_batch_without_room_is_refused_whole_and_takes_nothing_more()
    {
        using var limits = Limits(5);
        await using var address = Address(limits);
        var call = Call("list_documents", "{}");

        Assert.True(Enter(address));
        var refused = await AskAsync(limits, Batch([.. Enumerable.Repeat(call, 6)]));

        Assert.Equal((429, true), (refused.Status, refused.Body is null));
        Assert.InRange(refused.RetryAfter!.Value, TimeSpan.Zero, TimeSpan.FromMinutes(1));
        Assert.Equal(0, _documents.Reads);
        Assert.Empty(_audit.Entries);

        // One larger than the whole window never fits; it is refused the same way.
        Assert.Equal(TimeSpan.FromMinutes(1), (await AskAsync(limits, Batch([.. Enumerable.Repeat(call, 7)]))).RetryAfter);

        // Only the message the address took is gone: the other four still fit.
        Assert.Equal(200, (await AskAsync(limits, Batch([.. Enumerable.Repeat(Request("ping"), 5)]))).Status);
        Assert.False(Enter(address));
    }

    [Fact]
    public async Task A_single_message_takes_only_what_its_request_took()
    {
        using var limits = Limits(2);
        await using var address = Address(limits);

        Assert.True(Enter(address));
        Assert.Equal(200, (await AskAsync(limits, Request("ping"))).Status);
        Assert.Equal(200, (await AskAsync(limits, Batch(Request("ping")))).Status);

        Assert.True(Enter(address));
        Assert.False(Enter(address));
    }

    [Fact]
    public async Task The_tools_only_read_take_nothing_beyond_their_schema_and_are_listed_by_the_scopes_of_the_key()
    {
        var tools = Result(await AskAsync(Request("tools/list"), Permissions.Documents.View, Permissions.Documents.Create)).GetProperty("tools").EnumerateArray().ToList();

        Assert.Equal(
            ["list_documents", "list_awaiting_me", "get_document", "get_document_history", "get_verification", "list_document_types", "list_saved_routes"],
            tools.Select(static t => t.GetProperty("name").GetString()));
        Assert.All(tools, static t =>
        {
            Assert.True(t.GetProperty("annotations").GetProperty("readOnlyHint").GetBoolean());
            Assert.False(t.GetProperty("annotations").GetProperty("openWorldHint").GetBoolean());
            Assert.False(t.GetProperty("inputSchema").GetProperty("additionalProperties").GetBoolean());
        });

        // A model reads nothing but the descriptions: they name the values a result may hold, as the documents give them.
        string Described(string name) => tools.Single(t => t.GetProperty("name").GetString() == name).GetProperty("description").GetString()!;
        Assert.Contains("one of Sign, Approve", Described("get_document"), StringComparison.Ordinal);
        Assert.Contains("one of Pending, Signed", Described("get_document"), StringComparison.Ordinal);
        Assert.Contains("isMe", Described("get_document"), StringComparison.Ordinal);
        Assert.Contains("type: Created, Sent", Described("get_document_history"), StringComparison.Ordinal);
        Assert.Contains("isTruncated", Described("get_document_history"), StringComparison.Ordinal);
        Assert.Contains("awaitedRole: Sign, Approve", Described("list_awaiting_me"), StringComparison.Ordinal);

        var viewer = Result(await AskAsync(Request("tools/list"))).GetProperty("tools").EnumerateArray().Select(static t => t.GetProperty("name").GetString());
        Assert.DoesNotContain("list_saved_routes", viewer);
        Assert.Empty(Result(await AskAsync(Request("tools/list"), Permissions.Integrations.Use)).GetProperty("tools").EnumerateArray());
    }

    [Theory]
    [InlineData("list_documents", """{"unknown":"secret-word"}""")]
    [InlineData("list_documents", """{"pageSize":51}""")]
    [InlineData("list_documents", """{"page":0}""")]
    [InlineData("list_documents", """{"status":"signed"}""")]
    [InlineData("list_documents", """{"createdFrom":"24.12.2026"}""")]
    [InlineData("list_documents", """{"search":""}""")]
    [InlineData("list_documents", "[]")]
    [InlineData("get_document", "{}")]
    [InlineData("get_document", """{"id":"secret-word"}""")]
    public async Task Arguments_outside_the_schema_are_refused_without_being_repeated(string tool, string arguments)
    {
        var error = Json(await AskAsync(Call(tool, arguments))).GetProperty("error");

        Assert.Equal(-32602, error.GetProperty("code").GetInt32());
        Assert.DoesNotContain("secret-word", error.GetProperty("message").GetString(), StringComparison.Ordinal);
        Assert.Equal(0, _documents.Reads);
    }

    [Fact]
    public async Task A_call_answers_an_object_and_the_same_as_a_text()
    {
        var result = Result(await AskAsync(Call("list_documents", """{"status":"Signed","search":"Наказ","createdFrom":"2026-12-01","page":2,"pageSize":50}""")));

        Assert.False(result.TryGetProperty("isError", out _));
        var content = Assert.Single(result.GetProperty("content").EnumerateArray());
        Assert.Equal("text", content.GetProperty("type").GetString());
        Assert.Equal(result.GetProperty("structuredContent").GetRawText(), content.GetProperty("text").GetString());
        Assert.Equal("Наказ", result.GetProperty("structuredContent").GetProperty("items")[0].GetProperty("title").GetString());
        Assert.Equal(("Signed", "Наказ", new DateOnly(2026, 12, 1), 2, 50), (_documents.Filter!.Status, _documents.Filter.Search, _documents.Filter.CreatedFrom, _documents.Filter.Page, _documents.Filter.PageSize));

        await AskAsync(Call("list_awaiting_me", "{}"));
        Assert.Equal("AwaitingMe", _documents.Filter.Scope);
    }

    [Fact]
    public async Task A_long_history_comes_in_pages()
    {
        var arguments = $$"""{"id":"{{ScriptedDocuments.Known}}","page":2}""";
        var answer = Result(await AskAsync(Call("get_document_history", arguments))).GetProperty("structuredContent");

        Assert.Equal((10, 60), (answer.GetProperty("items").GetArrayLength(), answer.GetProperty("totalCount").GetInt32()));
        Assert.Equal("Event50", answer.GetProperty("items")[0].GetProperty("type").GetString());
        Assert.True(answer.GetProperty("isWhole").GetBoolean());
    }

    [Fact]
    public async Task A_refusal_is_told_to_the_model_and_says_only_that_nothing_was_found()
    {
        var result = Result(await AskAsync(Call("get_document", $$"""{"id":"{{Guid.NewGuid()}}"}""")));

        Assert.True(result.GetProperty("isError").GetBoolean());
        Assert.Equal("Документ не знайдено.", result.GetProperty("content")[0].GetProperty("text").GetString());
        Assert.False(result.TryGetProperty("structuredContent", out _));
    }

    [Fact]
    public async Task A_key_without_the_scope_of_the_data_reads_nothing()
    {
        var result = Result(await AskAsync(Call("list_saved_routes", "{}")));

        Assert.True(result.GetProperty("isError").GetBoolean());
        Assert.Equal(0, _documents.Reads);
    }

    [Fact]
    public async Task An_answer_over_the_limit_asks_to_narrow_the_query()
    {
        _documents.Title = new string('я', McpServer.MaxResult / 4);
        var answer = await AskAsync(Call("list_documents", "{}"));

        Assert.True(Result(answer).GetProperty("isError").GetBoolean());
        Assert.True(McpJson.ToBytes(answer.Body!).Length < 1024);
    }

    [Fact]
    public async Task The_trail_names_the_tool_and_neither_it_nor_the_log_names_the_arguments()
    {
        await AskAsync(Call("list_documents", """{"search":"таємниця"}"""));
        await AskAsync(Request("made/up-таємниця"));

        Assert.Equal((AuditActions.McpCalled, "list_documents"), Assert.Single(_audit.Entries));
        Assert.Contains(_log.Messages, static m => m.Contains("tools/call", StringComparison.Ordinal) && m.Contains("list_documents", StringComparison.Ordinal));
        Assert.DoesNotContain(_log.Messages, static m => m.Contains("таємниця", StringComparison.Ordinal));
    }

    /// <summary>
    /// A request.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <param name="parameters">The parameters as JSON.</param>
    /// <param name="id">The identifier as JSON.</param>
    /// <returns>The message.</returns>
    private static string Request(string method, string parameters = "{}", string id = "1")
        => $$"""{"jsonrpc":"2.0","id":{{id}},"method":"{{method}}","params":{{parameters}}}""";

    /// <summary>
    /// A call of a tool.
    /// </summary>
    /// <param name="tool">The tool.</param>
    /// <param name="arguments">The arguments as JSON.</param>
    /// <returns>The message.</returns>
    private static string Call(string tool, string arguments)
    {
        var parameters = "{\"name\":\"" + tool + "\",\"arguments\":" + arguments + "}";
        return Request("tools/call", parameters);
    }

    /// <summary>
    /// A batch.
    /// </summary>
    /// <param name="messages">Its messages.</param>
    /// <returns>The body.</returns>
    private static string Batch(params string[] messages) => $"[{string.Join(',', messages)}]";

    /// <summary>
    /// The limit of a key.
    /// </summary>
    /// <param name="messages">The messages of a minute.</param>
    /// <returns>The limit.</returns>
    private static McpLimits Limits(int messages) => new(Options.Create(new IntegrationRateLimitOptions { Mcp = messages }), Options.Create(new OrganizationOptions()));

    /// <summary>
    /// The limit of the address as the host applies it before the endpoint runs.
    /// </summary>
    /// <param name="limits">The limit of a key.</param>
    /// <returns>The limiter, by the key.</returns>
    private static PartitionedRateLimiter<Guid> Address(McpLimits limits)
        => PartitionedRateLimiter.Create<Guid, string>(key => limits.PartitionOf(key.ToString()));

    /// <summary>
    /// Sends a request past the limit of the address.
    /// </summary>
    /// <param name="address">The limiter.</param>
    /// <param name="key">The API key; the one that asks when none is named.</param>
    /// <returns>Whether it was let through.</returns>
    private static bool Enter(PartitionedRateLimiter<Guid> address, Guid? key = null)
    {
        using var lease = address.AttemptAcquire(key ?? Key);
        return lease.IsAcquired;
    }

    /// <summary>
    /// The body of an answer as it is sent.
    /// </summary>
    /// <param name="answer">The answer.</param>
    /// <returns>The JSON.</returns>
    private static JsonElement Json(McpAnswer answer) => JsonElement.Parse(McpJson.ToBytes(answer.Body!));

    /// <summary>
    /// The result of a request that succeeded.
    /// </summary>
    /// <param name="answer">The answer.</param>
    /// <returns>The result.</returns>
    private static JsonElement Result(McpAnswer answer)
    {
        Assert.Equal(200, answer.Status);
        return Json(answer).GetProperty("result");
    }

    /// <summary>
    /// Sends a body with a key that has some permissions.
    /// </summary>
    /// <param name="body">The body.</param>
    /// <param name="permissions">The permissions; none named: <c>documents.view</c>.</param>
    /// <returns>The answer.</returns>
    private Task<McpAnswer> AskAsync(string body, params string[] permissions)
    {
        var held = permissions.Length > 0 ? permissions : [Permissions.Documents.View];
        var server = _cabinet.As(_cabinet.EmployeeA, held, Configure).Get<McpServer>();
        return server.AnswerAsync(Encoding.UTF8.GetBytes(body), Key, TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Sends a body under a limit the test keeps from one request to the next.
    /// </summary>
    /// <param name="limits">The limit.</param>
    /// <param name="body">The body.</param>
    /// <returns>The answer.</returns>
    private Task<McpAnswer> AskAsync(McpLimits limits, string body)
    {
        var services = _cabinet.As(_cabinet.EmployeeA, [Permissions.Documents.View], configured =>
        {
            Configure(configured);
            configured.RemoveAll<McpLimits>();
            configured.AddSingleton(limits);
        });
        return services.Get<McpServer>().AnswerAsync(Encoding.UTF8.GetBytes(body), Key, TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Replaces the documents, the trail and the log.
    /// </summary>
    /// <param name="services">The services.</param>
    private void Configure(IServiceCollection services)
    {
        services.RemoveAll<IDocumentReader>();
        services.AddSingleton<IDocumentReader>(_documents);
        services.AddSingleton<ILogger<McpServer>>(_log);
        _audit.Register(services);
    }
}
