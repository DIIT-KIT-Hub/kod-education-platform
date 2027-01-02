using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using ODC.Modules.Documents.CaseFiles.Preservation.Copies.Domain;
using ODC.Modules.Documents.CaseFiles.Preservation.Services;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Signing.Services;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Copies.Services;

/// <summary>
/// Extends a file with XAdES signatures: validation data among the unsigned properties of every signature, then an archive time-stamp
/// there (<see cref="XadesArchiveStamp"/>). Each of them protects one signature alone, so a file of several takes as many tokens at
/// once, and all of them or none get into it.
/// </summary>
/// <param name="verifier">Checks a copy against the file it was made of.</param>
/// <param name="trust">The trust list, which holds the certificates of the time-stamping services.</param>
/// <param name="national">Names the signer of a signature of the national algorithms.</param>
/// <param name="inspection">The server's limits of XML checks.</param>
internal sealed class XadesCopyFile(IXadesCopyVerifier verifier, ICertificateTrust trust, INationalSignatures national, XadesInspection inspection) : ISignatureCopyFile
{
    /// <inheritdoc />
    public SignatureFormat Kind => SignatureFormat.XAdES;

    /// <inheritdoc />
    public async Task<(LongTermCopyUses? Uses, LongTermCopyFailure? Failure)> ReadAsync(byte[] content, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        var budget = inspection.Budget(content.Length);
        var (check, read) = await inspection.RunAsync(budget, () => Read(content, budget), cancellationToken);
        if (FailureOf(check) is { } unfit)
        {
            return (null, unfit);
        }

        if (read.Signatures is not { } signatures)
        {
            return (null, FailureOf(read.Refusal));
        }

        var signers = new List<X509Certificate2>(signatures.Count);
        foreach (var signature in signatures)
        {
            // The library names the signer it verified before: when it does not now, it is busy or off, and the file waits.
            var signer = signature.IsNational ? await national.XmlSignerAsync(content, signature.Index, NationalSignaturePriority.Low, cancellationToken) : signature.Signer;
            if (signer is null)
            {
                return (null, signature.IsNational ? LongTermCopyFailure.StatusUnknown : LongTermCopyFailure.Unreadable);
            }

            signers.Add(signer);
        }

        // A stage of its own: the library may have taken longer than one may last.
        var listed = trust.AllListed();
        var (ended, uses) = await inspection.RunAsync(budget, () => signatures.Zip(signers, (signature, signer) => UsesOf(signature, signer, listed)).ToList(), cancellationToken);
        if (FailureOf(ended) is { } unread)
        {
            return (null, unread);
        }

        List<LongTermCopyUses> found = [.. (uses ?? []).OfType<LongTermCopyUses>()];
        return found.Count == signatures.Count ? (LongTermCopyUses.Together(found), null) : (null, LongTermCopyFailure.Unreadable);
    }

