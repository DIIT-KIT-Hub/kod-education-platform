using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using ODC.Modules.Identity.Auth.Sso.Domain;
using ODC.Platform.Shared.Text;

namespace ODC.Modules.Identity.Auth.Sso.Services;

/// <summary>
/// Checks the token a provider proves a person with (OpenID Connect Core 1.0 §3.1.3.7). Every point of that section, in its
/// order:
/// <list type="number">
/// <item><description>encryption: none is agreed on, so a token of other than three parts is refused;</description></item>
/// <item><description><c>iss</c> is the provider's issuer, character by character;</description></item>
/// <item><description><c>aud</c> holds the cabinet's client identifier and no other audience: the cabinet trusts none;</description></item>
/// <item><description>so a token of several audiences is refused, whatever its <c>azp</c> says;</description></item>
/// <item><description><c>azp</c>, when it is there, is the cabinet's client identifier;</description></item>
/// <item><description>the signature is checked though the token came over TLS, with a key of the provider's own set;</description></item>
/// <item><description><c>alg</c> is RS256, PS256 or ES256, one the key makes: never <c>none</c>, never an HMAC, for which a public
/// key would be the secret;</description></item>
/// <item><description>MAC algorithms: none is accepted;</description></item>
/// <item><description><c>exp</c> has not passed (<see cref="ClockSkew"/>);</description></item>
/// <item><description><c>iat</c> is there and not in the future; the token itself is bound to this sign-in by its nonce and its code;</description></item>
/// <item><description><c>nonce</c> is the one of this browser's request;</description></item>
/// <item><description><c>acr</c> is not asked for: the second factor is the cabinet's own;</description></item>
/// <item><description><c>auth_time</c> is not asked for either.</description></item>
/// </list>
/// Beyond the section: <c>sub</c> is there, and the address is there, proved (<c>email_verified</c> is <c>true</c>) and of a
/// domain given to the provider.
/// </summary>
/// <param name="directory">The keys of the providers.</param>
/// <param name="time">The clock.</param>
internal sealed class SsoTokens(SsoDirectory directory, TimeProvider time)
{
    /// <summary>
    /// The longest token.
    /// </summary>
    public const int MaxLength = 64 * 1024;

    /// <summary>
    /// The longest identifier of a person (OpenID Connect Core §2).
    /// </summary>
    public const int SubjectMaxLength = 255;

    /// <summary>
    /// How far the clocks of the provider and the cabinet may differ.
    /// </summary>
    public static readonly TimeSpan ClockSkew = TimeSpan.FromSeconds(60);

    /// <summary>
    /// The issuer of Google, which also proves addresses of domains it does not run (<see cref="IsProvedByGoogle"/>).
    /// </summary>
    private const string Google = "https://accounts.google.com";

    /// <summary>
    /// Checks signatures.
    /// </summary>
    private readonly JsonWebTokenHandler _handler = new() { MaximumTokenSizeInBytes = MaxLength };

    /// <summary>
    /// Checks a token.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <param name="provider">The provider.</param>
    /// <param name="metadata">Its metadata.</param>
    /// <param name="nonce">The nonce of the sign-in.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whom it proves, or why it was refused.</returns>
    public async Task<SsoTokenCheck> CheckAsync(string token, IdentityProvider provider, SsoMetadata metadata, string nonce, CancellationToken cancellationToken)
    {
        var parts = token.Length > MaxLength ? [] : token.Split('.');
        if (parts.Length != 3 || Read(parts[0]) is not { } header || Read(parts[1]) is not { } claims || Decode(parts[2]) is not { Length: > 0 })
        {
            return Refused("form");
        }

        if (header.TryGetProperty("crit", out _) || SsoDocuments.TextOf(header, "alg") is not { } algorithm || !IsAccepted(algorithm))
        {
            return Refused("alg");
        }

        // An access token of the same provider is no proof of a person.
        if (header.TryGetProperty("typ", out _) && !string.Equals(SsoDocuments.TextOf(header, "typ"), "JWT", StringComparison.OrdinalIgnoreCase))
        {
            return Refused("typ");
        }

        if (await FindKeyAsync(header, algorithm, metadata, cancellationToken) is not { } key)
        {
            return Refused("kid");
        }

        if (!await IsSignedAsync(token, algorithm, key, provider))
        {
            return Refused("signature");
        }

        return FindProblem(claims, provider, nonce) is { } problem ? Refused(problem) : ReadIdentity(claims, provider);
    }

    /// <summary>
    /// The outcome of a refused token.
    /// </summary>
    /// <param name="problem">Why.</param>
    /// <returns>The outcome.</returns>
    private static SsoTokenCheck Refused(string problem) => new(null, problem);

