using System.ComponentModel.DataAnnotations;
using ODC.Channels.Core.Telegram;

namespace ODC.Modules.Notifications.Telegram.Options;

/// <summary>
/// The bot of the cabinet in Telegram (section <c>Notifications:Telegram</c>). Without its name and either its token or its
/// number the channel is off and the server never contacts Telegram.
/// </summary>
public sealed class TelegramOptions : IValidatableObject
{
    /// <summary>
    /// The configuration section name.
    /// </summary>
    public const string SectionName = "Notifications:Telegram";

    /// <summary>
    /// Gets or sets the token of the bot, a secret: whoever holds it is the bot. Never logged and never answered. A cabinet with
    /// a notification gateway has none: the gateway alone holds it.
    /// </summary>
    public string? BotToken { get; set; }

    /// <summary>
    /// Gets or sets the user name of the bot, without <c>@</c>.
    /// </summary>
    public string? BotName { get; set; }

    /// <summary>
    /// Gets or sets the number of the bot: the part of the token before the colon, which Telegram shows to everybody. It is set
    /// only where there is no token to read it from.
    /// </summary>
    public long BotId
    {
        get => field != 0 ? field : TelegramToken.NumberOf(BotToken);
        set;
    }

    /// <summary>
    /// Gets a value indicating whether the channel is configured.
    /// </summary>
    public bool IsEnabled => !string.IsNullOrWhiteSpace(BotName) && BotId > 0;

    /// <inheritdoc />
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        var hasToken = !string.IsNullOrWhiteSpace(BotToken);
        if ((hasToken || BotId != 0) != !string.IsNullOrWhiteSpace(BotName))
        {
            yield return new ValidationResult("Notifications:Telegram needs BotName with BotToken (or, with a notification gateway, with BotId), or none of them.", [nameof(BotToken), nameof(BotId), nameof(BotName)]);
        }

        if (BotId < 0 || (hasToken && BotId != TelegramToken.NumberOf(BotToken)))
        {
            yield return new ValidationResult("Notifications:Telegram:BotId is the number of the bot, the digits before the colon of its token; beside BotToken it is not needed.", [nameof(BotId)]);
        }

        // The message never repeats the value: it is a secret even when it is mistyped.
        if (!string.IsNullOrWhiteSpace(BotToken) && !TelegramToken.IsValid(BotToken))
        {
            yield return new ValidationResult("Notifications:Telegram:BotToken is not a token of BotFather (a number, a colon and a key).", [nameof(BotToken)]);
        }

        if (!string.IsNullOrWhiteSpace(BotName) && !(BotName.Length is >= 5 and <= 32 && BotName.All(static c => char.IsAsciiLetterOrDigit(c) || c == '_')))
        {
            yield return new ValidationResult("Notifications:Telegram:BotName is the user name of the bot without @.", [nameof(BotName)]);
        }
    }
}
