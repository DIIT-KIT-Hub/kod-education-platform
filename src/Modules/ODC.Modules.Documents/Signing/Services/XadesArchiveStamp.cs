using System.Security.Cryptography;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// Adds the archival form to a file with XAdES signatures: validation data and an archive time-stamp of every signature, put between
/// the bytes of the file, which all stay. It asks nobody: the tokens are obtained between <see cref="Prepare"/> and
/// <see cref="Complete"/>.
/// </summary>
internal static class XadesArchiveStamp
{
    /// <summary>
    /// Puts the validation data into a file and computes what the time-stamps must stamp.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="files">The signed files with their names.</param>
    /// <param name="material">The validation data. Every signature gets what it does not hold itself: an archive time-stamp of one
    /// signature protects nothing of another.</param>
    /// <param name="digest">The digest of the time-stamps.</param>
    /// <param name="budget">The budget of the check.</param>
    /// <returns>The draft, or why there is none.</returns>
    /// <exception cref="XadesLimitException">The work goes beyond a limit.</exception>
    public static (XadesArchiveDraft? Draft, CadesArchiveRefusal? Refusal) Prepare(
        byte[] file,
        IReadOnlyList<(string? Name, byte[] Data)> files,
        CadesArchiveMaterial material,
        HashAlgorithmName digest,
        XadesBudget budget)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(material);
        ArgumentNullException.ThrowIfNull(budget);
        var answers = material.OcspAnswers.Select(CadesArchiveStamp.WholeAnswerOf).ToList();
        var whole = new XadesValues(material.Certificates, material.RevocationLists, [.. answers.OfType<byte[]>()]);
        if (answers.Contains(null) || !whole.AreSound)
        {
            return (null, CadesArchiveRefusal.MaterialInvalid);
        }

        var (signatures, refusal) = ReadAll(file, budget);
        if (signatures is null || XadesDocument.LayoutOf(file, budget) is not { } layout || layout.Signatures.Count != signatures.Count)
        {
            return (null, refusal ?? CadesArchiveRefusal.Unreadable);
        }

        if (signatures.Any(static s => s.ArchiveStamps.Count >= XadesArchive.MaxStamps))
        {
            return (null, CadesArchiveRefusal.TooMany);
        }

        var extended = layout.With([.. signatures.Select(s => MissingIn(s, whole))], budget);
        (signatures, refusal) = ReadAll(extended, budget);
        if (signatures is null)
        {
            return (null, refusal);
        }

        var method = XadesArchive.CanonicalizationMethod();
        var imprints = new List<byte[]>(signatures.Count);
        foreach (var signature in signatures)
        {
            // Nobody is asked for a time-stamp over a signature that does not stand: of another document, or one that the
            // data put into another signature of the file breaks.
            if (signature.Bind(files) is not { } binding || !binding.SignsTheFiles(budget) || !Stands(signature, binding))
            {
                return (null, CadesArchiveRefusal.OtherDocument);
            }

            if (signature.ArchiveInput(binding, null, method) is not { } input)
            {
                return (null, CadesArchiveRefusal.Unreadable);
            }

            budget.Processed(input.Length);
            imprints.Add(CryptographicOperations.HashData(digest, input));
        }

