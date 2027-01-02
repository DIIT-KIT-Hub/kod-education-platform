using System.Net;
using System.Text.Json;
using ODC.Channels.Core.Protocol;
using ODC.Channels.Core.Telegram;
using ODC.Gateway.Tests.Support;

namespace ODC.Gateway.Tests.Telegram;

/// <summary>
/// The messages of the cabinet on their way to Telegram.
/// </summary>
public sealed class MessagesTests
{
    /// <summary>
    /// The button the cabinet puts under a message.
    /// </summary>
    private static readonly TelegramButton Button = new("Відкрити кабінет", "https://odc.test/notifications/open/5");

    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_message_reaches_telegram_as_it_was_written()
    {
        await using var service = await RunningService.StartAsync("--Telegram:LinkHosts:0=odc.test");
        using var client = service.Allowed();

        using var response = await SendAsync(client, "Документ очікує\nВашого підпису", Button);

        Assert.Equal("""{"outcome":"Taken"}""", (await RunningService.ReadAsync(response)).GetRawText());
        var sent = service.Telegram.Body(0);
        Assert.EndsWith("/sendMessage", service.Telegram.Calls[0].Address.AbsolutePath, StringComparison.Ordinal);
        Assert.Equal(1001, sent.GetProperty("chat_id").GetInt64());
        Assert.Equal("Документ очікує\nВашого підпису", sent.GetProperty("text").GetString());
        Assert.True(sent.GetProperty("link_preview_options").GetProperty("is_disabled").GetBoolean());
        var button = sent.GetProperty("reply_markup").GetProperty("inline_keyboard")[0][0];
        Assert.Equal((Button.Text, Button.Url), (button.GetProperty("text").GetString(), button.GetProperty("url").GetString()));
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, """{"ok":false}""", """{"outcome":"Blocked"}""")]
    [InlineData(HttpStatusCode.NotFound, """{"ok":false}""", """{"outcome":"Refused"}""")]
    [InlineData(HttpStatusCode.BadGateway, "<html>", """{"outcome":"Unavailable"}""")]

    // A token taken back: the messages wait for the new one (review R17-02).
    [InlineData(HttpStatusCode.Unauthorized, """{"ok":false,"error_code":401,"description":"Unauthorized"}""", """{"outcome":"Unavailable"}""")]
    [InlineData(HttpStatusCode.TooManyRequests, """{"ok":false,"parameters":{"retry_after":30}}""", """{"outcome":"Unavailable","retryAfterSeconds":30}""")]
    public async Task What_telegram_says_is_told_as_an_outcome(HttpStatusCode status, string body, string expected)
    {
        await using var service = await RunningService.StartAsync();
        using var client = service.Allowed();
        service.Telegram.Always(status, body);

        using var response = await SendAsync(client, "Текст", Button);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(expected, (await RunningService.ReadAsync(response)).GetRawText());
        Assert.Single(service.Telegram.Calls);
    }

    [Fact]
    public async Task A_message_whose_button_telegram_refuses_goes_without_it()
    {
        await using var service = await RunningService.StartAsync();
        using var client = service.Allowed();
        service.Telegram.Answer = static (body, _) => Task.FromResult(body.Contains("reply_markup", StringComparison.Ordinal)
            ? (HttpStatusCode.BadRequest, """{"ok":false,"error_code":400}""")
            : (HttpStatusCode.OK, """{"ok":true}"""));

        using var response = await SendAsync(client, "Текст", Button);

        Assert.Equal("""{"outcome":"Taken"}""", (await RunningService.ReadAsync(response)).GetRawText());
        Assert.Equal(2, service.Telegram.Calls.Count);
        Assert.False(service.Telegram.Body(1).TryGetProperty("reply_markup", out _));

        // Refused for another reason: not asked a third time.
        service.Telegram.Always(HttpStatusCode.BadRequest, """{"ok":false,"error_code":400}""");
        using var refused = await SendAsync(client, "Текст", Button);
        Assert.Equal("""{"outcome":"Refused"}""", (await RunningService.ReadAsync(refused)).GetRawText());
        Assert.Equal(4, service.Telegram.Calls.Count);
    }

    [Theory]
    [InlineData("кабінет.укр", "https://кабінет.укр/open/1")]
    [InlineData("кабінет.укр", "https://xn--80acmrr5a1k.xn--j1amh/open/1")]
    [InlineData("КАБІНЕТ.УКР", "https://кабінет.укр/open/1")]
    [InlineData("xn--80acmrr5a1k.xn--j1amh", "https://кабінет.укр/open/1")]
    [InlineData("ODC.Test", "https://odc.test/open/1")]
    public async Task A_button_to_a_site_with_a_ukrainian_name_is_taken(string host, string address)
    {
        // The setting names the host as people read it, the address of a button has it in ASCII (review R17-04).
        await using var service = await RunningService.StartAsync($"--Telegram:LinkHosts:0={host}");
        using var client = service.Allowed();

        using var response = await SendAsync(client, "Текст", Button with { Url = address });

        Assert.Equal((HttpStatusCode.OK, null), (response.StatusCode, response.StatusCode == HttpStatusCode.OK ? null : RunningService.OutcomeOf(response)));
        var sent = service.Telegram.Body(0).GetProperty("reply_markup").GetProperty("inline_keyboard")[0][0].GetProperty("url").GetString();
        Assert.StartsWith(host.StartsWith("ODC", StringComparison.Ordinal) ? "https://odc.test/" : "https://xn--80acmrr5a1k.xn--j1amh/", sent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_button_to_another_site_with_a_ukrainian_name_is_refused()
    {
        await using var service = await RunningService.StartAsync("--Telegram:LinkHosts:0=кабінет.укр");
        using var client = service.Allowed();

        using var response = await SendAsync(client, "Текст", Button with { Url = "https://кабінeт.укр/open/1" });

        // The "e" of that address is Latin: another host, which only looks the same.
        Assert.Equal((HttpStatusCode.BadRequest, GatewayOutcomes.InvalidButton), (response.StatusCode, RunningService.OutcomeOf(response)));
        Assert.Empty(service.Telegram.Calls);
    }

    [Fact]
    public async Task What_no_message_of_the_cabinet_looks_like_is_400()
    {
        await using var service = await RunningService.StartAsync("--Telegram:LinkHosts:0=odc.test");
        using var client = service.Allowed();
        (string Text, TelegramButton? Button, string Outcome)[] attempts =
        [
            (string.Empty, null, GatewayOutcomes.InvalidText),
            (new string('я', 1025), null, GatewayOutcomes.InvalidText),
            ("Текст\u0007", null, GatewayOutcomes.InvalidText),
            ("Текст\r\n", null, GatewayOutcomes.InvalidText),
            ("Текст", Button with { Text = string.Empty }, GatewayOutcomes.InvalidButton),
            ("Текст", Button with { Url = "http://odc.test/" }, GatewayOutcomes.InvalidButton),
            ("Текст", Button with { Url = "/notifications" }, GatewayOutcomes.InvalidButton),
            ("Текст", Button with { Url = "https://odc.test.example/" }, GatewayOutcomes.InvalidButton),
            ("Текст", Button with { Url = "https://odc.test@example.com/" }, GatewayOutcomes.InvalidButton),
        ];

        foreach (var (text, button, outcome) in attempts)
        {
            using var response = await SendAsync(client, text, button);
            Assert.Equal((HttpStatusCode.BadRequest, outcome), (response.StatusCode, RunningService.OutcomeOf(response)));
        }

        using var another = await RunningService.AskAsync(client, GatewayRoutes.TelegramMessages, """{"chatId":1}""");
        Assert.Equal((HttpStatusCode.BadRequest, GatewayOutcomes.InvalidRequest), (another.StatusCode, RunningService.OutcomeOf(another)));
        using var large = await RunningService.AskAsync(client, GatewayRoutes.TelegramMessages, new string(' ', GatewayLimits.MaxBody + 1));
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, large.StatusCode);
        Assert.Empty(service.Telegram.Calls);

        // The longest text is taken.
        using var longest = await SendAsync(client, new string('я', 1024), null);
        Assert.Equal(HttpStatusCode.OK, longest.StatusCode);
    }

    [Fact]
    public async Task More_messages_than_places_are_503()
    {
        await using var service = await RunningService.StartAsync("--Telegram:ConcurrentMessages=2");
        using var client = service.Allowed();
        using var waiting = new SemaphoreSlim(0);
        var end = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        service.Telegram.Answer = async (_, cancellationToken) =>
        {
            waiting.Release();
            await end.Task.WaitAsync(cancellationToken);
            return (HttpStatusCode.OK, """{"ok":true}""");
        };

        Task<HttpResponseMessage>[] taken = [SendAsync(client, "Перше", null), SendAsync(client, "Друге", null)];
        Assert.True(await waiting.WaitAsync(TimeSpan.FromSeconds(30), Token));
        Assert.True(await waiting.WaitAsync(TimeSpan.FromSeconds(30), Token));
        using var refused = await SendAsync(client, "Третє", null);
        Assert.Equal((HttpStatusCode.ServiceUnavailable, GatewayOutcomes.Busy), (refused.StatusCode, RunningService.OutcomeOf(refused)));
        Assert.NotNull(refused.Headers.RetryAfter?.Delta);

        end.SetResult();
        foreach (var response in await Task.WhenAll(taken))
        {
            using (response)
            {
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            }
        }
    }

    /// <summary>
    /// Sends a message.
    /// </summary>
    /// <param name="client">The client.</param>
    /// <param name="text">The text.</param>
    /// <param name="button">The button.</param>
    /// <returns>The answer.</returns>
    private static Task<HttpResponseMessage> SendAsync(HttpClient client, string text, TelegramButton? button)
        => RunningService.AskAsync(client, GatewayRoutes.TelegramMessages, JsonSerializer.Serialize(new MessageRequest(1001, text, button), GatewayJson.Options));
}
