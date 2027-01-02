using System.Net;
using Microsoft.Extensions.Options;
using ODC.Channels.Core.Telegram;
using ODC.Modules.Notifications.Delivery.Services;
using ODC.Modules.Notifications.Telegram.Options;

namespace ODC.Modules.Notifications.Telegram.Services;

/// <summary>
/// Calls the Bot API from this process, with the token of its settings: a cabinet without a notification gateway.
/// </summary>
/// <param name="clients">The HTTP clients.</param>
/// <param name="options">The bot.</param>
/// <param name="pauses">Leaves Telegram alone for a while after a failure.</param>
/// <param name="reports">Tells the log of failures.</param>
/// <param name="token">Remembers whether Telegram knows the token.</param>
/// <param name="time">The clock.</param>
internal sealed class DirectTelegramTransport(IHttpClientFactory clients, IOptions<TelegramOptions> options, ChannelPauses pauses, TelegramReports reports, BotTokenState token, TimeProvider time) : ITelegramTransport
{
    /// <summary>
    /// The name of the HTTP client.
    /// </summary>
    public const string ClientName = "telegram";

    /// <summary>
    /// The Bot API.
    /// </summary>
    private readonly TelegramApi _api = new(
        () => clients.CreateClient(ClientName),
        () => options.Value.BotToken ?? throw new InvalidOperationException("This process has no token of the bot (Notifications:Telegram:BotToken)."),
        time);

    /// <inheritdoc />
    public async Task<IReadOnlyList<TelegramUpdate>?> ReadUpdatesAsync(long offset, CancellationToken cancellationToken)
    {
        var reading = await _api.ReadUpdatesAsync(offset, cancellationToken);
        if (reading.Updates is null)
        {
            reports.Failed("getUpdates", reading.Status);
        }

        if (reading.Updates is not null || reading.Status == (int)HttpStatusCode.Unauthorized)
        {
            token.Note(isRefused: reading.Updates is null);
        }

        return reading.Updates;
    }

    /// <inheritdoc />
    public async Task<TelegramOutcome> SendAsync(long chatId, string text, TelegramButton? button, CancellationToken cancellationToken)
    {
        if (pauses.IsPaused(TelegramApi.Host))
        {
            return TelegramOutcome.Unavailable;
        }

        var sending = await _api.SendAsync(chatId, text, button, cancellationToken);
        if (sending.IsWithoutButton)
        {
            reports.WithoutButton(byGateway: false);
        }

        if (sending.Status == (int)HttpStatusCode.Unauthorized)
        {
            token.Note(isRefused: true);
        }

        if (sending.Outcome == TelegramOutcome.Unavailable)
        {
            pauses.Pause(TelegramApi.Host, sending.RetryAfter);
        }

        if (sending.Outcome is TelegramOutcome.Unavailable or TelegramOutcome.Refused)
        {
            reports.Failed("sendMessage", sending.Status);
        }

        return sending.Outcome;
    }
}
