using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using ODC.Modules.Documents.Signing.Services;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Services;

/// <summary>
/// Whether the trust list vouches for the authority of a time-stamp, by the rules of the stamps of documents: no foreign
/// certificate of an authority in the token, a certificate that may stamp and a chain to the trust list at the stamped time.
/// </summary>
/// <param name="trust">The trust list.</param>
internal sealed class TimeStampTrust(ICertificateTrust trust)
{
    /// <summary>
    /// Asks about a verified time-stamp.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <param name="stamp">What it certifies.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The outcome.</returns>
    public async Task<CertificateTrustResult> CheckAsync(byte[] token, TimeStamp stamp, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stamp);
        return MayCarry(token) && TimeStampTokens.MayStamp(stamp.Authority, trust.IsListed(stamp.Authority))
            ? await trust.CheckAsync(stamp.Authority, stamp.Extra, stamp.At, cancellationToken)
            : CertificateTrustResult.Untrusted;
    }

    /// <summary>
    /// Whether every certificate the token carries may be there.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <returns>Whether they may.</returns>
    private bool MayCarry(byte[] token)
    {
        try
        {
            return CarriedCertificates.OfCms(token) is { } carried && carried.All(c => trust.MayBeCarried(X509CertificateLoader.LoadCertificate(c)));
        }
        catch (CryptographicException)
        {
            return false;
        }
    }
}
