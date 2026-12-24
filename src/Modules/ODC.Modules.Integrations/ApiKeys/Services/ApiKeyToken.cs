using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using ODC.Platform.Security;

namespace ODC.Modules.Integrations.ApiKeys.Services;

/// <summary>
/// The text of an API key: <c>odc_pat_&lt;identifier, 32 hexadecimal digits&gt;_&lt;secret, 256 random bits as base64url&gt;</c>.
/// </summary>
internal static class ApiKeyToken
{
    /// <summary>The length of the identifier's digits.</summary>
    private const int IdLength = 32;

    /// <summary>The length of the secret: 32 bytes as base64url without padding.</summary>
    private const int SecretLength = 43;

    /// <summary>How many digits of the identifier the lists show.</summary>
    private const int ShownDigits = 8;

    /// <summary>
    /// Makes a new key.
    /// </summary>
    /// <param name="id">The identifier of the key.</param>
    /// <returns>The key, shown once, and the SHA-256 of its secret, which is kept.</returns>
    public static (string Token, byte[] SecretHash) Create(Guid id)
    {
        var secret = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
        return ($"{ApiKeyDefaults.TokenPrefix}{id:N}_{secret}", Hash(secret));
    }

    /// <summary>
    /// Reads a key a client sent. Nothing but the exact form is a key.
    /// </summary>
    /// <param name="token">The text.</param>
    /// <returns>The identifier and the SHA-256 of the secret, or <see langword="null"/> for any other text.</returns>
    public static (Guid Id, byte[] SecretHash)? Read(string? token)
    {
        var separator = ApiKeyDefaults.TokenPrefix.Length + IdLength;
        if (token is null
            || token.Length != separator + 1 + SecretLength
            || !token.StartsWith(ApiKeyDefaults.TokenPrefix, StringComparison.Ordinal)
            || token[separator] != '_'
            || !Guid.TryParseExact(token.AsSpan(ApiKeyDefaults.TokenPrefix.Length, IdLength), "N", out var id))
        {
            return null;
        }

        var secret = token[(separator + 1)..];
        return secret.All(static c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_') ? (id, Hash(secret)) : null;
    }

    /// <summary>
    /// The first characters of a key: what the lists show, so its owner tells it from the others.
    /// </summary>
    /// <param name="id">The identifier of the key.</param>
    /// <returns>The text.</returns>
    public static string ShowBeginning(Guid id) => $"{ApiKeyDefaults.TokenPrefix}{id.ToString("N")[..ShownDigits]}";

    /// <summary>
    /// Hashes a secret.
    /// </summary>
    /// <param name="secret">The secret.</param>
    /// <returns>The SHA-256.</returns>
    private static byte[] Hash(string secret) => SHA256.HashData(Encoding.ASCII.GetBytes(secret));
}