    /// <summary>
    /// Whether the cabinet accepts an algorithm.
    /// </summary>
    /// <param name="algorithm">The algorithm.</param>
    /// <returns>The result.</returns>
    private static bool IsAccepted(string algorithm)
        => algorithm is SecurityAlgorithms.RsaSha256 or SecurityAlgorithms.RsaSsaPssSha256 or SecurityAlgorithms.EcdsaSha256;

    /// <summary>
    /// Finds the key a token names among the provider's: by its exact identifier; a token without one only when the provider
    /// has a single key for the algorithm.
    /// </summary>
    /// <param name="header">The header.</param>
    /// <param name="algorithm">The algorithm.</param>
    /// <param name="metadata">The metadata.</param>
    /// <returns>The key, or <see langword="null"/>.</returns>
    private static SecurityKey? KeyOf(JsonElement header, string algorithm, SsoMetadata metadata)
    {
        var named = header.TryGetProperty("kid", out _);
        var id = SsoDocuments.TextOf(header, "kid");
        var fitting = metadata.Keys.Where(k => k.Makes(algorithm) && (!named || (id is not null && k.Id == id))).Take(2).ToList();
        return fitting.Count == 1 ? fitting[0].Key : null;
    }

    /// <summary>
    /// Decodes a part written in the only base64url form of its bytes.
    /// </summary>
    /// <param name="part">The part.</param>
    /// <returns>The bytes, or <see langword="null"/>.</returns>
    private static byte[]? Decode(string part)
    {
        if (!Base64Url.IsValid(part))
        {
            return null;
        }

        var bytes = Base64Url.DecodeFromChars(part);
        return string.Equals(Base64Url.EncodeToString(bytes), part, StringComparison.Ordinal) ? bytes : null;
    }

    /// <summary>
    /// Reads a part that is one JSON object naming nothing twice.
    /// </summary>
    /// <param name="part">The part.</param>
    /// <returns>The object, or <see langword="null"/>.</returns>
    private static JsonElement? Read(string part) => Decode(part) is { } bytes ? SsoDocuments.ReadObject(bytes) : null;

