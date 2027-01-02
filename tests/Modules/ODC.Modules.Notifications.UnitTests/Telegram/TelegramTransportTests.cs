using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using ODC.Channels.Core.Telegram;
using ODC.Modules.Notifications.Delivery.Services;
using ODC.Modules.Notifications.Telegram.Options;
using ODC.Modules.Notifications.Telegram.Services;
using ODC.Modules.Notifications.UnitTests.Delivery;
using ODC.Platform.Infrastructure.Gateway;
using ODC.Platform.Infrastructure.Telemetry;

namespace ODC.Modules.Notifications.UnitTests.Telegram;

/// <summary>
/// The two ways to Telegram tell the same outcomes: this process itself, and the notification gateway.
/// </summary>
public sealed class TelegramTransportTests : IDisposable
{
    /// <summary>
    /// The button of a message.
    /// </summary>
    private static readonly TelegramButton Button = new("Відкрити кабінет", "https://odc.test/notifications/open/5");

    /// <summary>
    /// Telegram, or the gateway.
    /// </summary>
    private readonly OutsideServers _outside = new();

    /// <summary>
    /// The clock.
    /// </summary>
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 21, 10, 0, 0, TimeSpan.Zero));

    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    /// <inheritdoc />
    public void Dispose() => _outside.Dispose();

    [Theory]
    [InlineData(200, """{"ok":true}""", 200, """{"outcome":"Taken"}""", TelegramOutcome.Taken)]
    [InlineData(403, """{"ok":false}""", 200, """{"outcome":"Blocked"}""", TelegramOutcome.Blocked)]
    [InlineData(404, """{"ok":false}""", 200, """{"outcome":"Refused"}""", TelegramOutcome.Refused)]
    [InlineData(429, """{"ok":false}""", 200, """{"outcome":"Unavailable"}""", TelegramOutcome.Unavailable)]
    [InlineData(500, "<html>", 502, "", TelegramOutcome.Unavailable)]
    public async Task Both_ways_tell_the_same_outcomes(int telegramStatus, string telegram, int gatewayStatus, string gateway, TelegramOutcome expected)
    {
        _outside.Answer = _ => ((HttpStatusCode)telegramStatus, telegram);
        Assert.Equal(expected, await Direct().SendAsync(1001, "Текст", Button, Cancellation));

        _outside.Answer = _ => ((HttpStatusCode)gatewayStatus, gateway);
        Assert.Equal(expected, await Gateway().SendAsync(1001, "Текст", Button, Cancellation));
        Assert.Equal(new Uri("https://gateway.test:8443/v1/telegram/messages"), _outside.Calls[^1].Address);
    }

    [Theory]
    [InlineData(400, "", TelegramOutcome.Refused)]
    [InlineData(413, "", TelegramOutcome.Refused)]
    [InlineData(403, "", TelegramOutcome.Unavailable)]
    [InlineData(503, "", TelegramOutcome.Unavailable)]
    [InlineData(200, "", TelegramOutcome.Unavailable)]
    [InlineData(200, "<html>", TelegramOutcome.Unavailable)]
    [InlineData(200, """{"outcome":"Sent"}""", TelegramOutcome.Unavailable)]
    [InlineData(200, """{"outcome":0}""", TelegramOutcome.Unavailable)]
    public async Task What_the_gateway_should_not_answer_never_passes_for_a_message_taken(int status, string body, TelegramOutcome expected)
    {
        _outside.Answer = _ => ((HttpStatusCode)status, body);

        Assert.Equal(expected, await Gateway().SendAsync(1001, "Текст", null, Cancellation));
    }

    [Fact]
    public async Task A_gateway_that_does_not_answer_is_left_alone_for_a_while()
    {
        var gateway = Gateway();
        _outside.AreDown = true;
        Assert.Equal(TelegramOutcome.Unavailable, await gateway.SendAsync(1001, "Текст", null, Cancellation));
        Assert.Equal(TelegramOutcome.Unavailable, await gateway.SendAsync(1001, "Текст", null, Cancellation));
        Assert.Single(_outside.Calls);
        Assert.Null(await gateway.ReadUpdatesAsync(0, Cancellation));

        _outside.AreDown = false;
        _outside.Answer = static _ => (HttpStatusCode.OK, """{"outcome":"Taken"}""");
        _clock.Advance(ChannelPauses.Usual);
        Assert.Equal(TelegramOutcome.Taken, await gateway.SendAsync(1001, "Текст", null, Cancellation));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_wait_telegram_asks_for_is_kept_either_way(bool isGateway)
    {
        ITelegramTransport transport = isGateway ? Gateway() : Direct();
        _outside.Answer = _ => isGateway
            ? (HttpStatusCode.OK, """{"outcome":"Unavailable","retryAfterSeconds":300}""")
            : (HttpStatusCode.TooManyRequests, """{"ok":false,"parameters":{"retry_after":300}}""");
        Assert.Equal(TelegramOutcome.Unavailable, await transport.SendAsync(1001, "Текст", null, Cancellation));

        _clock.Advance(TimeSpan.FromSeconds(299));
        Assert.Equal(TelegramOutcome.Unavailable, await transport.SendAsync(1001, "Текст", null, Cancellation));
        Assert.Single(_outside.Calls);
        _clock.Advance(TimeSpan.FromSeconds(1));
        await transport.SendAsync(1001, "Текст", null, Cancellation);
        Assert.Equal(2, _outside.Calls.Count);
    }

    [Fact]
    public async Task The_gateway_gets_the_message_and_gives_the_commands()
    {
        _outside.Answer = static _ => (HttpStatusCode.OK, """{"outcome":"Taken"}""");
        await Gateway().SendAsync(1001, "Текст", Button, Cancellation);
        var sent = JsonElement.Parse(_outside.Calls[^1].Text);
        Assert.Equal((1001, "Текст"), (sent.GetProperty("chatId").GetInt64(), sent.GetProperty("text").GetString()));
        Assert.Equal((Button.Text, Button.Url), (sent.GetProperty("button").GetProperty("text").GetString(), sent.GetProperty("button").GetProperty("url").GetString()));

        _outside.Answer = static _ => (HttpStatusCode.OK, """{"updates":[{"updateId":7,"chatId":5,"chatType":"private","languageCode":"uk","text":"/stop"},{"updateId":8}]}""");
        var updates = await Gateway().ReadUpdatesAsync(7, Cancellation);
        Assert.NotNull(updates);
        Assert.Equal(2, updates.Count);
        Assert.Equal(new TelegramUpdate(7, new TelegramMessage(new TelegramChat(5, "private"), new TelegramSender("uk"), "/stop")), updates[0]);
        Assert.Equal(new TelegramUpdate(8, null), updates[1]);
        Assert.Equal("""{"offset":7}""", _outside.Calls[^1].Text);

        _outside.Answer = static _ => (HttpStatusCode.Conflict, string.Empty);
        Assert.Null(await Gateway().ReadUpdatesAsync(7, Cancellation));
    }

    [Fact]
    public async Task A_button_the_gateway_does_not_allow_is_left_out()
    {
        // As with Telegram itself: the message says what happened all the same.
        _outside.AnswerHeaders["ODC-Outcome"] = "invalid_button";
        _outside.Answer = static call => call.Text.Contains("button", StringComparison.Ordinal)
            ? (HttpStatusCode.BadRequest, string.Empty)
            : (HttpStatusCode.OK, """{"outcome":"Taken"}""");

        Assert.Equal(TelegramOutcome.Taken, await Gateway().SendAsync(1001, "Текст", Button, Cancellation));
        Assert.Equal(2, _outside.Calls.Count);
    }

    [Fact]
    public void A_wait_for_commands_ends_before_the_turn_of_the_reader()
        => Assert.InRange(GatewayTelegramTransport.PollLimit, TelegramApi.PollWait + TelegramApi.Timeout, TelegramPolling.Lease);

    /// <summary>
    /// The way of this process itself.
    /// </summary>
    /// <returns>The transport.</returns>
    private DirectTelegramTransport Direct()
        => new(_outside, Options.Create(new TelegramOptions { BotToken = "123456:not-a-real-token-of-any-bot", BotName = "odc_example_bot" }), new ChannelPauses(_clock), Reports(), _clock);

    /// <summary>
    /// The way through the gateway.
    /// </summary>
    /// <returns>The transport.</returns>
    private GatewayTelegramTransport Gateway()
        => new(
            new GatewayClient(_outside, Options.Create(new GatewayOptions { Url = "https://gateway.test:8443" }), new LogThrottle(_clock), NullLogger<GatewayClient>.Instance),
            new ChannelPauses(_clock),
            Reports());

    /// <summary>
    /// The lines of the log, which nobody reads here.
    /// </summary>
    /// <returns>The reports.</returns>
    private TelegramReports Reports() => new(new LogThrottle(_clock), NullLogger<TelegramReports>.Instance);
}
