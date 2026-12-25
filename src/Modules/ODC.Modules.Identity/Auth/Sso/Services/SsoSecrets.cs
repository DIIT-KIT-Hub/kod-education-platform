using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using ODC.Modules.Identity.Auth.Sso.Domain;

namespace ODC.Modules.Identity.Auth.Sso.Services;

/// <summary>
/// The client secrets of the providers and the passwords of the directories' service accounts, encrypted with Data Protection
/// for the very provider (one copied to another row does not open). A secret is never shown again.
/// </summary>
/// <param name="dataProtection">Data Protection.</param>
internal sealed class SsoSecrets(IDataProtectionProvider dataProtection)
{
    /// <summary>
    /// The purpose of the encryption; the provider's identifier follows it.
    /// </summary>
    private const string Purpose = "ODC.Identity.SsoClientSecret.v1";

    /// <summary>
    /// The purpose of the encryption of a directory's password; the provider's identifier follows it.
    /// </summary>
    private const string DirectoryPurpose = "ODC.Identity.DirectoryPassword.v1";

    /// <summary>
    /// Encrypts the secret of a provider.
    /// </summary>
    /// <param name="provider">The provider.</param>
    /// <param name="secret">The secret.</param>
    /// <returns>The encrypted secret.</returns>
    public string Protect(IdentityProvider provider, string secret) => ProtectorOf(provider).Protect(secret);

    /// <summary>
    /// Decrypts the secret of a provider.
    /// </summary>
    /// <param name="provider">The provider.</param>
    /// <returns>The secret, or <see langword="null"/> when the keys that encrypted it are gone.</returns>
    public string? Read(IdentityProvider provider)
    {
        try
        {
            return ProtectorOf(provider).Unprotect(provider.Secret);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    /// <summary>
    /// The protector of one provider's secret.
    /// </summary>
    /// <param name="provider">The provider.</param>
    /// <returns>The protector.</returns>
    private IDataProtector ProtectorOf(IdentityProvider provider)
        => dataProtection.CreateProtector(provider.Kind == IdentityProviderKind.Directory ? DirectoryPurpose : Purpose, provider.Id.ToString("N"));
}
