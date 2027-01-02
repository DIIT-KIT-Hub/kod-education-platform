using ODC.Modules.Documents.Signing.Services;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Copies.Services;

/// <summary>
/// What every builder of copies with a time-stamp of each signature checks alike.
/// </summary>
internal static class LongTermCopyChecks
{
    /// <summary>
    /// The signed document of a signature file as the list of its files.
    /// </summary>
    /// <param name="document">The document, or <see langword="null"/>.</param>
    /// <returns>The files.</returns>
    public static IReadOnlyList<(string? Name, byte[] Data)> FilesOf(byte[]? document) => document is null ? [] : [(null, document)];

    /// <summary>
    /// Whether a time-stamp is the one of several whose authority's certificate ends first, by which the renewal is planned. Without
    /// the end of a certificate (a national algorithm) it could not be planned at all.
    /// </summary>
    /// <param name="stamps">The time-stamps found in the new version.</param>
    /// <param name="expected">The time-stamp.</param>
    /// <returns>Whether it is.</returns>
    public static bool EndsFirst(IReadOnlyList<CadesCopyStamp> stamps, TimeStamp expected)
    {
        ArgumentNullException.ThrowIfNull(stamps);
        ArgumentNullException.ThrowIfNull(expected);
        return stamps.Count > 0
            && stamps.All(static s => s.AuthorityValidTo is not null)
            && stamps.Min(static s => s.AuthorityValidTo) == new DateTimeOffset(expected.Authority.NotAfter)
            && stamps.Any(s => s.At == expected.At);
    }

    /// <summary>
    /// Whether the verifier finds the same signers in both versions, each no worse than before.
    /// </summary>
    /// <param name="inspector">The verifier.</param>
    /// <param name="name">The name of the file, which tells its kind.</param>
    /// <param name="previous">The version before.</param>
    /// <param name="content">The new version.</param>
    /// <param name="original">The signed document when it is not in the file.</param>
    /// <param name="now">The current moment.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether it does.</returns>
    public static async Task<bool> KeepsSignaturesAsync(
        ISignatureInspector inspector,
        string name,
        byte[] previous,
        byte[] content,
        InspectedFile? original,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(inspector);
        var was = await inspector.InspectAsync(new SignedContainer(name, previous, original, now), cancellationToken);
        var found = await inspector.InspectAsync(new SignedContainer(name, content, original, now), cancellationToken);
        return was.IsSuccess && found.IsSuccess && found.Value.Signatures.Count == was.Value.Signatures.Count
            && was.Value.Signatures.Zip(found.Value.Signatures).All(static pair =>
                pair.First.Certificate == pair.Second.Certificate && pair.First.IsSeal == pair.Second.IsSeal && pair.Second.Verdict <= pair.First.Verdict);
    }
}
