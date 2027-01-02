using System.ComponentModel.DataAnnotations;
using ODC.Channels.Core.Telegram;

namespace ODC.Gateway.Telegram;

/// <summary>
/// Reads the token of the bot from its file. It is kept in memory alone, and no message ever repeats it.
/// </summary>
internal static class BotToken
{
    /// <summary>
    /// The longest file read: a token is shorter.
    /// </summary>
    private const int MaxLength = 1024;

    /// <summary>
    /// Reads the token.
    /// </summary>
    /// <param name="path">The file.</param>
    /// <returns>The token.</returns>
    /// <exception cref="ValidationException">The file holds something else.</exception>
    public static string Read(string path)
    {
        using var file = new StreamReader(path);
        var buffer = new char[MaxLength];
        var token = new string(buffer, 0, file.ReadBlock(buffer)).Trim();
        return TelegramToken.IsValid(token)
            ? token
            : throw new ValidationException("The file of Telegram:BotTokenPath holds no token of BotFather (a number, a colon and a key).");
    }
}
