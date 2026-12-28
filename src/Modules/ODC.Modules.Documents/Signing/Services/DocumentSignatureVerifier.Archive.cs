using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using ODC.Modules.Documents.Documents.Domain;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Signing.Services;

/// <content>
/// The archive time-stamps of CAdES (<c>archive-time-stamp-v3</c>, ETSI EN 319 122-1 §5.5): what each stamps is computed again from
/// the bytes of the file, its index is held against what the file holds, and its token is verified like every time-stamp. The
/// check of a long-term copy (<see cref="ICadesCopyVerifier"/>) stands here too.
/// </content>
internal sealed partial class DocumentSignatureVerifier : ICadesCopyVerifier
{
    /// <inheritdoc />
    public async Task<Result<CadesCopy>> CheckCopyAsync(CadesCopyEvidence evidence, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(evidence);
        if (CmsAddition.Between(evidence.Original, evidence.Copy) is not { } addition || !IsOnlyArchival(addition))
        {
            return NotACopy();
        }

        var file = addition.After;
        if ((file.Content ?? evidence.Document) is not { } held)
        {
            return Refused(OriginalMissingCode, Texts.T("Це окремий підпис: у ньому немає самого документа. Додайте файл, який ним підписано."));
        }

        if (evidence.Document is { } document && !document.Span.SequenceEqual(held.Span))
        {
            return OtherDocument();
        }

        if (CheckCarried(CarriedCertificates.OfCms(evidence.Copy)) is { } foreign)
        {
            return foreign;
        }

        var data = Bytes(held);
        if (await CheckDigestsAsync(file, data, evidence.Priority, cancellationToken) is { } other)
        {
            return other;
        }

        var stamps = new List<CadesCopyStamp>();
        CadesArchiveHashes? shared = null;
        foreach (var (signer, added) in file.Signers.Zip(addition.Attributes))
        {
            var known = new Dictionary<string, CadesArchiveHashes>(StringComparer.Ordinal);
            if (shared is not null)
            {
                known.Add(shared.Algorithm, shared with { Attributes = [] });
            }

            var attribute = added[0];
            var (stamp, refusal) = await CheckArchiveStampAsync(new ArchivedSigner(file, signer, data, known), attribute.Values[0], evidence.Priority, cancellationToken);
            if (refusal is not null)
            {
                return refusal;
            }

            // The new time-stamp covers everything but itself: what it left out would stand in the copy unprotected.
            if (stamp is null || !stamp.Hashes.IsValidationDataIndexed(stamp.Index) || !stamp.Hashes.AreIndexed(stamp.Index, a => !ReferenceEquals(a, attribute))
                || !addition.DigestAlgorithms.All(a => CmsLayout.AlgorithmOf(a.Encoded) == stamp.Index.Algorithm))
            {
                return BrokenArchiveStamp();
            }

            shared = stamp.Hashes;
            stamps.Add(new CadesCopyStamp(stamp.At, stamp.AuthorityValidTo));
        }

        return new CadesCopy(addition, stamps);
    }

    /// <summary>
    /// Whether what a copy adds is of the archival form alone: certificates, revocation lists and OCSP answers, and exactly one
    /// archive time-stamp of every signer.
    /// </summary>
    /// <param name="addition">What was added.</param>
    /// <returns>Whether it is.</returns>
    private static bool IsOnlyArchival(CmsAddition addition)
        => addition.Attributes.Count > 0
            && addition.Attributes.All(static a => a is [{ Oid: CadesArchive.StampOid, Values.Count: 1 }])
            && addition.DigestAlgorithms.Count <= 1
            && addition.Certificates.All(static c => IsCertificate(c.Encoded))
            && addition.RevocationData.All(static r => CadesArchive.RevocationIn(r) is { } value && (CmsLayout.IsOtherRevocation(r) ? OcspAnswer.Read(value) is not null : RevocationList.Read(value) is not null));

    /// <summary>
    /// Whether an encoding is a certificate.
    /// </summary>
    /// <param name="encoded">The encoding.</param>
    /// <returns>Whether it is.</returns>
    private static bool IsCertificate(ReadOnlyMemory<byte> encoded)
    {
        try
        {
            using var certificate = X509CertificateLoader.LoadCertificate(encoded.Span);
            return true;
        }
        catch (CryptographicException)
        {
            return false;
        }
    }

