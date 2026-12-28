using System.Buffers.Text;
using System.Text;
using System.Text.Json;

namespace ODC.Platform.Infrastructure.Identity.DeviceBinding;

/// <summary>
/// A proof that the browser holds the key of a device: a compact JWS (RFC 7515) of the type <c>dbsc+jwt</c> whose <c>jti</c>
/// is a challenge of the server. It is read strictly — three parts, each in the only base64url spelling of its bytes, a
/// header and a payload of one JSON object with every name once, no critical extension, ES256 or RS256 and nothing else —
/// and nothing of it is trusted before <see cref="IsSignedBy"/>.
/// </summary>
public sealed class DeviceProof
{
    /// <summary>
    /// The longest proof read: one with an RSA key of 4096 bits takes some 2.5 KB.
    /// </summary>
    public const int MaxLength = 8192;

    /// <summary>
    /// The type of a proof (<c>typ</c>), so no other token of anybody's passes for one (RFC 8725 §3.11).
    /// </summary>
    private const string TokenType = "dbsc+jwt";

    /// <summary>
    /// JSON with every name once.
    /// </summary>
    private static readonly JsonDocumentOptions Strict = new() { AllowDuplicateProperties = false, MaxDepth = 8 };

    /// <summary>
    /// What the signature covers: the header and the payload as they were sent.
    /// </summary>
    private readonly byte[] _signed;

    /// <summary>
    /// The signature.
    /// </summary>
    private readonly byte[] _signature;

    /// <summary>
    /// Initializes a new instance of the <see cref="DeviceProof"/> class.
    /// </summary>
    /// <param name="algorithm">The algorithm it names.</param>
    /// <param name="challenge">The challenge it answers.</param>
    /// <param name="audience">The audience, if it names one.</param>
    /// <param name="key">The key it carries, if any.</param>
    /// <param name="signed">What the signature covers.</param>
    /// <param name="signature">The signature.</param>
    private DeviceProof(DeviceKeyAlgorithm algorithm, string challenge, string? audience, DeviceKey? key, byte[] signed, byte[] signature)
    {
        Algorithm = algorithm;
        Challenge = challenge;
        Audience = audience;
        Key = key;
        _signed = signed;
        _signature = signature;
    }

    /// <summary>
    /// Gets the algorithm it names.
    /// </summary>
    public DeviceKeyAlgorithm Algorithm { get; }

    /// <summary>
    /// Gets the challenge it answers (<c>jti</c>).
    /// </summary>
    public string Challenge { get; }

    /// <summary>
    /// Gets the audience (<c>aud</c>), if it names one as a text.
    /// </summary>
    public string? Audience { get; }

    /// <summary>
    /// Gets the public key it carries: only a registration does.
    /// </summary>
    public DeviceKey? Key { get; }

    /// <summary>
    /// Reads a proof. The key is looked for where the W3C draft puts it, the header's <c>jwk</c>, then where its example and
    /// earlier browsers do: the payload's <c>jwk</c> and <c>key</c>.
    /// </summary>
    /// <param name="value">The proof as the browser sent it.</param>
    /// <returns>The proof, nothing of it verified yet, or <see langword="null"/> when it is none.</returns>
    public static DeviceProof? Read(string? value)
    {
        if (value is not { Length: > 0 and <= MaxLength } || value.Split('.') is not [var head, var body, var tail]
            || Decode(tail) is not { Length: > 0 } signature)
        {
            return null;
        }

        using var header = ReadObject(head);
        using var payload = ReadObject(body);
        if (header is null || payload is null)
        {
            return null;
        }

        try
        {
            return Read(header.RootElement, payload.RootElement, Encoding.ASCII.GetBytes($"{head}.{body}"), signature);
        }
        catch (InvalidOperationException)
        {
            // A text or a name with an escape that stands for no Unicode text (a lone surrogate, "\ud800") is valid JSON to
            // the parser and cannot be read as a text (review R1-D05: the request was answered 500): it is no proof.
            return null;
        }
    }

    /// <summary>
    /// Whether the proof was signed with a key, by that key's own algorithm.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <returns>The result.</returns>
    public bool IsSignedBy(DeviceKey key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return key.Algorithm == Algorithm && key.Verify(_signed, _signature);
    }

