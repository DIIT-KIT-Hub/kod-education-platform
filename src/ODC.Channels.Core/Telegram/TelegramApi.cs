using System.Net;
using System.Net.Sockets;
using System.Text.Json;

namespace ODC.Channels.Core.Telegram;

/// <summary>
/// Calls the Bot API of Telegram. The token of the bot is a part of every address, so neither an address nor the message of an
/// exception is ever passed on: only the status of an answer is.
/// </summary>
/// <param name="clients">Gives the HTTP client, set up by <see cref="Prepare"/>.</param>
/// <param name="token">Gives the token, of the form <see cref="TelegramToken.IsValid"/> checks.</param>
/// <param name="time">The clock.</param>
public sealed class TelegramApi(Func<HttpClient> clients, Func<string> token, TimeProvider time)
{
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
    /// Sets up the client of the Bot API. Every call has a deadline of its own: waiting for a command lasts longer than
    /// sending a message.
    /// </summary>
    /// <param name="client">The client.</param>
    public static void Prepare(HttpClient client)
    {
        ArgumentNullException.ThrowIfNull(client);
        client.Timeout = System.Threading.Timeout.InfiniteTimeSpan;
        client.MaxResponseContentBufferSize = MaxAnswer;
    }

    /// <summary>
    /// Waits for the next commands of the bot.
    /// </summary>
    /// <param name="offset">The first update not read yet; Telegram forgets those before it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The updates, or why there are none.</returns>
    public async Task<TelegramReading> ReadUpdatesAsync(long offset, CancellationToken cancellationToken)
    {
        var body = new { Offset = offset, Limit = PollLimit, Timeout = (int)PollWait.TotalSeconds, AllowedUpdates = Wanted };
        var (status, answer) = await CallAsync("getUpdates", body, PollWait + Timeout, cancellationToken);
        return status == (int)HttpStatusCode.OK && answer is { ValueKind: JsonValueKind.Object } found && found.TryGetProperty("result", out var result)
            ? new TelegramReading(Read(result), status)
            : new TelegramReading(null, status, WaitOf(answer));
    }

    /// <summary>
    /// Sends a message.
    /// </summary>
    /// <param name="chatId">The chat.</param>
    /// <param name="text">The text, plain.</param>
    /// <param name="button">The button under it, if any.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How it ended.</returns>
    public async Task<TelegramSending> SendAsync(long chatId, string text, TelegramButton? button, CancellationToken cancellationToken)
    {
        var message = new Dictionary<string, object>
        {
            ["chat_id"] = chatId,
            ["text"] = text,
            ["link_preview_options"] = new Dictionary<string, bool> { ["is_disabled"] = true },
        };
        if (button is not null)
        {
            var key = new Dictionary<string, string> { ["text"] = button.Text, ["url"] = button.Url };
            message["reply_markup"] = new Dictionary<string, object> { ["inline_keyboard"] = new[] { new[] { key } } };
        }

        var (status, answer) = await CallAsync("sendMessage", message, Timeout, cancellationToken);
        switch (status)
        {
            case (int)HttpStatusCode.OK:
                return new TelegramSending(TelegramOutcome.Taken, status);
            case (int)HttpStatusCode.Forbidden:
                return new TelegramSending(TelegramOutcome.Blocked, status);
            case (int)HttpStatusCode.BadRequest when button is not null:
                // Telegram takes a button only to an address it finds good, and a cabinet inside an organization's network or
                // on a developer's machine has none: the message says what happened all the same, so it goes without the
                // button. Whatever else was wrong with it is refused a second time and ends as before.
                return await SendAsync(chatId, text, null, cancellationToken) with { IsWithoutButton = true };
            case (int)HttpStatusCode.TooManyRequests or >= 500 or 0:
                return new TelegramSending(TelegramOutcome.Unavailable, status, WaitOf(answer));
            case (int)HttpStatusCode.Unauthorized:
                // Telegram does not know the token: it was taken back, as one is when it may have leaked. Nothing is wrong
                // with the message, so it waits for the new token like one Telegram had no time for (review R17-02).
                return new TelegramSending(TelegramOutcome.Unavailable, status);
            default:
                return new TelegramSending(TelegramOutcome.Refused, status);
        }
    }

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
            && seconds.TryGetInt32(out var wait)
            && wait > 0)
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
            using var request = new HttpRequestMessage(HttpMethod.Post, new Uri($"https://{Host}/bot{token()}/{method}"))
            {
                Content = JsonContent.Create(body, body.GetType(), options: Json),
            };
            using var response = await clients().SendAsync(request, HttpCompletionOption.ResponseContentRead, either.Token);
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
}