    /// <summary>
    /// The refusal of a copy that is not its original with the archival form added.
    /// </summary>
    /// <returns>The error.</returns>
    private static Error NotACopy() => Refused("signature_chain", Texts.T("Файл не є копією для тривалого зберігання: у ньому змінено підписаний файл або додано щось, крім даних перевірки й архівних позначок часу."));

    /// <summary>
    /// The refusal of an archive time-stamp that does not match what it should protect.
    /// </summary>
    /// <returns>The error.</returns>
    private static Error BrokenArchiveStamp() => Refused("signature_timestamp", Texts.T("Архівна позначка часу підпису пошкоджена або не відповідає підпису та його даним перевірки."));

    /// <summary>
    /// The refusal of an archive time-stamp of a service that is not recognised.
    /// </summary>
    /// <returns>The error.</returns>
    private static Error UntrustedArchiveStamp() => Refused("signature_timestamp_untrusted", Texts.T("Архівну позначку часу підпису видав надавач, якого немає в Довірчому списку."));

    /// <summary>
    /// The validation data a verified archive time-stamp protects among the certificates and the revocation entries of the file.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="stamp">The time-stamp.</param>
    /// <returns>The data.</returns>
    private static ValidationData ProtectedBy(CmsLayout file, ArchiveStamp stamp)
    {
        var indexed = stamp.Index.RevocationData.Select(static d => Convert.ToHexString(d)).ToHashSet(StringComparer.Ordinal);
        return new ValidationData
        {
            // One certificate is the signer's own.
            HasCertificates = stamp.Index.Certificates.Count > 1,
            Revocation = [.. file.RevocationData.Where((_, i) => indexed.Contains(Convert.ToHexString(stamp.Hashes.RevocationData[i]))).Select(static r => CadesArchive.RevocationIn(r)).OfType<byte[]>()],
        };
    }

    /// <summary>
    /// Whether an attribute counts for the archival form only when the time-stamp covers it: a later archive time-stamp and a
    /// later countersignature may stand beside it.
    /// </summary>
    /// <param name="attribute">The attribute.</param>
    /// <returns>Whether it does.</returns>
    private static bool MustBeIndexed(CmsAttribute attribute) => attribute.Oid is not (CadesArchive.StampOid or CadesArchive.CountersignatureOid);

    /// <summary>
    /// Verifies every archive time-stamp of a CAdES signature found (alone or in an ASiC container).
    /// </summary>
    /// <param name="found">The signature found.</param>
    /// <param name="evidence">The evidence.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The validation data in the file's own sets a time-stamp protects together with all the signature carries, or
    /// <see langword="null"/> when no time-stamp does; and the refusal of a time-stamp that does not verify.</returns>
    private async Task<(ValidationData? Protected, Error? Refusal)> CheckArchiveAsync(Found found, SignatureEvidence evidence, CancellationToken cancellationToken)
    {
        if (found.Archive is not { } archive || evidence.Format == SignatureFormat.PAdES)
        {
            return (null, null);
        }

        if (CmsLayout.Read(archive.File) is not { } file || archive.Index >= file.Signers.Count)
        {
            return (null, BrokenArchiveStamp());
        }

        var signer = file.Signers[archive.Index];
        var attributes = signer.Attributes.Where(static a => a.Oid == CadesArchive.StampOid).ToList();
        if (attributes.Count > CadesArchive.MaxStamps)
        {
            return (null, Unreadable());
        }

        var archived = new ArchivedSigner(file, signer, archive.Data, new Dictionary<string, CadesArchiveHashes>(StringComparer.Ordinal));
        ValidationData? covered = null;
        foreach (var attribute in attributes)
        {
            if (attribute.Values is not [var value])
            {
                return (null, BrokenArchiveStamp());
            }

            var (stamp, refusal) = await CheckArchiveStampAsync(archived, value, evidence.Priority, cancellationToken);
            if (refusal is not null)
            {
                return (null, refusal);
            }

            if (stamp is not null && stamp.Hashes.AreIndexed(stamp.Index, MustBeIndexed))
            {
                covered = ProtectedBy(file, stamp);
            }
        }

        return (covered, null);
    }

