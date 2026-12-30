using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using ODC.Modules.Documents.CaseFiles.Preservation.Copies.Domain;
using ODC.Modules.Documents.CaseFiles.Preservation.Services;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Signing.Services;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Copies.Services;

/// <summary>
/// Extends a CAdES file: validation data among its certificates and revocation entries, then an archive time-stamp of every
/// signer (<see cref="CadesArchiveStamp"/>). Each of them protects one signature alone, so a file of several signers takes as many
/// tokens at once, and all of them or none get into it.
/// </summary>
/// <param name="verifier">Checks a copy against the file it was made of.</param>
/// <param name="inspector">Verifies a signed file.</param>
/// <param name="trust">The trust list, which holds the certificates of the time-stamping services.</param>
/// <param name="time">The clock.</param>
internal sealed class CadesCopyBuilder(ICadesCopyVerifier verifier, ISignatureInspector inspector, ICertificateTrust trust, TimeProvider time) : ILongTermCopyBuilder
{
    /// <inheritdoc />
    public LongTermCopyForm Form => LongTermCopyForm.CadesArchiveV3;

    /// <inheritdoc />
    public bool Handles(SignatureFormat format, SignatureFormat? inside) => format == SignatureFormat.CAdES;

    /// <inheritdoc />
    public Task<LongTermCopyReading> ReadAsync(byte[] content, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        return Task.FromResult(Read(content, trust.AllListed()));
    }

    /// <inheritdoc />
    public async Task<LongTermCopyOutcome> ExtendAsync(LongTermCopySource source, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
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
                MemoryOf(source.Document),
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

        var first = answers.OrderBy(static a => a.Stamp?.Authority.NotAfter).ThenBy(static a => a.Stamp?.At).First();
        return new LongTermCopyOutcome(file, first, null) { Stamps = answers };
    }

    /// <inheritdoc />
    public async Task<bool> CheckAsync(byte[] previous, byte[] content, byte[]? document, TimeStampAnswer stamp, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(previous);
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(stamp);
        if (stamp.Stamp is not { } expected || CmsAddition.Between(previous, content) is null)
        {
            return false;
        }

        var check = await verifier.CheckCopyAsync(new CadesCopyEvidence(previous, content, MemoryOf(document)), cancellationToken);
        if (!check.IsSuccess)
        {
            return false;
        }

        // Without the end of an authority's certificate (a national algorithm) the next renewal could not be planned.
        var stamps = check.Value.Stamps;
        if (stamps.Any(static s => s.AuthorityValidTo is null)
            || stamps.Min(static s => s.AuthorityValidTo) != new DateTimeOffset(expected.Authority.NotAfter)
            || !stamps.Any(s => s.At == expected.At))
        {
            return false;
        }

        return await KeepsSignaturesAsync(previous, content, document, cancellationToken);
    }

    /// <summary>
    /// The bytes of an optional file. The type is written nullable in the condition: a null beside a plain memory becomes an empty one.
    /// </summary>
    /// <param name="content">The file, or <see langword="null"/>.</param>
    /// <returns>The bytes, or <see langword="null"/> — not an empty file — when there is none.</returns>
    private static ReadOnlyMemory<byte>? MemoryOf(byte[]? content) => content is null ? null : new ReadOnlyMemory<byte>?(content);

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
    /// <returns>The certificates, or why the file is not extended.</returns>
    private static LongTermCopyReading Read(byte[] content, X509Certificate2Collection listed)
    {
        if (CmsLayout.Read(content) is not { HasTrailingData: false, Signers.Count: > 0 } layout || layout.Signers.Any(static s => s.Attributes.Any(CadesArchive.IsOlderForm)))
        {
            return LongTermCopyReading.Refused(LongTermCopyFailure.Unreadable);
        }

        if (layout.Signers.Count > CadesArchive.MaxSigners || layout.Signers.Any(static s => s.Attributes.Count(static a => a.Oid == CadesArchive.StampOid) >= CadesArchive.MaxStamps))
        {
            return LongTermCopyReading.Refused(LongTermCopyFailure.LimitReached);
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
                    return LongTermCopyReading.Refused(LongTermCopyFailure.Unreadable);
                }

                subjects.AddRange([found.Signer, .. found.Stamps, .. found.Archive]);
                stamps += found.Archive.Count;

                // What keeps this very signature verifiable: an archive time-stamp of another signer does not.
                if (found.Archive.MaxBy(static s => s.At) is { } last)
                {
                    newest.Add(last);
                }
                else if (found.Stamps.Count > 0)
                {
                    newest.AddRange(found.Stamps);
                }
                else
                {
                    newest.Add(found.Signer);
                }
            }

            return ReadingOf(subjects, newest, stamps, layout.Signers.Count);
        }
        catch (CryptographicException)
        {
            return LongTermCopyReading.Refused(LongTermCopyFailure.Unreadable);
        }
    }

    /// <summary>
    /// The reading of a file. Several signatures usually have the same authority behind their time-stamps, which is asked about once:
    /// as of its latest use.
    /// </summary>
    /// <param name="subjects">Every use of a certificate.</param>
    /// <param name="newest">Those that keep the signatures verifiable now.</param>
    /// <param name="stamps">How many archive time-stamps the file holds.</param>
    /// <param name="signers">How many signers it has.</param>
    /// <returns>The reading.</returns>
    private static LongTermCopyReading ReadingOf(List<LongTermCopySubject> subjects, List<LongTermCopySubject> newest, int stamps, int signers)
    {
        var merged = subjects.GroupBy(KeyOf).ToDictionary(static g => g.Key, static g => g.MaxBy(static s => s.At)! with { IsCovered = g.Any(static s => s.IsCovered) });
        var reading = new LongTermCopyReading([.. merged.Values], stamps, null) { StampsNeeded = signers };
        return stamps == 0 ? reading : reading with { NewestStamps = [.. newest.Select(KeyOf).Distinct().Select(key => merged[key])] };
    }

    /// <summary>
    /// What tells a certificate from another one: the same one may sign and stamp.
    /// </summary>
    /// <param name="subject">The certificate.</param>
    /// <returns>The key.</returns>
    private static (string Thumbprint, bool IsStampAuthority) KeyOf(LongTermCopySubject subject) => (subject.Certificate.Thumbprint, subject.IsStampAuthority);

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
        var found = new List<LongTermCopySubject>();
        foreach (var token in signer.UnsignedAttributes.Cast<CryptographicAttributeObject>().Where(a => a.Oid.Value == oid).SelectMany(static a => a.Values.Cast<AsnEncodedData>()).Select(static v => v.RawData))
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
    /// Whether the verifier finds the same signers in both versions, each no worse than before.
    /// </summary>
    /// <param name="previous">The version before.</param>
    /// <param name="content">The new version.</param>
    /// <param name="document">The signed document of a detached signature.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether it does.</returns>
    private async Task<bool> KeepsSignaturesAsync(byte[] previous, byte[] content, byte[]? document, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var original = document is null ? null : new InspectedFile("document", document);
        var was = await inspector.InspectAsync(new SignedContainer("document.p7s", previous, original, now), cancellationToken);
        var found = await inspector.InspectAsync(new SignedContainer("document.p7s", content, original, now), cancellationToken);
        return was.IsSuccess && found.IsSuccess && found.Value.Signatures.Count == was.Value.Signatures.Count
            && was.Value.Signatures.Zip(found.Value.Signatures).All(static pair =>
                pair.First.Certificate == pair.Second.Certificate && pair.First.IsSeal == pair.Second.IsSeal && pair.Second.Verdict <= pair.First.Verdict);
    }
}