    /// <inheritdoc />
    public async Task<LongTermCopyOutcome> ExtendAsync(LongTermCopySource source, IReadOnlyList<(string? Name, byte[] Data)> files, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(files);
        if (files.Count == 0)
        {
            return LongTermCopyOutcome.Refused(LongTermCopyFailure.OriginalDamaged);
        }

        var budget = inspection.Budget(files.Sum(static f => (long)f.Data.Length));
        var material = new CadesArchiveMaterial(source.Evidence.Certificates, source.Evidence.RevocationLists, source.Evidence.OcspAnswers);
        var (check, prepared) = await inspection.RunAsync(budget, () => XadesArchiveStamp.Prepare(source.Content, files, material, EvidenceDigests.NameOf(source.Digest), budget), cancellationToken);
        if (FailureOf(check) is { } unfit)
        {
            return LongTermCopyOutcome.Refused(unfit);
        }

        if (prepared.Draft is not { } draft)
        {
            return LongTermCopyOutcome.Refused(FailureOf(prepared.Refusal));
        }

        var answers = new List<TimeStampAnswer>(draft.Imprints.Count);
        var tokens = new List<byte[]>(draft.Imprints.Count);
        foreach (var imprint in draft.Imprints)
        {
            var answer = await source.StampAsync(imprint, cancellationToken);
            if (answer is not { Token: { } token, Stamp: not null })
            {
                return LongTermCopyOutcome.Refused(LongTermCopyFailures.Of(answer.Failure));
            }

            answers.Add(answer);
            tokens.Add(token);
        }

        var (completed, file) = await inspection.RunAsync(budget, () => XadesArchiveStamp.Complete(draft, tokens, budget), cancellationToken);
        if (FailureOf(completed) is { } unfinished)
        {
            return LongTermCopyOutcome.Refused(unfinished);
        }

        // Without a file the result does not hold the original character for character: it is thrown away.
        return file is null ? LongTermCopyOutcome.Refused(LongTermCopyFailure.CheckFailed) : LongTermCopyOutcome.Made(file, answers);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<CadesCopyStamp>?> CheckAsync(byte[] previous, byte[] content, IReadOnlyList<(string? Name, byte[] Data)> files, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(files);
        if (files.Count == 0)
        {
            return null;
        }

        var check = await verifier.CheckCopyAsync(new XadesCopyEvidence(previous, content, files), cancellationToken);
        return check.IsSuccess ? check.Value.Stamps : null;
    }

    /// <summary>
    /// Why a stage of the XML checks did not finish, as the copies record it.
    /// </summary>
    /// <param name="check">How it ended.</param>
    /// <returns>The reason, or <see langword="null"/> when it finished.</returns>
    /// <exception cref="TimeoutException">The server is busy with other files.</exception>
    private static LongTermCopyFailure? FailureOf(XadesCheck check) => check switch
    {
        XadesCheck.Done => null,
        XadesCheck.Busy => throw new TimeoutException("The checks of XML signatures are busy."),
        _ => LongTermCopyFailure.TooLarge,
    };

    /// <summary>
    /// Why a file is not extended, as the copies record it.
    /// </summary>
    /// <param name="refusal">The refusal.</param>
    /// <returns>The reason.</returns>
    private static LongTermCopyFailure FailureOf(CadesArchiveRefusal? refusal) => refusal switch
    {
        CadesArchiveRefusal.TooMany => LongTermCopyFailure.LimitReached,
        CadesArchiveRefusal.OtherDocument or CadesArchiveRefusal.MaterialInvalid => LongTermCopyFailure.CheckFailed,
        _ => LongTermCopyFailure.Unreadable,
    };

    /// <summary>
    /// Reads the signatures of a file there is room for another time-stamp in.
    /// </summary>
    /// <param name="content">The file.</param>
    /// <param name="budget">The budget of the check.</param>
    /// <returns>The signatures, or why the file is not extended.</returns>
    /// <exception cref="XadesLimitException">The file goes beyond a limit.</exception>
    private static (IReadOnlyList<XadesSignature>? Signatures, CadesArchiveRefusal? Refusal) Read(byte[] content, XadesBudget budget)
    {
        var (signatures, refusal) = XadesArchiveStamp.ReadAll(content, budget);
        if (signatures is null)
        {
            return (null, refusal);
        }

        if (signatures.Any(static s => s.ArchiveStamps.Count >= XadesArchive.MaxStamps))
        {
            return (null, CadesArchiveRefusal.TooMany);
        }

        // A file whose properties have no place for more is told of before anybody is asked about its certificates.
        return XadesDocument.LayoutOf(content, budget) is null ? (null, CadesArchiveRefusal.Unreadable) : (signatures, null);
    }

    /// <summary>
    /// The certificates one signature needs verified later: the signer's, those of its time-stamps and of its archive ones.
    /// </summary>
    /// <param name="signature">The signature.</param>
    /// <param name="signer">The signer's certificate.</param>
    /// <param name="listed">The certificates of the trust list.</param>
    /// <returns>The uses, or <see langword="null"/> when a part cannot be read.</returns>
    /// <exception cref="XadesLimitException">The work goes beyond a limit.</exception>
    private static LongTermCopyUses? UsesOf(XadesSignature signature, X509Certificate2 signer, X509Certificate2Collection listed)
    {
        X509Certificate2Collection certificates = [signer, .. signature.Carried];
        try
        {
            var data = new ValidationData { Revocation = signature.RevocationData() };
            if (LongTermCopyUses.AuthoritiesOf(signature.SignatureStampTokens(), certificates, data, listed) is not { } stamps
                || LongTermCopyUses.AuthoritiesOf(signature.ArchiveStampTokens(), certificates, data, listed) is not { } archive)
            {
                return null;
            }

            // The earliest time-stamp proves when the certificate was used; without one it is judged as of the moment before its end.
            var proof = (stamps.Count > 0 ? stamps : archive).MinBy(static s => s.At);
            var used = proof?.At ?? new DateTimeOffset(signer.NotAfter).AddSeconds(-1).ToUniversalTime();
            var own = new LongTermCopySubject(signer, certificates, used, data.Covers(signer), IsStampAuthority: false);
            return new LongTermCopyUses([own, .. stamps, .. archive], LongTermCopyUses.NewestOf(own, stamps, archive), archive.Count, 1);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }
}