    /// <summary>
    /// Verifies one archive time-stamp: everything its index names is in the file, its imprint is that of the bytes the
    /// standard names (<see cref="CadesArchive.InputOf"/>), and its token is one of a recognised service.
    /// </summary>
    /// <param name="signer">The signer it stands on.</param>
    /// <param name="value">The token.</param>
    /// <param name="priority">Whose turn comes first for the provider's library.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The time-stamp, or the refusal; neither for one this server does not compute (an earlier form of the index, a
    /// digest it does not accept), which gives the signature no level.</returns>
    private async Task<(ArchiveStamp? Stamp, Error? Refusal)> CheckArchiveStampAsync(ArchivedSigner signer, BerValue value, NationalSignaturePriority priority, CancellationToken cancellationToken)
    {
        var token = value.Encoded.ToArray();
        if (TimeStampTokens.IsNational(token) is not { } isNational || TimeStampTokens.StatedImprintOf(token) is not { } stated)
        {
            return (null, BrokenArchiveStamp());
        }

        if (CadesArchive.IndexIn(token, out var isOlder) is not { } index)
        {
            return (null, isOlder ? null : BrokenArchiveStamp());
        }

        if (index.Index.Algorithm != stated.Algorithm)
        {
            return (null, BrokenArchiveStamp());
        }

        if (!Sha2.ContainsKey(stated.Algorithm) && !National.Contains(stated.Algorithm))
        {
            return (null, null);
        }

        if (await HashesOfAsync(signer, stated.Algorithm, priority, cancellationToken) is not { } hashes)
        {
            return (null, Unverified());
        }

        if (!hashes.Holds(index.Index))
        {
            return (null, BrokenArchiveStamp());
        }

        var input = CadesArchive.InputOf(signer.File, signer.Signer, hashes.Data, index.Encoded);
        var (at, validTo, refusal) = await JudgeArchiveTokenAsync(token, isNational ? null : stated.Algorithm, input, priority, cancellationToken);
        return refusal is null ? (new ArchiveStamp(index.Index, hashes, at, validTo), null) : (null, refusal);
    }

    /// <summary>
    /// The digests of what a signer's archive time-stamps may cover, computed once for an algorithm.
    /// </summary>
    /// <param name="signer">The signer.</param>
    /// <param name="algorithm">The identifier of the algorithm.</param>
    /// <param name="priority">Whose turn comes first for the provider's library.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The digests, or <see langword="null"/> when they cannot be computed now.</returns>
    private async Task<CadesArchiveHashes?> HashesOfAsync(ArchivedSigner signer, string algorithm, NationalSignaturePriority priority, CancellationToken cancellationToken)
    {
        if (signer.Known.TryGetValue(algorithm, out var known) && known.Attributes.Count > 0)
        {
            return known;
        }

        var hashes = await CadesArchiveHashes.OfAsync(signer.File, signer.Signer, signer.Data, DigestBy(algorithm, priority), known, cancellationToken);
        if (hashes is not null)
        {
            signer.Known[algorithm] = hashes;
        }

        return hashes;
    }

