using ODC.Modules.Documents.CaseFiles.Preservation.Copies.Domain;
using ODC.Modules.Documents.CaseFiles.Preservation.Services;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Signing.Services;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Copies.Services;

/// <summary>
/// Extends an ASiC container: the signature files inside get the archival form of their own kind, and the container is written again
/// around them with every other entry as it was (<see cref="AsicContainer"/>). ASiC-S and ASiC-E with XAdES, and ASiC-S with CAdES; an
/// ASiC-E with CAdES is not extended, for the standard gives it an archive manifest of its own there
/// (ETSI EN 319 162-1), which the cabinet neither writes nor verifies.
/// </summary>
/// <param name="file">Extends the signature files inside.</param>
/// <param name="inspector">Verifies a signed file.</param>
/// <param name="time">The clock.</param>
internal sealed class AsicCopyBuilder(ISignatureCopyFile file, ISignatureInspector inspector, TimeProvider time) : ILongTermCopyBuilder
{
    /// <inheritdoc />
    public LongTermCopyForm Form => file.Kind == SignatureFormat.CAdES ? LongTermCopyForm.AsicCadesArchiveV3 : LongTermCopyForm.AsicXadesArchiveTimeStamp;

    /// <inheritdoc />
    public bool Handles(SignatureFormat format, SignatureFormat? inside)
        => inside == file.Kind && (format == SignatureFormat.AsicS || (format == SignatureFormat.AsicE && inside == SignatureFormat.XAdES));

    /// <inheritdoc />
    public async Task<LongTermCopyReading> ReadAsync(byte[] content, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (Open(content) is not { } container)
        {
            return LongTermCopyReading.Refused(LongTermCopyFailure.Unreadable);
        }

        var uses = new List<LongTermCopyUses>();
        foreach (var part in container.Parts.Where(IsSignatures))
        {
            var (found, failure) = await file.ReadAsync(part.Content, cancellationToken);
            if (found is null)
            {
                return LongTermCopyReading.Refused(failure ?? LongTermCopyFailure.Unreadable);
            }

            uses.Add(found);
        }

        return LongTermCopyUses.Together(uses).ToReading();
    }

    /// <inheritdoc />
    public async Task<LongTermCopyOutcome> ExtendAsync(LongTermCopySource source, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (Open(source.Content) is not { } container)
        {
            return LongTermCopyOutcome.Refused(LongTermCopyFailure.Unreadable);
        }

        var extended = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        var stamps = new List<TimeStampAnswer>();
        foreach (var part in container.Parts.Where(IsSignatures))
        {
            var outcome = await file.ExtendAsync(source with { Content = part.Content }, container.Files, cancellationToken);
            if (outcome.Content is not { } content)
            {
                return outcome;
            }

            extended.Add(part.Name, content);
            stamps.AddRange(outcome.Stamps);
        }

        return LongTermCopyOutcome.Made(container.With(extended).Write(), stamps);
    }

    /// <inheritdoc />
    public async Task<bool> CheckAsync(byte[] previous, byte[] content, byte[]? document, TimeStampAnswer stamp, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(previous);
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(stamp);

        // The new container is exactly what would be written of its entries: none beside them, the media type first, nothing else
        // in the file. And every entry but the signature files is the earlier one, as it was packed.
        if (stamp.Stamp is not { } expected || Open(previous) is not { } before || Open(content) is not { } after
            || !after.Write().AsSpan().SequenceEqual(content)
            || before.Parts.Count != after.Parts.Count
            || !before.Parts.Zip(after.Parts).All(pair => IsSignatures(pair.First) ? pair.First.Name == pair.Second.Name : pair.First.IsSameAs(pair.Second)))
        {
            return false;
        }

        var stamps = new List<CadesCopyStamp>();
        foreach (var (was, now) in before.Parts.Zip(after.Parts).Where(pair => IsSignatures(pair.First)))
        {
            if (await file.CheckAsync(was.Content, now.Content, after.Files, cancellationToken) is not { } found)
            {
                return false;
            }

            stamps.AddRange(found);
        }

        return LongTermCopyChecks.EndsFirst(stamps, expected)
            && await LongTermCopyChecks.KeepsSignaturesAsync(inspector, "document.zip", previous, content, null, time.GetUtcNow(), cancellationToken);
    }

    /// <summary>
    /// Opens a container this builder extends: of a format it handles, with signature files of its kind alone.
    /// </summary>
    /// <param name="content">The file.</param>
    /// <returns>The container, or <see langword="null"/>.</returns>
    private AsicContainer? Open(byte[] content)
    {
        var isCades = file.Kind == SignatureFormat.CAdES;
        var container = AsicContainer.Read(content, SignatureFormat.AsicS) ?? (isCades ? null : AsicContainer.Read(content, SignatureFormat.AsicE));
        if (container is null || container.HoldsCades != isCades || container.HoldsXades == isCades || container.Files.Count == 0)
        {
            return null;
        }

        return isCades && container.Files.Count != 1 ? null : container;
    }

    /// <summary>
    /// Whether an entry is a signature file of the kind extended.
    /// </summary>
    /// <param name="part">The entry.</param>
    /// <returns>Whether it is.</returns>
    private bool IsSignatures(AsicPart part) => file.Kind == SignatureFormat.CAdES ? AsicEntries.IsCadesSignature(part.Name) : AsicEntries.IsXadesSignatures(part.Name);
}
