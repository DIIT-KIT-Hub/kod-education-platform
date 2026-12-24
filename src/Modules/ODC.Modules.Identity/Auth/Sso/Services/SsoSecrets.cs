using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;

namespace ODC.Modules.Identity.Auth.Sso.Services;

/// <summary>
/// The client secrets of the providers, encrypted with Data Protection for the very provider (one copied to another row does
/// not open). A secret is never shown again.
/// </summary>
/// <param name="dataProtection">Data Protection.</param>
internal sealed class SsoSecrets(IDataProtectionProvider dataProtection)
{
    /// <summary>
    /// The purpose of the encryption; the provider's identifier follows it.
    /// </summary>
    private const string Purpose = "ODC.Identity.SsoClientSecret.v1";

    /// <summary>
    /// Encrypts the secret of a provider.
    /// </summary>
    /// <param name="providerId">The provider.</param>
    /// <param name="secret">The secret.</param>
    /// <returns>The encrypted secret.</returns>
    public string Protect(Guid providerId, string secret) => ProtectorOf(providerId).Protect(secret);

    /// <summary>
    /// Decrypts the secret of a provider.
    /// </summary>
    /// <param name="providerId">The provider.</param>
    /// <param name="protectedSecret">The encrypted secret.</param>
    /// <returns>The secret, or <see langword="null"/> when the keys that encrypted it are gone.</returns>
    public string? Read(Guid providerId, string protectedSecret)
    {
        try
        {
            return ProtectorOf(providerId).Unprotect(protectedSecret);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    /// <summary>
    /// The protector of one provider's secret.
    /// </summary>
    /// <param name="providerId">The provider.</param>
    /// <returns>The protector.</returns>
    private IDataProtector ProtectorOf(Guid providerId) => dataProtection.CreateProtector(Purpose, providerId.ToString("N"));
}
