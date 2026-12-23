using System.Globalization;
using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Modules.Identity.Profile.Services;

/// <summary>
/// The new key of an account between the two steps of a replacement of the authenticator (audit AUTH-01): made once the
/// former second factor confirmed the owner, taken by the account with the first code of the new application. The server
/// keeps nothing: the browser gets an opaque token (Data Protection) that names the account, the key, the end of its time
/// and the security stamp it was made under. The replacement sets a new stamp, so a token is used once, and a new password,
/// an administrator's reset or ended sessions make it worthless.
/// </summary>
/// <param name="dataProtection">The Data Protection provider.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class AuthenticatorDrafts(IDataProtectionProvider dataProtection, TimeProvider timeProvider)
{
    /// <summary>
    /// The longest token a request brings back.
    /// </summary>
    public const int MaxTokenLength = 4096;

    /// <summary>
    /// The protector of the tokens.
    /// </summary>
    private readonly IDataProtector _protector = dataProtection.CreateProtector("ODC.Identity.AuthenticatorReplacement.v1");

    /// <summary>
    /// Gets how long the owner has to connect the new application.
    /// </summary>
    public static TimeSpan Lifetime { get; } = TimeSpan.FromMinutes(15);

    /// <summary>
    /// Makes the token of a new key.
    /// </summary>
    /// <param name="user">The account, confirmed by its former second factor.</param>
    /// <param name="key">The new key.</param>
    /// <returns>The opaque token and when it stops being valid.</returns>
    public (string Token, DateTimeOffset ExpiresAt) Issue(User user, string key)
    {
        ArgumentNullException.ThrowIfNull(user);
        var expiresAt = DateTimeOffset.FromUnixTimeSeconds((timeProvider.GetUtcNow() + Lifetime).ToUnixTimeSeconds());
        var value = string.Create(CultureInfo.InvariantCulture, $"{user.Id:N}|{expiresAt.ToUnixTimeSeconds()}|{JwtTokenService.StampFingerprint(user.SecurityStamp)}|{key}");
        return (_protector.Protect(value), expiresAt);
    }

    /// <summary>
    /// Reads a token of an account while it is in force.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <param name="userId">The account of the request.</param>
    /// <returns>What it carries, or <see langword="null"/> (changed, of another account, too late, or no token at all).</returns>
    public AuthenticatorDraft? Read(string? token, Guid userId)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return null;
        }

        string[] parts;
        try
        {
            parts = _protector.Unprotect(token).Split('|');
        }
        catch (CryptographicException)
        {
            return null;
        }

        if (parts.Length != 4
            || parts[0] != userId.ToString("N")
            || !long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var expires)
            || DateTimeOffset.FromUnixTimeSeconds(expires) <= timeProvider.GetUtcNow())
        {
            return null;
        }

        return new AuthenticatorDraft(userId, parts[2], parts[3]);
    }
}
