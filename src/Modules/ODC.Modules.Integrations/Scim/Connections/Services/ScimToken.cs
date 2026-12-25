using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using ODC.Platform.Security;

namespace ODC.Modules.Integrations.Scim.Connections.Services;

/// <summary>
/// The text of a connection's token: <c>odc_scim_&lt;connection, 32 hexadecimal digits&gt;_&lt;secret, 256 random bits as
/// base64url&gt;</c>.
/// </summary>
internal static class ScimToken
{
    /// <summary>The digits of the identifier.</summary>
    private const int IdLength = 32;

    /// <summary>The characters of the secret.</summary>
    private const int SecretLength = 43;

    /// <summary>The digits of the identifier the lists show.</summary>
    private const int ShownDigits = 8;

    /// <summary>
    /// Makes a new token.
    /// </summary>
    /// <param name="id">The connection.</param>
    /// <returns>The token and the hash of its secret.</returns>
    public static (string Token, byte[] SecretHash) Create(Guid id)
    {
        var secret = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
        return ($"{ScimDefaults.TokenPrefix}{id:N}_{secret}", Hash(secret));
    }

    /// <summary>
    /// Reads a token a client sent. Nothing but the exact form is a token.
    /// </summary>
    /// <param name="token">The text.</param>
    /// <returns>The connection and the hash of the secret, or <see langword="null"/>.</returns>
    public static (Guid Id, byte[] SecretHash)? Read(string? token)
    {
        var separator = ScimDefaults.TokenPrefix.Length + IdLength;
        if (token is null
            || token.Length != separator + 1 + SecretLength
            || !token.StartsWith(ScimDefaults.TokenPrefix, StringComparison.Ordinal)
            || token[separator] != '_'
            || !Guid.TryParseExact(token.AsSpan(ScimDefaults.TokenPrefix.Length, IdLength), "N", out var id))
        {
            return null;
        }

        var secret = token[(separator + 1)..];
        return secret.All(static c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_') ? (id, Hash(secret)) : null;
    }

    /// <summary>
    /// The first characters of a token: what the lists show, so an administrator tells it from the others.
    /// </summary>
    /// <param name="id">The connection.</param>
    /// <returns>The beginning.</returns>
    public static string ShowBeginning(Guid id) => $"{ScimDefaults.TokenPrefix}{id.ToString("N")[..ShownDigits]}";

    /// <summary>
    /// Hashes a secret.
    /// </summary>
    /// <param name="secret">The secret.</param>
    /// <returns>Its SHA-256.</returns>
    private static byte[] Hash(string secret) => SHA256.HashData(Encoding.ASCII.GetBytes(secret));
}
