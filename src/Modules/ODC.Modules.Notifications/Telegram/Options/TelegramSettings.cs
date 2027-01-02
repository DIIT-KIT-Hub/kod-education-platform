using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Gateway;
using ODC.Platform.Modules;

namespace ODC.Modules.Notifications.Telegram.Options;

/// <summary>
/// The check of the two ways to Telegram at the start: a process has the token of the bot or the address of the notification
/// gateway, never both, and whoever reads the commands and sends the messages has one of them.
/// </summary>
/// <param name="gateway">The gateway.</param>
/// <param name="role">What this process does; everything when nobody says.</param>
internal sealed class TelegramSettings(IOptions<GatewayOptions> gateway, IProcessRole? role = null) : IValidateOptions<TelegramOptions>
{
    /// <inheritdoc />
    public ValidateOptionsResult Validate(string? name, TelegramOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var hasToken = !string.IsNullOrWhiteSpace(options.BotToken);
        if (gateway.Value.IsConfigured)
        {
            if (hasToken)
            {
                return ValidateOptionsResult.Fail("Gateway:Url and Notifications:Telegram:BotToken are two ways to Telegram: with the gateway the token belongs to it alone (Telegram:BotTokenPath there). Remove one of them.");
            }

            return options.IsEnabled
                ? ValidateOptionsResult.Success
                : ValidateOptionsResult.Fail("Gateway:Url needs Notifications:Telegram:BotName and Notifications:Telegram:BotId (the number before the colon of the token): this process has no token to read the number from.");
        }

        return options.IsEnabled && !hasToken && role?.RunsBackgroundWork != false
            ? ValidateOptionsResult.Fail("Notifications:Telegram:BotId names a bot this process cannot reach: it sends the messages, so it needs Gateway:Url or Notifications:Telegram:BotToken.")
            : ValidateOptionsResult.Success;
    }
}
