using ODC.Modules.Documents.CaseFiles.Preservation.Copies.Domain;
using ODC.Modules.Documents.CaseFiles.Preservation.Services;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Signing.Services;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Copies.Services;

/// <summary>
/// Extends a CAdES file (<see cref="CadesCopyFile"/>).
/// </summary>
/// <param name="verifier">Checks a copy against the file it was made of.</param>
/// <param name="inspector">Verifies a signed file.</param>
/// <param name="trust">The trust list, which holds the certificates of the time-stamping services.</param>
/// <param name="time">The clock.</param>
internal sealed class CadesCopyBuilder(ICadesCopyVerifier verifier, ISignatureInspector inspector, ICertificateTrust trust, TimeProvider time) : ILongTermCopyBuilder
{
    /// <summary>
    /// What extends the file.
    /// </summary>
    private readonly CadesCopyFile _file = new(verifier, trust);

    /// <inheritdoc />
    public LongTermCopyForm Form => LongTermCopyForm.CadesArchiveV3;

    /// <inheritdoc />
    public bool Handles(SignatureFormat format, SignatureFormat? inside) => format == SignatureFormat.CAdES;

    /// <inheritdoc />
    public async Task<LongTermCopyReading> ReadAsync(byte[] content, CancellationToken cancellationToken)
    {
        var (uses, failure) = await _file.ReadAsync(content, cancellationToken);
        return uses?.ToReading() ?? LongTermCopyReading.Refused(failure ?? LongTermCopyFailure.Unreadable);
    }

    /// <inheritdoc />
    public Task<LongTermCopyOutcome> ExtendAsync(LongTermCopySource source, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        return _file.ExtendAsync(source, LongTermCopyChecks.FilesOf(source.Document), cancellationToken);
    }

    /// <inheritdoc />
    public async Task<bool> CheckAsync(byte[] previous, byte[] content, byte[]? document, TimeStampAnswer stamp, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(previous);
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(stamp);
        if (stamp.Stamp is not { } expected
            || await _file.CheckAsync(previous, content, LongTermCopyChecks.FilesOf(document), cancellationToken) is not { } stamps
            || !LongTermCopyChecks.EndsFirst(stamps, expected))
        {
            return false;
        }

        var original = document is null ? null : new InspectedFile("document", document);
        return await LongTermCopyChecks.KeepsSignaturesAsync(inspector, "document.p7s", previous, content, original, time.GetUtcNow(), cancellationToken);
    }
}
