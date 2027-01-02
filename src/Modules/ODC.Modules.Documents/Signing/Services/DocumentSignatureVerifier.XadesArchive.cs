using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Signing.Services;

/// <content>
/// The archive time-stamps of XAdES (<c>xadesv141:ArchiveTimeStamp</c>, ETSI EN 319 132-1 §5.5.2): what each stamps is computed again
/// from the file (<see cref="XadesSignature.ArchiveInput"/>), and its token is verified like every time-stamp. The check of a
/// long-term copy (<see cref="IXadesCopyVerifier"/>) stands here too.
/// </content>
internal sealed partial class DocumentSignatureVerifier : IXadesCopyVerifier
{
    /// <inheritdoc />
    public async Task<Result<XadesCopy>> CheckCopyAsync(XadesCopyEvidence evidence, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(evidence);
        var budget = xadesInspection.Budget(evidence.Files.Sum(static f => (long)f.Data.Length));
        var (check, read) = await xadesInspection.RunAsync(budget, () => ReadCopy(evidence, budget), cancellationToken);
        if (check != XadesCheck.Done || read is null)
        {
            return XmlRefusal(check);
        }

        if (!read.IsSuccess)
        {
            return read.Error;
        }

        if (CheckCarried(read.Value.Carried) is { } foreign)
        {
            return foreign;
        }

        var stamps = new List<CadesCopyStamp>();
        foreach (var input in read.Value.Inputs)
        {
            var (stamp, refusal) = await CheckXmlArchiveStampAsync(input, evidence.Priority, cancellationToken);
            if (stamp is null)
            {
                return refusal ?? BrokenArchiveStamp();
            }

            stamps.Add(stamp);
        }

        return new XadesCopy(read.Value.Addition, stamps);
    }

    /// <summary>
    /// Reads a copy within the budget: what it adds, whether its signatures sign the files, and what its new time-stamps must stamp.
    /// </summary>
    /// <param name="evidence">The copy.</param>
    /// <param name="budget">The budget of the check.</param>
    /// <returns>What was read, or the refusal.</returns>
    /// <exception cref="XadesLimitException">The XML goes beyond a limit.</exception>
    private static Result<XmlCopy> ReadCopy(XadesCopyEvidence evidence, XadesBudget budget)
    {
        if (XadesAddition.Between(evidence.Original, evidence.Copy, budget) is not { } addition)
        {
            return NotACopy();
        }

        var (signatures, _) = XadesArchiveStamp.ReadAll(evidence.Copy, budget);
        if (signatures is null || signatures.Count != addition.Insertions.Count)
        {
            return Unreadable();
        }

        var inputs = new List<XadesArchiveInput>(signatures.Count);
        foreach (var signature in signatures)
        {
            if (signature.Bind(evidence.Files) is not { } binding || !binding.SignsTheFiles(budget) || signature.Cover(binding) is null)
            {
                return OtherDocument();
            }

            // The addition ends with the new time-stamp, so the last one is it, and it stands after everything else.
            if (signature.ArchiveStamps is not [.., var last] || signature.ReadArchiveStamp(binding, last) is not { } input)
            {
                return BrokenArchiveStamp();
            }

            inputs.Add(input);
        }

        return new XmlCopy(addition, inputs, XadesSignature.CertificatesWithin(signatures[0].Element.OwnerDocument.DocumentElement!, budget));
    }

    /// <summary>
    /// Verifies one archive time-stamp of a XAdES signature: its imprint is that of the bytes the standard names, and its token
    /// is one of a recognised service.
    /// </summary>
    /// <param name="input">The token and the bytes.</param>
    /// <param name="priority">Whose turn comes first for the provider's library.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The time-stamp, or the refusal.</returns>
    private async Task<(CadesCopyStamp? Stamp, Error? Refusal)> CheckXmlArchiveStampAsync(XadesArchiveInput input, NationalSignaturePriority priority, CancellationToken cancellationToken)
    {
        if (TimeStampTokens.IsNational(input.Token) is not { } isNational || TimeStampTokens.StatedImprintOf(input.Token) is not { } stated
            || (!isNational && !Sha2.ContainsKey(stated.Algorithm)))
        {
            return (null, BrokenArchiveStamp());
        }

        var (at, validTo, refusal) = await JudgeArchiveTokenAsync(input.Token, isNational ? null : stated.Algorithm, input.Covered, priority, cancellationToken);
        return refusal is null ? (new CadesCopyStamp(at, validTo), null) : (null, refusal);
    }

    /// <summary>
    /// Whether a XAdES signature holds an archive time-stamp of a recognised service over the bytes the standard names. One over
    /// anything else is no archive time-stamp: it raises no level, and nothing is refused for it.
    /// </summary>
    /// <param name="xml">The signature.</param>
    /// <param name="priority">Whose turn comes first for the provider's library.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether it does; when it does not, whether one matched but is of a service that is not recognised; and the refusal
    /// while the server is busy, since the level would otherwise depend on the moment.</returns>
    private async Task<(bool Archived, bool Unrecognised, Error? Problem)> IsArchivedAsync(XmlSigned xml, NationalSignaturePriority priority, CancellationToken cancellationToken)
    {
        var signature = xml.Signature;
        var unrecognised = false;

        // The newest first: it protects the earlier ones, and one that counts is enough.
        foreach (var stamp in signature.ArchiveStamps.Reverse().Take(XadesArchive.MaxStamps))
        {
            var (check, input) = await xadesInspection.RunAsync(signature.Budget, () => signature.ReadArchiveStamp(xml.Binding, stamp), cancellationToken);
            if (check == XadesCheck.Busy)
            {
                return (false, unrecognised, XmlRefusal(check));
            }

            if (check == XadesCheck.TooComplex)
            {
                break;
            }

            if (input is null)
            {
                continue;
            }

            var (found, refusal) = await CheckXmlArchiveStampAsync(input, priority, cancellationToken);
            if (found is not null)
            {
                return (true, false, null);
            }

            unrecognised |= refusal?.Code == "signature_timestamp_untrusted";
        }

        return (false, unrecognised, null);
    }

    /// <summary>
    /// What was read of a copy.
    /// </summary>
    /// <param name="Addition">What it adds.</param>
    /// <param name="Inputs">The new time-stamp of each signature with the bytes it must stamp.</param>
    /// <param name="Carried">Every certificate the file carries, or <see langword="null"/> when one cannot be read.</param>
    private sealed record XmlCopy(XadesAddition Addition, List<XadesArchiveInput> Inputs, IReadOnlyList<byte[]>? Carried);
}