        return (new XadesArchiveDraft(file, extended, imprints), null);
    }

    /// <summary>
    /// Puts the time-stamps into a draft.
    /// </summary>
    /// <param name="draft">The draft.</param>
    /// <param name="tokens">The token of each signature.</param>
    /// <param name="budget">The budget of the check.</param>
    /// <returns>The file, or <see langword="null"/> when it does not hold the original character for character.</returns>
    /// <exception cref="XadesLimitException">The work goes beyond a limit.</exception>
    public static byte[]? Complete(XadesArchiveDraft draft, IReadOnlyList<byte[]> tokens, XadesBudget budget)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(tokens);
        ArgumentNullException.ThrowIfNull(budget);
        if (tokens.Count != draft.Imprints.Count || XadesDocument.LayoutOf(draft.Extended, budget) is not { } layout)
        {
            return null;
        }

        var file = layout.With([.. tokens.Select(static t => new XadesInsertion { Token = t })], budget);
        return XadesAddition.Between(draft.Original, file, budget) is null ? null : file;
    }

    /// <summary>
    /// Reads every signature of a file that may be extended.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="budget">The budget of the check.</param>
    /// <returns>The signatures in document order, or why the file is not extended.</returns>
    /// <exception cref="XadesLimitException">The file goes beyond a limit.</exception>
    public static (IReadOnlyList<XadesSignature>? Signatures, CadesArchiveRefusal? Refusal) ReadAll(byte[] file, XadesBudget budget)
    {
        if (XadesDocument.Load(file, budget) is not { Signatures.Count: > 0 } document)
        {
            return (null, CadesArchiveRefusal.Unreadable);
        }

        if (document.Signatures.Count > XadesArchive.MaxSignatures)
        {
            return (null, CadesArchiveRefusal.TooMany);
        }

        var signatures = new List<XadesSignature>(document.Signatures.Count);
        for (var i = 0; i < document.Signatures.Count; i++)
        {
            if (XadesSignature.Read(document, document.Signatures[i], i) is not { QualifyingProperties: not null } signature)
            {
                return (null, CadesArchiveRefusal.Unreadable);
            }

            if (signature.HasOlderArchiveStamp)
            {
                return (null, CadesArchiveRefusal.OlderForm);
            }

            if (signature.ArchiveStamps.Count > XadesArchive.MaxStamps)
            {
                return (null, CadesArchiveRefusal.TooMany);
            }

            signatures.Add(signature);
        }

        return (signatures, null);
    }

    /// <summary>
    /// Whether a signature stands over its files, as far as the server tells itself: one of the national algorithms only by what its
    /// references point at, for the provider's library verifies it with the finished copy.
    /// </summary>
    /// <param name="signature">The signature.</param>
    /// <param name="binding">What its references stand for.</param>
    /// <returns>Whether it does.</returns>
    /// <exception cref="XadesLimitException">The work goes beyond a limit.</exception>
    private static bool Stands(XadesSignature signature, XadesSignature.Binding binding)
        => signature.IsVerifiableHere ? signature.VerifyHere(binding) : signature.Cover(binding) is not null;

    /// <summary>
    /// The validation data a signature does not hold yet: as its values where it has none of that kind, else as the data of its
    /// time-stamps, since the standard allows the values once.
    /// </summary>
    /// <param name="signature">The signature.</param>
    /// <param name="wanted">The data.</param>
    /// <returns>The insertion.</returns>
    /// <exception cref="XadesLimitException">The work goes beyond a limit.</exception>
    private static XadesInsertion MissingIn(XadesSignature signature, XadesValues wanted)
    {
        var known = new HashSet<string>(StringComparer.Ordinal);
        if (signature.Signer is { } signer)
        {
            known.Add(Convert.ToHexString(signer.RawData));
        }

        known.UnionWith(signature.Carried.Select(static c => Convert.ToHexString(c.RawData)));
        known.UnionWith(signature.RevocationData().Select(static r => Convert.ToHexString(CadesArchiveStamp.WholeAnswerOf(r) ?? r)));
        var certificates = NotIn(known, wanted.Certificates);
        var lists = NotIn(known, wanted.RevocationLists);
        var answers = NotIn(known, wanted.OcspAnswers);
        var hasCertificates = signature.HoldsValues("CertificateValues");
        var hasRevocation = signature.HoldsValues("RevocationValues");
        return new XadesInsertion
        {
            Values = new XadesValues(hasCertificates ? [] : certificates, hasRevocation ? [] : lists, hasRevocation ? [] : answers),
            StampData = new XadesValues(hasCertificates ? certificates : [], hasRevocation ? lists : [], hasRevocation ? answers : []),
        };
    }

    /// <summary>
    /// The values that are not known yet, each once.
    /// </summary>
    /// <param name="known">What is known, which the values join.</param>
    /// <param name="values">The values.</param>
    /// <returns>The new ones.</returns>
    private static List<byte[]> NotIn(HashSet<string> known, IReadOnlyList<byte[]> values) => [.. values.Where(v => known.Add(Convert.ToHexString(v)))];
}
