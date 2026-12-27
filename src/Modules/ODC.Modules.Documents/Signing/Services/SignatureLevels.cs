using System.Security.Cryptography.X509Certificates;
using ODC.Modules.Documents.Documents.Domain;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// The level of a signature as the signature itself shows it (audit SIG-02), never as a request names it. What each level
/// needs (ETSI EN 319 122-1, 319 132-1, 319 142-1; RFC 5126; <see cref="SignatureChain.LevelsOf"/>):
/// <list type="table">
/// <listheader><term>Level</term><description>Needs</description></listheader>
/// <item><term>BES, B-B</term><description>the signature</description></item>
/// <item><term>T, B-T</term><description>a signature time-stamp of a trusted authority, verified</description></item>
/// <item><term>C</term><description>T, and the references to the certificates and the revocation data</description></item>
/// <item><term>XL</term><description>C, and the values: the certificates, and revocation data that names the signer's certificate as good</description></item>
/// <item><term>XL-CSK</term><description>XL, and the same data of the authority inside its time-stamp</description></item>
/// <item><term>E-A</term><description>T, the certificates and revocation data that names the signer's certificate as good (in the
/// attributes of XL, or in the file's own sets), and an <c>archive-time-stamp-v3</c> of a trusted authority whose imprint was computed
/// again and which covers all of that; never called B-LTA, which allows no attributes of C and XL</description></item>
/// <item><term>B-LT</term><description>B-T, and revocation data that names the signer's certificate as good (XAdES: with the certificates)</description></item>
/// <item><term>B-LTA</term><description>B-LT, and an archive (XAdES) or document (PAdES) time-stamp of a trusted authority, verified</description></item>
/// </list>
/// </summary>
internal static class SignatureLevels
{
    /// <summary>
    /// The level of a CAdES signature.
    /// </summary>
    /// <param name="stamped">Whether a verified time-stamp of a trusted authority stands on it.</param>
    /// <param name="data">Its validation data.</param>
    /// <param name="signer">The signer's certificate.</param>
    /// <returns>The level.</returns>
    public static string Cades(bool stamped, ValidationData data, X509Certificate2 signer)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (!stamped)
        {
            return SignatureChain.CadesBasic;
        }

        if (!data.HasReferences)
        {
            return SignatureChain.CadesTimeStamp;
        }

        if (!data.HasCertificates || !data.Covers(signer))
        {
            return SignatureChain.CadesReferences;
        }

        return data.HasAuthorityData ? SignatureChain.CadesLongTermCa : SignatureChain.CadesLongTerm;
    }

    /// <summary>
    /// The level of a CAdES signature with what its verified archive time-stamps protect.
    /// </summary>
    /// <param name="level">The level without them.</param>
    /// <param name="data">The validation data among the signature's attributes.</param>
    /// <param name="archived">The validation data in the file's own sets an archive time-stamp protects together with all those
    /// attributes, or <see langword="null"/> when none does.</param>
    /// <param name="signer">The signer's certificate.</param>
    /// <returns>The archival form, or the level as it was.</returns>
    public static string CadesArchived(string level, ValidationData data, ValidationData? archived, X509Certificate2 signer)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (archived is null || level == SignatureChain.CadesBasic)
        {
            return level;
        }

        var whole = data with { HasCertificates = data.HasCertificates || archived.HasCertificates, Revocation = [.. data.Revocation, .. archived.Revocation] };
        return whole.HasCertificates && whole.Covers(signer) ? SignatureChain.CadesArchive : level;
    }

    /// <summary>
    /// The level of a XAdES or PAdES signature.
    /// </summary>
    /// <param name="stamped">Whether a verified time-stamp of a trusted authority stands on it.</param>
    /// <param name="longTerm">Whether it holds the validation data of the signer's certificate.</param>
    /// <param name="archived">Whether a verified archive or document time-stamp stands on it.</param>
    /// <returns>The level.</returns>
    public static string Baseline(bool stamped, bool longTerm, bool archived)
    {
        if (!stamped)
        {
            return SignatureChain.BaselineBasic;
        }

        if (!longTerm)
        {
            return SignatureChain.BaselineTimeStamp;
        }

        return archived ? SignatureChain.BaselineArchive : SignatureChain.BaselineLongTerm;
    }
}
