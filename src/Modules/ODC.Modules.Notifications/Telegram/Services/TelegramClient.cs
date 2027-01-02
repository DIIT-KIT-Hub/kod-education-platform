using System.Globalization;
using System.Net.Sockets;
using System.Text.Json;
using Microsoft.Extensions.Options;
using ODC.Modules.Notifications.Delivery.Services;
using ODC.Modules.Notifications.Telegram.Options;
using ODC.Platform.Infrastructure.Telemetry;

namespace ODC.Modules.Notifications.Telegram.Services;

/// <summary>
/// Calls the Bot API of Telegram, the only address this channel contacts. The token of the bot is a part of every address, so
/// neither an address nor the message of an exception is ever logged or passed on: only the method and the status are.
/// </summary>
/// <param name="clients">The HTTP clients.</param>
/// <param name="options">The bot.</param>
/// <param name="pauses">Leaves Telegram alone for a while after a failure.</param>
/// <param name="throttle">Keeps a failure that repeats from filling the log.</param>
/// <param name="time">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class TelegramClient(
    IHttpClientFactory clients,
    IOptions<TelegramOptions> options,
    ChannelPauses pauses,
    LogThrottle throttle,
    TimeProvider time,
    ILogger<TelegramClient> logger)
{
    /// <summary>
    /// The name of the HTTP client.
    /// </summary>
    public const string ClientName = "telegram";

    /// <summary>
    /// The host of the Bot API.
    /// </summary>
    public const string Host = "api.telegram.org";

    /// <summary>
    /// The longest answer read.
    /// </summary>
    public const int MaxAnswer = 4 * 1024 * 1024;

    /// <summary>
    /// The deadline of a message.
    /// </summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    /// <summary>
    /// How long Telegram waits for the next command before it answers that there is none.
    /// </summary>
    public static readonly TimeSpan PollWait = TimeSpan.FromSeconds(25);

    /// <summary>
    /// How many updates are read at once.
    /// </summary>
    private const int PollLimit = 20;

    /// <summary>
    /// How the Bot API writes JSON.
    /// </summary>
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    /// <summary>
    /// The only updates the bot asks for.
    /// </summary>
    private static readonly string[] Wanted = ["message"];

    /// <summary>
    /// Waits for the next commands of the bot.
    /// </summary>
    /// <param name="offset">The first update not read yet; Telegram forgets those before it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The updates, or <see langword="null"/> when Telegram did not answer.</returns>
    public async Task<IReadOnlyList<TelegramUpdate>?> ReadUpdatesAsync(long offset, CancellationToken cancellationToken)
    {
        var body = new { Offset = offset, Limit = PollLimit, Timeout = (int)PollWait.TotalSeconds, AllowedUpdates = Wanted };
        var (status, answer) = await CallAsync("getUpdates", body, PollWait + Timeout, cancellationToken);
        if (status == StatusCodes.Status200OK && answer is { ValueKind: JsonValueKind.Object } found && found.TryGetProperty("result", out var result))
        {
            return Read(result);
        }

        Report("getUpdates", status);
        return null;
    }

    /// <summary>
    /// Sends a message.
    /// </summary>
    /// <param name="chatId">The chat.</param>
    /// <param name="text">The text, plain.</param>
    /// <param name="button">The button under it, if any: its text and address.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How it ended.</returns>
    public async Task<TelegramOutcome> SendAsync(long chatId, string text, (string Text, string Url)? button, CancellationToken cancellationToken)
    {
        if (pauses.IsPaused(Host))
        {
            return TelegramOutcome.Unavailable;
        }

        var message = new Dictionary<string, object>
        {
            ["chat_id"] = chatId,
            ["text"] = text,
            ["link_preview_options"] = new Dictionary<string, bool> { ["is_disabled"] = true },
        };
        if (button is { } shown)
        {
            var key = new Dictionary<string, string> { ["text"] = shown.Text, ["url"] = shown.Url };
            message["reply_markup"] = new Dictionary<string, object> { ["inline_keyboard"] = new[] { new[] { key } } };
        }

        var (status, answer) = await CallAsync("sendMessage", message, Timeout, cancellationToken);
        switch (status)
        {
            case StatusCodes.Status200OK:
                return TelegramOutcome.Taken;
            case StatusCodes.Status403Forbidden:
                return TelegramOutcome.Blocked;
            case StatusCodes.Status400BadRequest when button is not null:
                // Telegram takes a button only to an address it finds good, and a cabinet inside an organization's network or
                // on a developer's machine has none: the message says what happened all the same, so it goes without the
                // button. Whatever else was wrong with it is refused a second time and ends as before.
                if (throttle.Count("telegram:button") is { } count)
                {
                    LogWithoutButton(logger, count);
                }

                return await SendAsync(chatId, text, null, cancellationToken);
            case StatusCodes.Status429TooManyRequests or >= 500 or 0:
                pauses.Pause(Host, WaitOf(answer));
                Report("sendMessage", status);
                return TelegramOutcome.Unavailable;
            default:
                Report("sendMessage", status);
                return TelegramOutcome.Refused;
        }
    }

    /// <summary>
    /// Logs a call that failed.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="method">The method of the Bot API.</param>
    /// <param name="reason">The status, or that there was no answer.</param>
    /// <param name="count">How many such failures since the last line.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Telegram did not carry out {Method}: {Reason} ({Count} since the last such line)")]
    private static partial void LogFailed(ILogger logger, string method, string reason, int count);

    /// <summary>
    /// Logs that a message is tried again without its button.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="count">How many such messages since the last line.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Telegram refused a message with the button that opens the cabinet, so it goes without the button: Telegram may not take the address of Email:SiteUrl ({Count} since the last such line)")]
    private static partial void LogWithoutButton(ILogger logger, int count);

    /// <summary>
    /// Reads the updates of an answer.
    /// </summary>
    /// <param name="result">The updates as Telegram wrote them.</param>
    /// <returns>The updates; one that cannot be read keeps its number alone, so it is passed over and not asked for again.</returns>
    private static List<TelegramUpdate> Read(JsonElement result)
    {
        var updates = new List<TelegramUpdate>();
        if (result.ValueKind != JsonValueKind.Array)
        {
            return updates;
        }

        foreach (var item in result.EnumerateArray())
        {
            try
            {
                if (item.Deserialize<TelegramUpdate>(Json) is { } update)
                {
                    updates.Add(update);
                }
            }
            catch (JsonException)
            {
                if (item.ValueKind == JsonValueKind.Object && item.TryGetProperty("update_id", out var id) && id.ValueKind == JsonValueKind.Number && id.TryGetInt64(out var number))
                {
                    updates.Add(new TelegramUpdate(number, null));
                }
            }
        }

        return updates;
    }

    /// <summary>
    /// Reads how long Telegram asked to wait.
    /// </summary>
    /// <param name="answer">The answer.</param>
    /// <returns>The time, if it named one.</returns>
    private static TimeSpan? WaitOf(JsonElement? answer)
    {
        if (answer is { ValueKind: JsonValueKind.Object } found
            && found.TryGetProperty("parameters", out var parameters)
            && parameters.ValueKind == JsonValueKind.Object
            && parameters.TryGetProperty("retry_after", out var seconds)
            && seconds.ValueKind == JsonValueKind.Number
            && seconds.TryGetInt32(out var wait))
        {
            return TimeSpan.FromSeconds(wait);
        }

        return null;
    }

    /// <summary>
    /// Calls a method within one deadline.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <param name="body">Its parameters.</param>
    /// <param name="limit">The deadline.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The status, 0 without an answer, and the answer when it is JSON.</returns>
    private async Task<(int Status, JsonElement? Answer)> CallAsync(string method, object body, TimeSpan limit, CancellationToken cancellationToken)
    {
        using var deadline = new CancellationTokenSource(limit, time);
        using var either = CancellationTokenSource.CreateLinkedTokenSource(deadline.Token, cancellationToken);
        var status = 0;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, new Uri($"https://{Host}/bot{options.Value.BotToken}/{method}"))
            {
                Content = JsonContent.Create(body, body.GetType(), options: Json),
            };
            using var response = await clients.CreateClient(ClientName).SendAsync(request, HttpCompletionOption.ResponseContentRead, either.Token);
            status = (int)response.StatusCode;
            var bytes = await response.Content.ReadAsByteArrayAsync(either.Token);
            return (status, JsonElement.Parse(bytes));
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return (status, null);
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or SocketException or JsonException)
        {
            return (status, null);
        }
    }

    /// <summary>
    /// Logs a failure, one line a minute per method.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <param name="status">The status, 0 without an answer.</param>
    private void Report(string method, int status)
    {
        if (throttle.Count($"telegram:{method}") is { } count)
        {
            var reason = status == 0 ? "no answer" : status.ToString(CultureInfo.InvariantCulture);
            LogFailed(logger, method, reason, count);
        }
    }
}
