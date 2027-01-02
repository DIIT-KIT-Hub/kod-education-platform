using ODC.Modules.Documents.CaseFiles.Preservation.Copies.Domain;
using ODC.Modules.Documents.CaseFiles.Preservation.Services;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Signing.Services;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Copies.Services;

/// <summary>
/// Extends a standalone XAdES file (<see cref="XadesCopyFile"/>). The server needs the signed document beside it: the time-stamp covers
/// what the references of the signature point at.
/// </summary>
/// <param name="verifier">Checks a copy against the file it was made of.</param>
/// <param name="inspector">Verifies a signed file.</param>
/// <param name="trust">The trust list, which holds the certificates of the time-stamping services.</param>
/// <param name="national">Names the signer of a signature of the national algorithms.</param>
/// <param name="inspection">The server's limits of XML checks.</param>
/// <param name="time">The clock.</param>
internal sealed class XadesCopyBuilder(
    IXadesCopyVerifier verifier,
    ISignatureInspector inspector,
    ICertificateTrust trust,
    INationalSignatures national,
    XadesInspection inspection,
    TimeProvider time) : ILongTermCopyBuilder
{
    /// <summary>
    /// What extends the file.
    /// </summary>
    private readonly XadesCopyFile _file = new(verifier, trust, national, inspection);

    /// <inheritdoc />
    public LongTermCopyForm Form => LongTermCopyForm.XadesArchiveTimeStamp;

    /// <inheritdoc />
    public bool Handles(SignatureFormat format, SignatureFormat? inside) => format == SignatureFormat.XAdES;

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
        if (document is null || stamp.Stamp is not { } expected
            || await _file.CheckAsync(previous, content, LongTermCopyChecks.FilesOf(document), cancellationToken) is not { } stamps
            || !LongTermCopyChecks.EndsFirst(stamps, expected))
        {
            return false;
        }

        return await LongTermCopyChecks.KeepsSignaturesAsync(inspector, "document.xml", previous, content, new InspectedFile("document", document), time.GetUtcNow(), cancellationToken);
    }
}
