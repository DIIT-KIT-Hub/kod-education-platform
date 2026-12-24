using System.Buffers.Text;
using System.Text.Json;
using Microsoft.IdentityModel.Tokens;
using ODC.Modules.Identity.Auth.Sso.Domain;

namespace ODC.Modules.Identity.Auth.Sso.Services;

/// <summary>
/// Reads the JSON documents of a provider: its discovery document (OpenID Connect Discovery 1.0 §3) and its keys (RFC 7517).
/// </summary>
internal static class SsoDocuments
{
    /// <summary>
    /// The most keys read: a provider has a few.
    /// </summary>
    private const int MaxKeys = 64;

    /// <summary>
    /// The shortest RSA modulus accepted, in bytes (2048 bits).
    /// </summary>
    private const int ShortestModulus = 256;

    /// <summary>
    /// The longest RSA modulus accepted, in bytes: a check with a longer one costs too much.
    /// </summary>
    private const int LongestModulus = 1024;

    /// <summary>
    /// The length of a coordinate of P-256, in bytes.
    /// </summary>
    private const int Coordinate = 32;

    /// <summary>
    /// A document names nothing twice.
    /// </summary>
    private static readonly JsonDocumentOptions Strict = new() { AllowDuplicateProperties = false };

    /// <summary>
    /// The address of the discovery document of an issuer (OpenID Connect Discovery §4.1: its last slash goes first).
    /// </summary>
    /// <param name="issuer">The issuer.</param>
    /// <returns>The address.</returns>
    public static Uri DiscoveryOf(string issuer) => new(issuer.TrimEnd('/') + "/.well-known/openid-configuration", UriKind.Absolute);

    /// <summary>
    /// Reads one JSON object.
    /// </summary>
    /// <param name="bytes">The bytes.</param>
    /// <returns>The object, or <see langword="null"/> when they are none.</returns>
    public static JsonElement? ReadObject(byte[] bytes)
    {
        try
        {
            using var document = JsonDocument.Parse(bytes, Strict);
            return document.RootElement.ValueKind == JsonValueKind.Object ? document.RootElement.Clone() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Reads a text of an object.
    /// </summary>
    /// <param name="value">The object.</param>
    /// <param name="name">The name.</param>
    /// <returns>The text, or <see langword="null"/> when there is none.</returns>
    public static string? TextOf(JsonElement value, string name)
    {
        if (!value.TryGetProperty(name, out var found) || found.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        try
        {
            return found.GetString();
        }
        catch (InvalidOperationException)
        {
            // No valid Unicode.
            return null;
        }
    }

    /// <summary>
    /// Reads a discovery document, its keys not read yet. The document came over TLS from the issuer's own address and must
    /// name that very issuer (OpenID Connect Discovery §4.3); the endpoints it lists are the only ones ever called.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="issuer">The issuer asked.</param>
    /// <returns>What it tells, or <see langword="null"/> when it cannot be used.</returns>
    public static SsoMetadata? ReadDiscovery(JsonElement document, string issuer)
    {
        if (TextOf(document, "issuer") != issuer
            || ProviderAddress.Find(TextOf(document, "authorization_endpoint")) is not { } authorization
            || ProviderAddress.Find(TextOf(document, "token_endpoint")) is not { } token
            || ProviderAddress.Find(TextOf(document, "jwks_uri")) is not { } keys)
        {
            return null;
        }

        // Left out, the methods are client_secret_basic alone (OpenID Connect Discovery §3).
        var inBody = Lists(document, "token_endpoint_auth_methods_supported", "client_secret_post");
        var inHeader = !document.TryGetProperty("token_endpoint_auth_methods_supported", out _) || Lists(document, "token_endpoint_auth_methods_supported", "client_secret_basic");
        if (!inBody && !inHeader)
        {
            return null;
        }

        var namesIssuer = document.TryGetProperty("authorization_response_iss_parameter_supported", out var named) && named.ValueKind == JsonValueKind.True;
        return new SsoMetadata(issuer, authorization, token, keys, !inBody, namesIssuer, []);
    }

    /// <summary>
    /// Reads the keys of a provider; those the cabinet cannot use — of other kinds, for encryption, too short — are left out.
    /// </summary>
    /// <param name="document">The set of keys.</param>
    /// <returns>The keys.</returns>
    public static List<SsoKey> ReadKeys(JsonElement document)
    {
        var keys = new List<SsoKey>();
        if (!document.TryGetProperty("keys", out var listed) || listed.ValueKind != JsonValueKind.Array)
        {
            return keys;
        }

        foreach (var item in listed.EnumerateArray().Take(MaxKeys))
        {
            if (item.ValueKind == JsonValueKind.Object && ReadKey(item) is { } key)
            {
                keys.Add(key);
            }
        }

        return keys;
    }

    /// <summary>
    /// Reads one key.
    /// </summary>
    /// <param name="item">The key.</param>
    /// <returns>The key, or <see langword="null"/> when the cabinet cannot use it.</returns>
    private static SsoKey? ReadKey(JsonElement item)
    {
        if (item.TryGetProperty("use", out _) && TextOf(item, "use") != "sig")
        {
            return null;
        }

        var id = TextOf(item, "kid");
        var algorithm = TextOf(item, "alg");
        if (TextOf(item, "kty") == "RSA" && TextOf(item, "n") is { } modulus && TextOf(item, "e") is { } exponent)
        {
            return LengthOf(modulus) is >= ShortestModulus and <= LongestModulus && LengthOf(exponent) is > 0 and <= 8
                ? new SsoKey(id, algorithm, IsRsa: true, new JsonWebKey { Kty = JsonWebAlgorithmsKeyTypes.RSA, N = modulus, E = exponent })
                : null;
        }

        if (TextOf(item, "kty") == "EC" && TextOf(item, "crv") == JsonWebKeyECTypes.P256 && TextOf(item, "x") is { } x && TextOf(item, "y") is { } y)
        {
            return LengthOf(x) == Coordinate && LengthOf(y) == Coordinate
                ? new SsoKey(id, algorithm, IsRsa: false, new JsonWebKey { Kty = JsonWebAlgorithmsKeyTypes.EllipticCurve, Crv = JsonWebKeyECTypes.P256, X = x, Y = y })
                : null;
        }

        return null;
    }

    /// <summary>
    /// The bytes a base64url text holds.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>Their number; 0 when it is no base64url.</returns>
    private static int LengthOf(string text) => Base64Url.IsValid(text, out var length) ? length : 0;

    /// <summary>
    /// Whether a list of a document holds a text.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="name">The list.</param>
    /// <param name="value">The text.</param>
    /// <returns>The result.</returns>
    private static bool Lists(JsonElement document, string name, string value)
        => document.TryGetProperty(name, out var list)
            && list.ValueKind == JsonValueKind.Array
            && list.EnumerateArray().Any(item => item.ValueKind == JsonValueKind.String && item.ValueEquals(value));
}
