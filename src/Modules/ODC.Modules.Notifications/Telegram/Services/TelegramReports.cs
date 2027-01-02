using System.Globalization;
using ODC.Platform.Infrastructure.Telemetry;

namespace ODC.Modules.Notifications.Telegram.Services;

/// <summary>
/// Tells the log what Telegram did not do, whichever way it is reached: one line a minute for each kind. Nothing of a message,
/// of a chat or of an address is in a line.
/// </summary>
/// <param name="throttle">Counts what is not written.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class TelegramReports(LogThrottle throttle, ILogger<TelegramReports> logger)
{
    /// <summary>
    /// Tells of a call that failed.
    /// </summary>
    /// <param name="method">The method of the Bot API.</param>
    /// <param name="status">The status of the answer, 0 without one.</param>
    public void Failed(string method, int status)
        => Failed(method, status == 0 ? "no answer" : status.ToString(CultureInfo.InvariantCulture));

    /// <summary>
    /// Tells of a call that failed.
    /// </summary>
    /// <param name="method">The method of the Bot API.</param>
    /// <param name="reason">Why.</param>
    public void Failed(string method, string reason)
    {
        if (throttle.Count($"telegram:{method}") is { } count)
        {
            LogFailed(method, reason, count);
        }
    }

    /// <summary>
    /// Tells that a message went without its button, and who refused the button.
    /// </summary>
    /// <param name="byGateway">Whether the notification gateway refused it by its own settings; else Telegram did.</param>
    public void WithoutButton(bool byGateway)
    {
        if (throttle.Count(byGateway ? "telegram:button:gateway" : "telegram:button") is not { } count)
        {
            return;
        }

        if (byGateway)
        {
            LogWithoutButtonByGateway(count);
        }
        else
        {
            LogWithoutButton(count);
        }
    }

    /// <summary>
    /// Logs a call that failed.
    /// </summary>
    /// <param name="method">The method of the Bot API.</param>
    /// <param name="reason">The status, or that there was no answer.</param>
    /// <param name="count">How many such failures since the last line.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Telegram did not carry out {Method}: {Reason} ({Count} since the last such line)")]
    private partial void LogFailed(string method, string reason, int count);

    /// <summary>
    /// Logs that a message is tried again without its button.
    /// </summary>
    /// <param name="count">How many such messages since the last line.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Telegram refused a message with the button that opens the cabinet, so it goes without the button: Telegram may not take the address of Email:SiteUrl ({Count} since the last such line)")]
    private partial void LogWithoutButton(int count);

    /// <summary>
    /// Logs that the gateway let no button into a message.
    /// </summary>
    /// <param name="count">How many such messages since the last line.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The notification gateway refused the button that opens the cabinet, before Telegram saw the message, so it goes without the button: Telegram:LinkHosts of the gateway does not name the host of Email:SiteUrl, or that address is not https ({Count} since the last such line)")]
    private partial void LogWithoutButtonByGateway(int count);
}
