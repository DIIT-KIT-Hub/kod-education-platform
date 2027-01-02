using System.Globalization;
using ODC.Channels.Core.Protocol;
using ODC.Channels.Core.Telegram;
using ODC.Gateway.Hosting;

namespace ODC.Gateway.Telegram;

/// <summary>
/// <c>POST /v1/telegram/messages</c>: sends a message of the bot. What it says and to whom is the cabinet's to decide; the
/// gateway only refuses what no message of the cabinet looks like.
/// </summary>
internal static class MessagesEndpoint
{
    /// <summary>
    /// How long a client waits before it tries full places again.
    /// </summary>
    private static readonly TimeSpan BusyWait = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Handles a request.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="lanes">The places.</param>
    /// <param name="telegram">The Bot API.</param>
    /// <param name="links">The hosts a button may lead to.</param>
    /// <returns>A task.</returns>
    public static async Task HandleAsync(HttpContext context, TelegramLanes lanes, TelegramApi telegram, LinkHosts links)
    {
        using var turn = await lanes.Messages.EnterAsync(context.RequestAborted);
        if (turn is null)
        {
            Refusals.Refuse(context.Response, StatusCodes.Status503ServiceUnavailable, GatewayOutcomes.Busy, BusyWait);
            return;
        }

        if (await Bodies.ReadAsync<MessageRequest>(context) is not { } request)
        {
            return;
        }

        if (!IsText(request.Text))
        {
            Refusals.Refuse(context.Response, StatusCodes.Status400BadRequest, GatewayOutcomes.InvalidText);
            return;
        }

        var button = request.Button is null ? null : Checked(request.Button, links.Names);
        if (button is null && request.Button is not null)
        {
            // The log says who refused it: this gateway, by its own settings, before Telegram saw anything.
            RequestGate.Note(context, "the button is refused here (not https, or a host Telegram:LinkHosts does not name)");
            Refusals.Refuse(context.Response, StatusCodes.Status400BadRequest, GatewayOutcomes.InvalidButton);
            return;
        }

        var sending = await telegram.SendAsync(request.ChatId, request.Text, button, context.RequestAborted);
        RequestGate.Note(context, EndOf(sending));
        await Bodies.WriteAsync(context, new MessageAnswer(sending.Outcome, sending.RetryAfter is { } wait ? (int)wait.TotalSeconds : null));
    }

    /// <summary>
    /// Whether a text may be sent: neither empty nor too long, and a line break is its only control character.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The result.</returns>
    private static bool IsText(string text)
        => !string.IsNullOrWhiteSpace(text) && text.Length <= GatewayLimits.MaxMessageText && !text.Any(static c => char.IsControl(c) && c != '\n');

    /// <summary>
    /// Checks a button: a short text and an https address of an allowed host.
    /// </summary>
    /// <param name="button">The button.</param>
    /// <param name="hosts">The allowed hosts, in the form an address has them; none named allows every one.</param>
    /// <returns>The button with the address as it was read here, its host in ASCII, or <see langword="null"/>.</returns>
    private static TelegramButton? Checked(TelegramButton button, string[] hosts)
    {
        if (string.IsNullOrWhiteSpace(button.Text) || button.Text.Length > GatewayLimits.MaxButtonText || button.Text.Any(char.IsControl)
            || button.Url.Length > GatewayLimits.MaxButtonUrl || button.Url.Any(char.IsControl)
            || !Uri.TryCreate(button.Url, UriKind.Absolute, out var address)
            || address.Scheme != Uri.UriSchemeHttps || address.UserInfo.Length > 0)
        {
            return null;
        }

        if (hosts.Length > 0 && !hosts.Contains(address.IdnHost, StringComparer.OrdinalIgnoreCase))
        {
            return null;
        }

        // The host goes on in the very form it was judged in: ASCII, whatever script the cabinet wrote it in.
        return button with { Url = new UriBuilder(address) { Host = address.IdnHost }.Uri.AbsoluteUri };
    }

    /// <summary>
    /// Says how a message ended, for the log.
    /// </summary>
    /// <param name="sending">The end.</param>
    /// <returns>The words.</returns>
    private static string EndOf(TelegramSending sending)
    {
        var status = sending.Status == 0 ? "no answer" : sending.Status.ToString(CultureInfo.InvariantCulture);
        return $"{sending.Outcome} (Telegram: {status}{(sending.IsWithoutButton ? ", without the button" : string.Empty)})";
    }
}