    /// <summary>
    /// Whether the proof was made for this site. The draft does not require an audience: one that is left out, or that is no
    /// address of the web, says nothing.
    /// </summary>
    /// <param name="host">The host of the request.</param>
    /// <returns><see langword="false"/> when it names another host.</returns>
    public bool IsMeantFor(string host)
        => !Uri.TryCreate(Audience, UriKind.Absolute, out var audience)
            || (audience.Scheme != Uri.UriSchemeHttps && audience.Scheme != Uri.UriSchemeHttp)
            || string.Equals(audience.Host, host, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Reads a proof from its two objects.
    /// </summary>
    /// <param name="header">The header.</param>
    /// <param name="payload">The payload.</param>
    /// <param name="signed">What the signature covers.</param>
    /// <param name="signature">The signature.</param>
    /// <returns>The proof, or <see langword="null"/> when it is none.</returns>
    /// <exception cref="InvalidOperationException">A text or a name of it is no Unicode text.</exception>
    private static DeviceProof? Read(JsonElement header, JsonElement payload, byte[] signed, byte[] signature)
    {
        if (header.TryGetProperty("crit", out _)
            || !string.Equals(ReadText(header, "typ"), TokenType, StringComparison.OrdinalIgnoreCase)
            || AlgorithmOf(ReadText(header, "alg")) is not { } algorithm
            || ReadText(payload, "jti") is not { Length: > 0 } challenge)
        {
            return null;
        }

        var jwk = FindKey(header, payload);
        var key = jwk is { } carried ? DeviceKey.FromJwk(carried, algorithm) : null;
        if (jwk is not null && key is null)
        {
            return null;
        }

        return new DeviceProof(algorithm, challenge, ReadText(payload, "aud"), key, signed, signature);
    }

    /// <summary>
    /// The algorithm a name stands for; <c>none</c> and every other one stand for nothing.
    /// </summary>
    /// <param name="name">The name (<c>alg</c>).</param>
    /// <returns>The algorithm, or <see langword="null"/>.</returns>
    private static DeviceKeyAlgorithm? AlgorithmOf(string? name) => name switch
    {
        "ES256" => DeviceKeyAlgorithm.Es256,
        "RS256" => DeviceKeyAlgorithm.Rs256,
        _ => null,
    };

    /// <summary>
    /// Finds the key a proof carries.
    /// </summary>
    /// <param name="header">The header.</param>
    /// <param name="payload">The payload.</param>
    /// <returns>The JWK, or <see langword="null"/>.</returns>
    private static JsonElement? FindKey(JsonElement header, JsonElement payload)
    {
        if (header.TryGetProperty("jwk", out var key) || payload.TryGetProperty("jwk", out key) || payload.TryGetProperty("key", out key))
        {
            return key;
        }

        return null;
    }

    /// <summary>
    /// Reads a text member.
    /// </summary>
    /// <param name="value">The object.</param>
    /// <param name="name">The member.</param>
    /// <returns>The text, or <see langword="null"/>.</returns>
    private static string? ReadText(JsonElement value, string name)
        => value.TryGetProperty(name, out var member) && member.ValueKind == JsonValueKind.String ? member.GetString() : null;

    /// <summary>
    /// Reads a part that is one JSON object.
    /// </summary>
    /// <param name="part">The part.</param>
    /// <returns>The object, which the caller disposes, or <see langword="null"/>.</returns>
    private static JsonDocument? ReadObject(string part)
    {
        if (Decode(part) is not { } bytes)
        {
            return null;
        }

        try
        {
            var document = JsonDocument.Parse(bytes, Strict);
            if (document.RootElement.ValueKind == JsonValueKind.Object)
            {
                return document;
            }

            document.Dispose();
            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Decodes a part written in the only base64url form of its bytes.
    /// </summary>
    /// <param name="part">The part.</param>
    /// <returns>The bytes, or <see langword="null"/>.</returns>
    private static byte[]? Decode(string part)
    {
        try
        {
            var bytes = Base64Url.DecodeFromChars(part);
            return string.Equals(Base64Url.EncodeToString(bytes), part, StringComparison.Ordinal) ? bytes : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }
}
