using System.Buffers.Text;
using System.Text.Json;
using Microsoft.IdentityModel.Tokens;

namespace ODC.Platform.Infrastructure.Identity.Tokens;

/// <summary>
/// The strict reading of a token's form before the library checks its signature, for what the library lets pass: a token is
/// a signed compact JWS and nothing else (RFC 7515 §3.1, §5.2) — three parts that are the only base64url spelling of their
/// bytes (no padding, white space or stray bits), a header and a payload of one JSON object each with every name once and
/// nothing after it (RFC 7515 §4, §10.12; RFC 7519 §4), a <c>kid</c> that names the key, and no <c>crit</c>: the cabinet
/// knows no extension, so one marked critical refuses the token (RFC 7515 §4.1.11).
/// </summary>
internal static class JwtCompactForm
{
    /// <summary>
    /// JSON with every name once.
    /// </summary>
    private static readonly JsonDocumentOptions Strict = new() { AllowDuplicateProperties = false };

    /// <summary>
    /// Reads a token's parts.
    /// </summary>
    /// <param name="token">The token as it was received.</param>
    /// <returns>The payload (nothing of it is verified yet; the caller disposes it).</returns>
    /// <exception cref="SecurityTokenException">The token has another form.</exception>
    public static JsonDocument ReadPayload(string token)
    {
        var parts = token.Split('.');
        if (parts.Length != 3)
        {
            throw new SecurityTokenException("The token is not a signed compact JWS of three parts.");
        }

        using (var header = ReadObject(parts[0]))
        {
            if (header.RootElement.TryGetProperty("crit", out _))
            {
                throw new SecurityTokenException("The token names critical extensions, and none is understood.");
            }

            if (!header.RootElement.TryGetProperty("kid", out var kid) || kid.ValueKind != JsonValueKind.String || kid.GetString() is not { Length: > 0 })
            {
                throw new SecurityTokenSignatureKeyNotFoundException("The token does not name its key.");
            }
        }

        if (Decode(parts[2]).Length == 0)
        {
            throw new SecurityTokenInvalidSignatureException("The token is not signed.");
        }

        return ReadObject(parts[1]);
    }

    /// <summary>
    /// Reads a part that is one JSON object.
    /// </summary>
    /// <param name="part">The part.</param>
    /// <returns>The object.</returns>
    private static JsonDocument ReadObject(string part)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(Decode(part), Strict);
        }
        catch (JsonException exception)
        {
            throw new SecurityTokenException("A part of the token is not one JSON value with every name once.", exception);
        }

        if (document.RootElement.ValueKind == JsonValueKind.Object)
        {
            return document;
        }

        document.Dispose();
        throw new SecurityTokenException("A part of the token is not a JSON object.");
    }

    /// <summary>
    /// Decodes a part written in the only base64url form of its bytes.
    /// </summary>
    /// <param name="part">The part.</param>
    /// <returns>The bytes.</returns>
    private static byte[] Decode(string part)
    {
        byte[] bytes;
        try
        {
            bytes = Base64Url.DecodeFromChars(part);
        }
        catch (FormatException exception)
        {
            throw new SecurityTokenException("A part of the token is not base64url.", exception);
        }

        // Another spelling of the same bytes (padding, white space, stray bits) would be the same token under another text.
        return string.Equals(Base64Url.EncodeToString(bytes), part, StringComparison.Ordinal)
            ? bytes
            : throw new SecurityTokenException("A part of the token is not the base64url form of its bytes.");
    }
}
