using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using ODC.Modules.Documents.Signing.Services;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Copies.Services;

/// <summary>
/// The uses of certificates in a file whose signatures have archive time-stamps of their own.
/// </summary>
/// <param name="Subjects">Every use of a certificate.</param>
/// <param name="Newest">Those that keep the signatures verifiable now.</param>
/// <param name="Stamps">How many archive time-stamps the file holds.</param>
/// <param name="Signers">How many signatures it has.</param>
internal sealed record LongTermCopyUses(IReadOnlyList<LongTermCopySubject> Subjects, IReadOnlyList<LongTermCopySubject> Newest, int Stamps, int Signers)
{
    /// <summary>
    /// What keeps one signature verifiable: its newest archive time-stamp (that of another signature does not), else its own
    /// time-stamps, else the signer's certificate.
    /// </summary>
    /// <param name="signer">The signer's certificate.</param>
    /// <param name="stamps">The authorities of the signature's time-stamps.</param>
    /// <param name="archive">Those of its archive time-stamps.</param>
    /// <returns>The uses.</returns>
    public static IReadOnlyList<LongTermCopySubject> NewestOf(LongTermCopySubject signer, IReadOnlyList<LongTermCopySubject> stamps, IReadOnlyList<LongTermCopySubject> archive)
    {
        ArgumentNullException.ThrowIfNull(stamps);
        if (archive.MaxBy(static s => s.At) is { } last)
        {
            return [last];
        }

        return stamps.Count > 0 ? stamps : [signer];
    }

    /// <summary>
    /// The authorities of time-stamps. One need not carry the certificate of its service, which the trust list then holds (review
    /// R3-E01).
    /// </summary>
    /// <param name="tokens">The tokens.</param>
    /// <param name="certificates">The certificates of the file.</param>
    /// <param name="data">The validation data around the time-stamps.</param>
    /// <param name="listed">The certificates of the trust list.</param>
    /// <returns>The authorities, or <see langword="null"/> when a time-stamp cannot be read.</returns>
    /// <exception cref="System.Security.Cryptography.CryptographicException">A token is no CMS file.</exception>
    public static List<LongTermCopySubject>? AuthoritiesOf(IEnumerable<byte[]> tokens, X509Certificate2Collection certificates, ValidationData data, X509Certificate2Collection listed)
    {
        ArgumentNullException.ThrowIfNull(tokens);
        ArgumentNullException.ThrowIfNull(data);
        var found = new List<LongTermCopySubject>();
        foreach (var token in tokens)
        {
            var cms = new SignedCms();
            cms.Decode(token);
            if (cms.SignerInfos.Count != 1 || TimeStampTokens.TimeOf(token) is not { } at
                || TimeStampTokens.AuthorityOf(token, listed, certificates) is not { } authority)
            {
                return null;
            }

            var extra = new X509Certificate2Collection(cms.Certificates);
            extra.AddRange(certificates);
            var own = ValidationData.Of(cms.SignerInfos[0]);
            var isCovered = (own with { Revocation = [.. own.Revocation, .. data.Revocation] }).Covers(authority);
            found.Add(new LongTermCopySubject(authority, extra, at.ToUniversalTime(), isCovered, IsStampAuthority: true));
        }

        return found;
    }

    /// <summary>
    /// The uses of several files of one container together.
    /// </summary>
    /// <param name="files">The uses in each file.</param>
    /// <returns>All of them.</returns>
    public static LongTermCopyUses Together(IReadOnlyList<LongTermCopyUses> files)
        => new([.. files.SelectMany(static f => f.Subjects)], [.. files.SelectMany(static f => f.Newest)], files.Sum(static f => f.Stamps), files.Sum(static f => f.Signers));

    /// <summary>
    /// The reading of a file. Several signatures usually have the same authority behind their time-stamps, which is asked about once:
    /// as of its latest use.
    /// </summary>
    /// <returns>The reading.</returns>
    public LongTermCopyReading ToReading()
    {
        var merged = Subjects.GroupBy(KeyOf).ToDictionary(static g => g.Key, static g => g.MaxBy(static s => s.At)! with { IsCovered = g.Any(static s => s.IsCovered) });
        var reading = new LongTermCopyReading([.. merged.Values], Stamps, null) { StampsNeeded = Signers };
        return Stamps == 0 ? reading : reading with { NewestStamps = [.. Newest.Select(KeyOf).Distinct().Select(key => merged[key])] };
    }

    /// <summary>
    /// What tells a certificate from another one: the same one may sign and stamp.
    /// </summary>
    /// <param name="subject">The certificate.</param>
    /// <returns>The key.</returns>
    private static (string Thumbprint, bool IsStampAuthority) KeyOf(LongTermCopySubject subject) => (subject.Certificate.Thumbprint, subject.IsStampAuthority);
}
