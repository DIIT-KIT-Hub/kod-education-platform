using System.Buffers.Text;
using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;

namespace ODC.Modules.Integrations.Webhooks.Services;

/// <summary>
/// The signing secrets of the webhooks: made here, shown once, kept encrypted with Data Protection for the very webhook (one
/// copied to another row does not open).
/// </summary>
/// <param name="dataProtection">Data Protection.</param>
internal sealed class WebhookSecrets(IDataProtectionProvider dataProtection)
{
    /// <summary>
    /// The beginning of every secret: a scanner of leaked secrets finds it by this.
    /// </summary>
    public const string Beginning = "odc_whsec_";

    /// <summary>
    /// The purpose of the encryption; the webhook's identifier follows it.
    /// </summary>
    private const string Purpose = "ODC.Integrations.WebhookSecret.v1";

    /// <summary>
    /// Makes a secret of 256 random bits.
    /// </summary>
    /// <returns>The secret.</returns>
    public static string Create() => Beginning + Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));

    /// <summary>
    /// Encrypts the secret of a webhook.
    /// </summary>
    /// <param name="subscriptionId">The webhook.</param>
    /// <param name="secret">The secret.</param>
    /// <returns>The encrypted secret.</returns>
    public string Protect(Guid subscriptionId, string secret) => ProtectorOf(subscriptionId).Protect(secret);

    /// <summary>
    /// Decrypts the secret of a webhook.
    /// </summary>
    /// <param name="subscriptionId">The webhook.</param>
    /// <param name="protectedSecret">The encrypted secret.</param>
    /// <returns>The secret, or <see langword="null"/> when the keys that encrypted it are gone.</returns>
    public string? Read(Guid subscriptionId, string protectedSecret)
    {
        try
        {
            return ProtectorOf(subscriptionId).Unprotect(protectedSecret);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    /// <summary>
    /// The protector of one webhook's secret.
    /// </summary>
    /// <param name="subscriptionId">The webhook.</param>
    /// <returns>The protector.</returns>
    private IDataProtector ProtectorOf(Guid subscriptionId) => dataProtection.CreateProtector(Purpose, subscriptionId.ToString("N"));
}
