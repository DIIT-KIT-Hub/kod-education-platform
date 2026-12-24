using System.ComponentModel.DataAnnotations;
using System.Globalization;

namespace ODC.Modules.Notifications.Telegram.Options;

/// <summary>
/// The bot of the cabinet in Telegram (section <c>Notifications:Telegram</c>). Without both settings the channel is off and
/// the server never contacts Telegram.
/// </summary>
public sealed class TelegramOptions : IValidatableObject
{
    /// <summary>
    /// The configuration section name.
    /// </summary>
    public const string SectionName = "Notifications:Telegram";

    /// <summary>
    /// Gets or sets the token of the bot, a secret: whoever holds it is the bot. Never logged and never answered.
    /// </summary>
    public string? BotToken { get; set; }

    /// <summary>
    /// Gets or sets the user name of the bot, without <c>@</c>.
    /// </summary>
    public string? BotName { get; set; }

    /// <summary>
    /// Gets a value indicating whether the channel is configured.
    /// </summary>
    public bool IsEnabled => !string.IsNullOrWhiteSpace(BotToken) && !string.IsNullOrWhiteSpace(BotName);

    /// <summary>
    /// Gets the number of the bot: the part of the token before the colon, which Telegram shows to everybody.
    /// </summary>
    public long BotId => long.TryParse(BotToken?.Split(':')[0], NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? id : 0;

    /// <inheritdoc />
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (string.IsNullOrWhiteSpace(BotToken) != string.IsNullOrWhiteSpace(BotName))
        {
            yield return new ValidationResult("Notifications:Telegram needs both BotToken and BotName, or neither.", [nameof(BotToken), nameof(BotName)]);
        }

        // The message never repeats the value: it is a secret even when it is mistyped.
        if (!string.IsNullOrWhiteSpace(BotToken) && !IsToken(BotToken))
        {
            yield return new ValidationResult("Notifications:Telegram:BotToken is not a token of BotFather (a number, a colon and a key).", [nameof(BotToken)]);
        }

        if (!string.IsNullOrWhiteSpace(BotName) && !(BotName.Length is >= 5 and <= 32 && BotName.All(static c => char.IsAsciiLetterOrDigit(c) || c == '_')))
        {
            yield return new ValidationResult("Notifications:Telegram:BotName is the user name of the bot without @.", [nameof(BotName)]);
        }
    }

    /// <summary>
    /// Whether a text has the form of a token, so nothing else gets into the address of a request.
    /// </summary>
    /// <param name="token">The text.</param>
    /// <returns>The result.</returns>
    private static bool IsToken(string token)
    {
        var parts = token.Split(':');
        return parts.Length == 2
            && parts[0].Length is > 0 and <= 18
            && parts[0].All(char.IsAsciiDigit)
            && parts[1].Length is >= 20 and <= 128
            && parts[1].All(static c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-');
    }
}
