using System.Text;
using Microsoft.Extensions.Primitives;

namespace ODC.Platform.Infrastructure.Identity.DeviceBinding;

/// <summary>
/// The headers of Device Bound Session Credentials (W3C draft of 14 December 2026), written and read as structured fields
/// (RFC 9651). A value the browser sends is taken as a string in quotes, which the draft asks for, and bare, as Chrome's
/// guide shows it.
/// </summary>
public static class DeviceHeaders
{
    /// <summary>
    /// Offers a new sign-in the binding (an answer).
    /// </summary>
    public const string Registration = "Secure-Session-Registration";

    /// <summary>
    /// Carries the proof (a request of the browser itself).
    /// </summary>
    public const string Response = "Secure-Session-Response";

    /// <summary>
    /// Names the session a renewal is for. Its prefix <c>Sec-</c> keeps scripts from setting it, so a page makes no renewal.
    /// </summary>
    public const string SessionId = "Sec-Secure-Session-Id";

    /// <summary>
    /// Hands the browser the challenge its next proof answers (an answer).
    /// </summary>
    public const string Challenge = "Secure-Session-Challenge";

    /// <summary>
    /// Tells that the browser could not renew and sends the request without its access cookie.
    /// </summary>
    public const string Skipped = "Secure-Session-Skipped";

    /// <summary>
    /// The address that binds a sign-in.
    /// </summary>
    public const string RegistrationPath = "/api/v1/auth/session/binding";

    /// <summary>
    /// The address that renews a bound sign-in.
    /// </summary>
    public const string RefreshPath = "/api/v1/auth/session/renewal";

    /// <summary>
    /// Offers the binding in an answer.
    /// </summary>
    /// <param name="response">The answer.</param>
    /// <param name="challenge">The challenge of the registration.</param>
    public static void WriteRegistration(HttpResponse response, string challenge)
    {
        ArgumentNullException.ThrowIfNull(response);
        response.Headers[Registration] = $"(ES256 RS256);path={Quote(RegistrationPath)};challenge={Quote(challenge)}";
    }

    /// <summary>
    /// Hands the browser the challenge of its next renewal.
    /// </summary>
    /// <param name="response">The answer.</param>
    /// <param name="challenge">The challenge.</param>
    /// <param name="familyId">The sign-in.</param>
    public static void WriteChallenge(HttpResponse response, string challenge, Guid familyId)
    {
        ArgumentNullException.ThrowIfNull(response);
        response.Headers[Challenge] = $"{Quote(challenge)};id={Quote(SessionIdOf(familyId))}";
    }

    /// <summary>
    /// The identifier of a sign-in as the browser knows it.
    /// </summary>
    /// <param name="familyId">The sign-in.</param>
    /// <returns>The identifier.</returns>
    public static string SessionIdOf(Guid familyId) => familyId.ToString("D");

    /// <summary>
    /// Reads a header that holds one string.
    /// </summary>
    /// <param name="values">The values of the header.</param>
    /// <returns>The string, or <see langword="null"/> without exactly one.</returns>
    public static string? ReadString(StringValues values)
    {
        if (values is not [{ } value] || value.Trim(' ') is not { Length: > 0 } text || !text.All(static c => c is >= ' ' and <= '~'))
        {
            return null;
        }

        if (text[0] != '"')
        {
            // Bare: what a token or an identifier is made of, never a list, a parameter or a stray quote.
            return text.All(static c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.') ? text : null;
        }

        return Unquote(text);
    }

    /// <summary>
    /// Reads a string in quotes (RFC 9651 §4.2.5) with nothing after it.
    /// </summary>
    /// <param name="text">The text, which begins with a quote.</param>
    /// <returns>The string, or <see langword="null"/>.</returns>
    private static string? Unquote(string text)
    {
        var content = new StringBuilder(text.Length);
        var escaped = false;
        foreach (var (index, character) in text.Index().Skip(1))
        {
            if (escaped)
            {
                if (character is not ('"' or '\\'))
                {
                    return null;
                }

                content.Append(character);
                escaped = false;
            }
            else if (character == '"')
            {
                return index == text.Length - 1 ? content.ToString() : null;
            }
            else if (character == '\\')
            {
                escaped = true;
            }
            else
            {
                content.Append(character);
            }
        }

        return null;
    }

    /// <summary>
    /// Writes a string in quotes.
    /// </summary>
    /// <param name="value">The value, of printable ASCII.</param>
    /// <returns>The string.</returns>
    private static string Quote(string value)
        => $"\"{value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal)}\"";
}
