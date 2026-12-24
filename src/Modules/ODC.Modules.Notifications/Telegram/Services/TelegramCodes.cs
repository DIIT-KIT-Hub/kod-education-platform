using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace ODC.Modules.Notifications.Telegram.Services;

/// <summary>
/// The one-time codes that link a chat. A deep link of Telegram carries at most 64 letters, digits, <c>_</c> and <c>-</c>, so
/// the code is a random number the database knows only by its hash, not an encrypted token that names the account.
/// </summary>
internal static class TelegramCodes
{
    /// <summary>
    /// How long a code works.
    /// </summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);

    /// <summary>
    /// The length of a code: 32 bytes in base64url.
    /// </summary>
    private const int Length = 43;

    /// <summary>
    /// Makes a code.
    /// </summary>
    /// <returns>The code and its hash.</returns>
    public static (string Code, string Hash) Create()
    {
        var code = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
        return (code, HashOf(code));
    }

    /// <summary>
    /// Whether a text has the form of a code; nothing else is looked for in the database.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The result.</returns>
    public static bool IsCode(string text) => text.Length == Length && text.All(static c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-');

    /// <summary>
    /// The hash a code is kept as: the code is random enough for a plain one.
    /// </summary>
    /// <param name="code">The code.</param>
    /// <returns>The SHA-256 in base64url.</returns>
    public static string HashOf(string code) => Base64Url.EncodeToString(SHA256.HashData(Encoding.ASCII.GetBytes(code)));
}
