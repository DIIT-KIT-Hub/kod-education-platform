using ODC.Channels.Core.Protocol;
using ODC.Channels.Core.Telegram;
using ODC.Gateway.Hosting;

namespace ODC.Gateway.Telegram;

/// <summary>
/// <c>POST /v1/telegram/updates</c>: waits for what people write to the bot and passes on the little a command needs.
/// </summary>
internal static class UpdatesEndpoint
{
    /// <summary>
    /// Handles a request.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="lanes">The one place.</param>
    /// <param name="telegram">The Bot API.</param>
    /// <param name="lifetime">Ends the wait as the gateway stops.</param>
    /// <returns>A task.</returns>
    public static async Task HandleAsync(HttpContext context, TelegramLanes lanes, TelegramApi telegram, IHostApplicationLifetime lifetime)
    {
        using var turn = await lanes.Updates.EnterAsync(context.RequestAborted);
        if (turn is null)
        {
            Refusals.Refuse(context.Response, StatusCodes.Status409Conflict, GatewayOutcomes.PollInProgress);
            return;
        }

        if (await Bodies.ReadAsync<UpdatesRequest>(context) is not { } request)
        {
            return;
        }

        using var either = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted, lifetime.ApplicationStopping);
        TelegramReading reading;
        try
        {
            reading = await telegram.ReadUpdatesAsync(request.Offset, either.Token);
        }
        catch (OperationCanceledException) when (!context.RequestAborted.IsCancellationRequested)
        {
            reading = new TelegramReading(null, 0);
        }

        if (reading.Updates is not { } updates)
        {
            // A token Telegram does not know is the operator's to replace, so the cabinet is told of it apart.
            var outcome = reading.Status == StatusCodes.Status401Unauthorized ? GatewayOutcomes.TokenRefused : GatewayOutcomes.TelegramUnavailable;
            RequestGate.Note(context, outcome);
            Refusals.Refuse(context.Response, StatusCodes.Status502BadGateway, outcome, reading.RetryAfter);
            return;
        }

        await Bodies.WriteAsync(context, new UpdatesAnswer([.. updates.Select(GatewayUpdate.Of)]));
    }
}