    /// <summary>
    /// Verifies the token of an archive time-stamp and its authority like those of a document's time-stamp.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <param name="algorithm">The identifier of its imprint's digest, or <see langword="null"/> when the provider's library verifies it.</param>
    /// <param name="input">The bytes it must stamp.</param>
    /// <param name="priority">Whose turn comes first for the provider's library.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The time, the end of the authority's certificate when it is known, and the refusal.</returns>
    private async Task<(DateTimeOffset At, DateTimeOffset? ValidTo, Error? Refusal)> JudgeArchiveTokenAsync(byte[] token, string? algorithm, byte[] input, NationalSignaturePriority priority, CancellationToken cancellationToken)
    {
        if (CheckCarried(CarriedCertificates.OfCms(token)) is not null)
        {
            return (default, null, UntrustedArchiveStamp());
        }

        if (algorithm is null)
        {
            var refusal = await national.VerifyTimeStampAsync(token, input, priority, cancellationToken) switch
            {
                NationalSignatureResult.Verified => null,
                NationalSignatureResult.Invalid => BrokenArchiveStamp(),
                NationalSignatureResult.Untrusted or NationalSignatureResult.Revoked => UntrustedArchiveStamp(),
                NationalSignatureResult.RevocationUnknown => StatusUnknown(),
                _ => Unverified(),
            };
            return refusal is null && TimeStampTokens.TimeOf(token) is { } at ? (at, null, null) : (default, null, refusal ?? BrokenArchiveStamp());
        }

        if (await DigestBy(algorithm, priority).HashAsync(input, cancellationToken) is not { } imprint)
        {
            return (default, null, Unverified());
        }

        var listed = trust.AllListed();
        if (TimeStampTokens.VerifyImprint(token, algorithm, imprint, listed) is not { } stamp || !TimeStampTokens.IsTimeStamping(stamp.Authority))
        {
            return (default, null, TimeStampTokens.IsBare(token) && !TimeStampTokens.IsOfListedService(token, listed) ? UntrustedArchiveStamp() : BrokenArchiveStamp());
        }

        return await TrustOfAsync(stamp, cancellationToken) switch
        {
            CertificateTrustResult.Trusted => (stamp.At, new DateTimeOffset(stamp.Authority.NotAfter.ToUniversalTime(), TimeSpan.Zero), null),
            CertificateTrustResult.RevocationUnknown => (default, null, StatusUnknown()),
            _ => (default, null, UntrustedArchiveStamp()),
        };
    }

    /// <summary>
    /// Compares the digest every signer signed with that of the data.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="data">The data.</param>
    /// <param name="priority">Whose turn comes first for the provider's library.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The refusal, or <see langword="null"/> when all are of the data.</returns>
    private async Task<Error?> CheckDigestsAsync(CmsLayout file, byte[] data, NationalSignaturePriority priority, CancellationToken cancellationToken)
    {
        foreach (var signers in file.Signers.GroupBy(static s => s.DigestAlgorithm, StringComparer.Ordinal))
        {
            if (!Sha2.ContainsKey(signers.Key) && !National.Contains(signers.Key))
            {
                return Refused("signature_algorithm", Texts.T("Невідомий алгоритм гешування підпису."));
            }

            if (await DigestBy(signers.Key, priority).HashAsync(data, cancellationToken) is not { } hash)
            {
                return Unverified();
            }

            if (!signers.All(s => s.MessageDigest() is { } signed && CryptographicOperations.FixedTimeEquals(signed, hash)))
            {
                return OtherDocument();
            }
        }

        return null;
    }

    /// <summary>
    /// The digest of an algorithm: the server's own, or the provider's library's.
    /// </summary>
    /// <param name="algorithm">The identifier of the algorithm.</param>
    /// <param name="priority">Whose turn comes first for the provider's library.</param>
    /// <returns>The digest.</returns>
    private ArchiveDigest DigestBy(string algorithm, NationalSignaturePriority priority)
        => ArchiveDigest.Sha2(algorithm) ?? ArchiveDigest.National(algorithm, national, priority);

    /// <summary>
    /// A CAdES signature with archive time-stamps, where it was found.
    /// </summary>
    /// <param name="File">The CMS file as it stands.</param>
    /// <param name="Index">The signer.</param>
    /// <param name="Data">The bytes it signs.</param>
    private sealed record Archived(byte[] File, int Index, byte[] Data);

    /// <summary>
    /// A signer whose archive time-stamps are verified.
    /// </summary>
    /// <param name="File">The file.</param>
    /// <param name="Signer">The signer.</param>
    /// <param name="Data">The bytes it signs.</param>
    /// <param name="Known">The digests computed so far, by algorithm.</param>
    private sealed record ArchivedSigner(CmsLayout File, CmsSignerLayout Signer, byte[] Data, Dictionary<string, CadesArchiveHashes> Known);

    /// <summary>
    /// An archive time-stamp that verified.
    /// </summary>
    /// <param name="Index">Its index.</param>
    /// <param name="Hashes">The digests of what the file holds.</param>
    /// <param name="At">The time it certifies.</param>
    /// <param name="AuthorityValidTo">The end of its authority's certificate, when it is known.</param>
    private sealed record ArchiveStamp(AtsHashIndex Index, CadesArchiveHashes Hashes, DateTimeOffset At, DateTimeOffset? AuthorityValidTo);
}
