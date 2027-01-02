using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using ODC.Modules.Documents.CaseFiles.Preservation.Copies.Domain;
using ODC.Modules.Documents.CaseFiles.Preservation.Services;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Signing.Services;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Copies.Services;

/// <summary>
/// Extends a CMS file with CAdES signatures: validation data among its certificates and revocation entries, then an archive time-stamp
/// of every signer (<see cref="CadesArchiveStamp"/>). Each of them protects one signature alone, so a file of several signers takes as
/// many tokens at once, and all of them or none get into it.
/// </summary>
/// <param name="verifier">Checks a copy against the file it was made of.</param>
/// <param name="trust">The trust list, which holds the certificates of the time-stamping services.</param>
internal sealed class CadesCopyFile(ICadesCopyVerifier verifier, ICertificateTrust trust) : ISignatureCopyFile
{
    /// <inheritdoc />
    public SignatureFormat Kind => SignatureFormat.CAdES;

    /// <inheritdoc />
    public Task<(LongTermCopyUses? Uses, LongTermCopyFailure? Failure)> ReadAsync(byte[] content, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        return Task.FromResult(Read(content, trust.AllListed()));
    }

    /// <inheritdoc />
    public async Task<LongTermCopyOutcome> ExtendAsync(LongTermCopySource source, IReadOnlyList<(string? Name, byte[] Data)> files, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(files);
        if (ArchiveDigest.Sha2(EvidenceDigests.OidOf(source.Digest)) is not { } digest)
        {
            return LongTermCopyOutcome.Refused(LongTermCopyFailure.StampInvalid);
        }

        var answers = new List<TimeStampAnswer>();
        var material = new CadesArchiveMaterial(source.Evidence.Certificates, source.Evidence.RevocationLists, source.Evidence.OcspAnswers);
        CadesArchiveResult result;
        try
        {
            result = await CadesArchiveStamp.AddAsync(
                source.Content,
                DocumentIn(files),
                material,
                digest,
                async (imprint, ct) =>
                {
                    var answer = await source.StampAsync(imprint, ct);
                    answers.Add(answer);
                    return answer.Stamp is null ? null : answer.Token;
                },
                cancellationToken);
        }
        catch (InvalidOperationException)
        {
            // The result does not hold the file byte for byte: it is thrown away, and the other files get their turn.
            return LongTermCopyOutcome.Refused(LongTermCopyFailure.CheckFailed);
        }

        if (result.File is not { } file)
        {
            return LongTermCopyOutcome.Refused(FailureOf(result.Refusal, answers.LastOrDefault()));
        }

        return LongTermCopyOutcome.Made(file, answers);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<CadesCopyStamp>?> CheckAsync(byte[] previous, byte[] content, IReadOnlyList<(string? Name, byte[] Data)> files, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(previous);
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(files);
        if (CmsAddition.Between(previous, content) is null)
        {
            return null;
        }

        var check = await verifier.CheckCopyAsync(new CadesCopyEvidence(previous, content, DocumentIn(files)), cancellationToken);
        return check.IsSuccess ? check.Value.Stamps : null;
    }

    /// <summary>
    /// The document of a detached signature. The type is written nullable: a null beside a plain memory becomes an empty one.
    /// </summary>
    /// <param name="files">The signed files: none or one.</param>
    /// <returns>The bytes, or <see langword="null"/> — not an empty file — when there is none.</returns>
    private static ReadOnlyMemory<byte>? DocumentIn(IReadOnlyList<(string? Name, byte[] Data)> files) => files is [var only, ..] ? new ReadOnlyMemory<byte>?(only.Data) : null;

    /// <summary>
    /// Why a file got no time-stamps, as the copies record it.
    /// </summary>
    /// <param name="refusal">The refusal.</param>
    /// <param name="last">The last answer of the authority, if it was asked.</param>
    /// <returns>The reason.</returns>
    private static LongTermCopyFailure FailureOf(CadesArchiveRefusal? refusal, TimeStampAnswer? last) => refusal switch
    {
        CadesArchiveRefusal.Unreadable or CadesArchiveRefusal.OlderForm => LongTermCopyFailure.Unreadable,
        CadesArchiveRefusal.TooMany => LongTermCopyFailure.LimitReached,
        CadesArchiveRefusal.DocumentMissing => LongTermCopyFailure.OriginalDamaged,
        CadesArchiveRefusal.OtherDocument or CadesArchiveRefusal.MaterialInvalid => LongTermCopyFailure.CheckFailed,
        CadesArchiveRefusal.StampUnavailable => LongTermCopyFailures.Of(last?.Failure),
        _ => LongTermCopyFailure.StampInvalid,
    };

    /// <summary>
    /// Reads whose validation data a file needs.
    /// </summary>
    /// <param name="content">The file.</param>
    /// <param name="listed">The certificates of the trust list.</param>
    /// <returns>The uses of its certificates, or why the file is not extended.</returns>
    private static (LongTermCopyUses? Uses, LongTermCopyFailure? Failure) Read(byte[] content, X509Certificate2Collection listed)
    {
        if (CmsLayout.Read(content) is not { HasTrailingData: false, Signers.Count: > 0 } layout || layout.Signers.Any(static s => s.Attributes.Any(CadesArchive.IsOlderForm)))
        {
            return (null, LongTermCopyFailure.Unreadable);
        }

        if (layout.Signers.Count > CadesArchive.MaxSigners || layout.Signers.Any(static s => s.Attributes.Count(static a => a.Oid == CadesArchive.StampOid) >= CadesArchive.MaxStamps))
        {
            return (null, LongTermCopyFailure.LimitReached);
        }

        try
        {
            var cms = new SignedCms();
            cms.Decode(content);
            List<byte[]> revocation = [.. layout.RevocationData.Select(CadesArchive.RevocationIn).OfType<byte[]>()];
            var subjects = new List<LongTermCopySubject>();
            var newest = new List<LongTermCopySubject>();
            var stamps = 0;
            foreach (var signer in cms.SignerInfos)
            {
                if (SubjectsOf(signer, cms.Certificates, revocation, listed) is not { } found)
                {
                    return (null, LongTermCopyFailure.Unreadable);
                }

                subjects.AddRange([found.Signer, .. found.Stamps, .. found.Archive]);
                stamps += found.Archive.Count;
                newest.AddRange(LongTermCopyUses.NewestOf(found.Signer, found.Stamps, found.Archive));
            }

            return (new LongTermCopyUses(subjects, newest, stamps, layout.Signers.Count), null);
        }
        catch (CryptographicException)
        {
            return (null, LongTermCopyFailure.Unreadable);
        }
    }

    /// <summary>
    /// The certificates one signature needs verified later: the signer's, those of its signature time-stamps and of its archive ones.
    /// </summary>
    /// <param name="signer">The signer.</param>
    /// <param name="certificates">The certificates of the file.</param>
    /// <param name="revocation">The revocation data of the file.</param>
    /// <param name="listed">The certificates of the trust list.</param>
    /// <returns>The certificates, or <see langword="null"/> when a part cannot be read.</returns>
    private static (LongTermCopySubject Signer, List<LongTermCopySubject> Stamps, List<LongTermCopySubject> Archive)? SubjectsOf(
        SignerInfo signer,
        X509Certificate2Collection certificates,
        List<byte[]> revocation,
        X509Certificate2Collection listed)
    {
        if (signer.Certificate is not { } certificate)
        {
            return null;
        }

        var own = ValidationData.Of(signer);
        var data = own with { Revocation = [.. own.Revocation, .. revocation] };
        if (AuthoritiesOf(signer, Oids.SignatureTimeStamp, certificates, data, listed) is not { } stamps
            || AuthoritiesOf(signer, CadesArchive.StampOid, certificates, data, listed) is not { } archive)
        {
            return null;
        }

        // The earliest time-stamp proves when the certificate was used; without one it is judged as of the moment before its end.
        var proof = (stamps.Count > 0 ? stamps : archive).MinBy(static s => s.At);
        var used = proof?.At ?? new DateTimeOffset(certificate.NotAfter).AddSeconds(-1).ToUniversalTime();
        return (new LongTermCopySubject(certificate, certificates, used, data.Covers(certificate), IsStampAuthority: false), stamps, archive);
    }

    /// <summary>
    /// The authorities of the time-stamps in an attribute of a signer. A time-stamp need not carry the certificate of its service,
    /// which the trust list then holds (review R3-E01).
    /// </summary>
    /// <param name="signer">The signer.</param>
    /// <param name="oid">The attribute.</param>
    /// <param name="certificates">The certificates of the file.</param>
    /// <param name="data">The validation data around the time-stamps.</param>
    /// <param name="listed">The certificates of the trust list.</param>
    /// <returns>The authorities, or <see langword="null"/> when a time-stamp cannot be read.</returns>
    private static List<LongTermCopySubject>? AuthoritiesOf(SignerInfo signer, string oid, X509Certificate2Collection certificates, ValidationData data, X509Certificate2Collection listed)
    {
        var tokens = signer.UnsignedAttributes.Cast<CryptographicAttributeObject>().Where(a => a.Oid.Value == oid).SelectMany(static a => a.Values.Cast<AsnEncodedData>()).Select(static v => v.RawData);
        return LongTermCopyUses.AuthoritiesOf(tokens, certificates, data, listed);
    }
}