    /// <summary>
    /// Reads a moment of a token (seconds since 1970).
    /// </summary>
    /// <param name="claims">The claims.</param>
    /// <param name="name">The claim.</param>
    /// <returns>The seconds, or <see langword="null"/> without a number.</returns>
    private static double? MomentOf(JsonElement claims, string name)
        => claims.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var seconds) && double.IsFinite(seconds) ? seconds : null;

    /// <summary>
    /// The audiences of a token.
    /// </summary>
    /// <param name="claims">The claims.</param>
    /// <returns>The audiences; none when a value is no text.</returns>
    private static List<string> AudiencesOf(JsonElement claims)
    {
        if (SsoDocuments.TextOf(claims, "aud") is { } single)
        {
            return [single];
        }

        if (!claims.TryGetProperty("aud", out var list) || list.ValueKind != JsonValueKind.Array || list.EnumerateArray().Any(static a => a.ValueKind != JsonValueKind.String))
        {
            return [];
        }

        return list.EnumerateArray().Select(static a => a.GetString() ?? string.Empty).ToList();
    }

    /// <summary>
    /// Whether Google itself answers for an address. Anybody may open a Google account with an address of any domain, and
    /// <c>email_verified</c> then tells only that the mailbox was theirs once; the mailboxes Google runs are those of
    /// <c>gmail.com</c> and of a Workspace, whose people's tokens name it (<c>hd</c>).
    /// </summary>
    /// <param name="claims">The claims.</param>
    /// <param name="provider">The provider.</param>
    /// <param name="email">The address.</param>
    /// <returns>The result; always <see langword="true"/> for another provider.</returns>
    private static bool IsProvedByGoogle(JsonElement claims, IdentityProvider provider, string email)
        => provider.Issuer != Google || IdentityProviderDomain.Of(email) == "gmail.com" || SsoDocuments.TextOf(claims, "hd") is { Length: > 0 };

    /// <summary>
    /// Reads whom the checked token names.
    /// </summary>
    /// <param name="claims">The claims.</param>
    /// <param name="provider">The provider.</param>
    /// <returns>The person, or why the token does not prove one.</returns>
    private static SsoTokenCheck ReadIdentity(JsonElement claims, IdentityProvider provider)
    {
        if (SsoDocuments.TextOf(claims, "sub") is not { Length: > 0 and <= SubjectMaxLength } subject || subject.Contains('\0', StringComparison.Ordinal))
        {
            return Refused("sub");
        }

        if (EmailAddress.Normalize(SsoDocuments.TextOf(claims, "email")) is not { } email)
        {
            return Refused("email");
        }

        // Only the JSON value true: a text is no proof, and a provider that leaves it out proves nothing.
        if (!claims.TryGetProperty("email_verified", out var verified) || verified.ValueKind != JsonValueKind.True || !IsProvedByGoogle(claims, provider, email))
        {
            return Refused("email_verified");
        }

        return provider.VouchesFor(email) ? new SsoTokenCheck(new SsoIdentity(subject, email), null) : Refused("domain");
    }

    /// <summary>
    /// Checks the claims that bind the token to the provider, the cabinet, the moment and this sign-in.
    /// </summary>
    /// <param name="claims">The claims.</param>
    /// <param name="provider">The provider.</param>
    /// <param name="nonce">The nonce of the sign-in.</param>
    /// <returns>The claim that is missing or wrong, or <see langword="null"/>.</returns>
    private string? FindProblem(JsonElement claims, IdentityProvider provider, string nonce)
    {
        if (SsoDocuments.TextOf(claims, "iss") != provider.Issuer)
        {
            return "iss";
        }

        var audiences = AudiencesOf(claims);
        if (audiences.Count == 0 || audiences.Exists(a => a != provider.ClientIdentifier))
        {
            return "aud";
        }

        if (claims.TryGetProperty("azp", out _) && SsoDocuments.TextOf(claims, "azp") != provider.ClientIdentifier)
        {
            return "azp";
        }

        var now = time.GetUtcNow().ToUnixTimeMilliseconds() / 1000d;
        var skew = ClockSkew.TotalSeconds;
        if (MomentOf(claims, "exp") is not { } expires || expires + skew <= now)
        {
            return "exp";
        }

        if (MomentOf(claims, "iat") is not { } issued || issued - skew > now)
        {
            return "iat";
        }

        if (claims.TryGetProperty("nbf", out _) && (MomentOf(claims, "nbf") is not { } begins || begins - skew > now))
        {
            return "nbf";
        }

        return SsoDocuments.TextOf(claims, "nonce") is { } named && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(named), Encoding.UTF8.GetBytes(nonce)) ? null : "nonce";
    }

    /// <summary>
    /// Finds the key a token names; one nobody knows makes the cabinet read the provider's keys again (they change), at most
    /// once a minute.
    /// </summary>
    /// <param name="header">The header.</param>
    /// <param name="algorithm">The algorithm.</param>
    /// <param name="metadata">The metadata.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The key, or <see langword="null"/>.</returns>
    private async Task<SecurityKey?> FindKeyAsync(JsonElement header, string algorithm, SsoMetadata metadata, CancellationToken cancellationToken)
        => KeyOf(header, algorithm, metadata)
            ?? (await directory.RefreshAsync(metadata.Issuer, cancellationToken) is { } renewed ? KeyOf(header, algorithm, renewed) : null);

    /// <summary>
    /// Checks the signature with the one key; the library checks the issuer, the audience and the end besides, which
    /// <see cref="FindProblem"/> then checks more strictly.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <param name="algorithm">The algorithm.</param>
    /// <param name="key">The key.</param>
    /// <param name="provider">The provider.</param>
    /// <returns>Whether the provider signed it.</returns>
    private async Task<bool> IsSignedAsync(string token, string algorithm, SecurityKey key, IdentityProvider provider)
    {
        var rules = new TokenValidationParameters
        {
            ValidIssuer = provider.Issuer,
            ValidAudience = provider.ClientIdentifier,
            ValidAlgorithms = [algorithm],
            IssuerSigningKeyResolver = (_, _, _, _) => [key],
            IgnoreTrailingSlashWhenValidatingAudience = false,
            RequireSignedTokens = true,
            RequireExpirationTime = true,
            TryAllIssuerSigningKeys = false,
            ClockSkew = ClockSkew,

            // The cabinet's clock instead of the computer's.
            LifetimeValidator = (_, expires, _, _) => expires is { } end && new DateTimeOffset(DateTime.SpecifyKind(end, DateTimeKind.Utc)) + ClockSkew > time.GetUtcNow(),
        };
        try
        {
            return (await _handler.ValidateTokenAsync(token, rules)).IsValid;
        }
        catch (Exception exception) when (exception is CryptographicException or PlatformNotSupportedException or SecurityTokenException or ArgumentException or InvalidOperationException)
        {
            // A key that is none (a point off the curve).
            return false;
        }
    }
}
