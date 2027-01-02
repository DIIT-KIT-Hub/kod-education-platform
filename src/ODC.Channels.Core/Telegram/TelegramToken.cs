using System.Globalization;

namespace ODC.Channels.Core.Telegram;

/// <summary>
/// The form of a bot's token: its number, a colon and a key. The token is a part of every address of the Bot API, so nothing
/// that is not exactly one may be put there.
/// </summary>
public static class TelegramToken
{
    /// <summary>
    /// The most digits of a bot's number.
    /// </summary>
    public const int MaxNumberLength = 18;

    /// <summary>
    /// Whether a text has the form of a token.
    /// </summary>
    /// <param name="token">The text.</param>
    /// <returns>The result.</returns>
    public static bool IsValid(string token)
    {
        ArgumentNullException.ThrowIfNull(token);
        var parts = token.Split(':');
        return parts.Length == 2
            && parts[0].Length is > 0 and <= MaxNumberLength
            && parts[0].All(char.IsAsciiDigit)
            && parts[1].Length is >= 20 and <= 128
            && parts[1].All(static c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-');
    }

    /// <summary>
    /// The number of the bot: the part before the colon, which Telegram shows to everybody.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <returns>The number, or 0 when there is none.</returns>
    public static long NumberOf(string? token)
        => long.TryParse(token?.Split(':')[0], NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? id : 0;
}
