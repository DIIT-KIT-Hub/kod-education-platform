using System.Globalization;
using System.Net;
using ODC.Channels.Core.Protocol;
using ODC.Channels.Core.Telegram;
using ODC.Modules.Notifications.Delivery.Services;
using ODC.Platform.Infrastructure.Gateway;

namespace ODC.Modules.Notifications.Telegram.Services;

/// <summary>
/// Reaches Telegram through the notification gateway: this process holds no token and needs no way out to Telegram. What the
/// gateway answers is a hint like Telegram's own answers were: it decides nothing about who is told what. A gateway that does
/// not answer is a Telegram that does not: the channel waits, and nothing is lost.
/// </summary>
/// <param name="gateway">Asks the gateway.</param>
/// <param name="pauses">Leaves Telegram alone for a while after a failure.</param>
/// <param name="reports">Tells the log of failures.</param>
/// <param name="token">Remembers whether Telegram knows the token the gateway holds.</param>
internal sealed class GatewayTelegramTransport(GatewayClient gateway, ChannelPauses pauses, TelegramReports reports, BotTokenState token) : ITelegramTransport
{
    /// <summary>
    /// How long a wait for commands may take: what the gateway itself gives Telegram, and a little for the way. It is shorter
    /// than the lease of whoever reads (<see cref="TelegramPolling.Lease"/>).
    /// </summary>
    internal static readonly TimeSpan PollLimit = TelegramApi.PollWait + TelegramApi.Timeout + TimeSpan.FromSeconds(10);

    /// <inheritdoc />
    public async Task<IReadOnlyList<TelegramUpdate>?> ReadUpdatesAsync(long offset, CancellationToken cancellationToken)
    {
        var answer = await gateway.AskAsync<UpdatesRequest, UpdatesAnswer>(GatewayRoutes.TelegramUpdates, new UpdatesRequest(offset), PollLimit, cancellationToken);
        if (answer.Body is { } found)
        {
            token.Note(isRefused: false);
            return [.. found.Updates.Select(static u => u.ToUpdate())];
        }

        if (answer.Outcome == GatewayOutcomes.TokenRefused)
        {
            token.Note(isRefused: true);
        }

        reports.Failed("getUpdates", ReasonOf(answer.Status, answer.Outcome));
        return null;
    }

    /// <inheritdoc />
    public async Task<TelegramOutcome> SendAsync(long chatId, string text, TelegramButton? button, CancellationToken cancellationToken)
    {
        if (pauses.IsPaused(TelegramApi.Host))
        {
            return TelegramOutcome.Unavailable;
        }

        var answer = await gateway.AskAsync<MessageRequest, MessageAnswer>(GatewayRoutes.TelegramMessages, new MessageRequest(chatId, text, button), cancellationToken);
        if (answer is { Status: (int)HttpStatusCode.BadRequest, Outcome: GatewayOutcomes.InvalidButton } && button is not null)
        {
            // Its settings allow no button to this cabinet: the message says what happened all the same, as when Telegram
            // itself refuses the button.
            reports.WithoutButton(byGateway: true);
            return await SendAsync(chatId, text, null, cancellationToken);
        }

        var outcome = OutcomeOf(answer);
        if (outcome == TelegramOutcome.Unavailable)
        {
            pauses.Pause(TelegramApi.Host, answer.Body?.RetryAfterSeconds is { } seconds ? TimeSpan.FromSeconds(seconds) : answer.RetryAfter);
        }

        if (outcome is TelegramOutcome.Unavailable or TelegramOutcome.Refused)
        {
            reports.Failed("sendMessage", answer.Body is null ? ReasonOf(answer.Status, answer.Outcome) : $"{outcome}, says the gateway");
        }

        return outcome;
    }

    /// <summary>
    /// What became of a message: a request the gateway does not take is never taken later either, anything else it answers
    /// without a result is a Telegram that did not answer.
    /// </summary>
    /// <param name="answer">The answer of the gateway.</param>
    /// <returns>The outcome.</returns>
    private static TelegramOutcome OutcomeOf(GatewayAnswer<MessageAnswer> answer) => answer switch
    {
        { Body: { } body } => body.Outcome,
        { Status: (int)HttpStatusCode.BadRequest or (int)HttpStatusCode.RequestEntityTooLarge } => TelegramOutcome.Refused,
        _ => TelegramOutcome.Unavailable,
    };

    /// <summary>
    /// Says why the gateway gave no result.
    /// </summary>
    /// <param name="status">The status of its answer, 0 without one.</param>
    /// <param name="outcome">What it named as the reason.</param>
    /// <returns>The reason; of what the gateway wrote only a reason the protocol knows is repeated.</returns>
    private static string ReasonOf(int status, string? outcome)
    {
        if (status == 0)
        {
            return "the gateway did not answer";
        }

        var known = outcome is GatewayOutcomes.InvalidRequest or GatewayOutcomes.InvalidText or GatewayOutcomes.InvalidButton
            or GatewayOutcomes.PollInProgress or GatewayOutcomes.TelegramUnavailable or GatewayOutcomes.TokenRefused or GatewayOutcomes.Busy;
        return string.Create(CultureInfo.InvariantCulture, $"the gateway answered {status} ({(known ? outcome : "no known reason")})");
    }
}
