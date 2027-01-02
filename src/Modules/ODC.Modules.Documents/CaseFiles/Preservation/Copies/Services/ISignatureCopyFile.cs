using ODC.Modules.Documents.CaseFiles.Preservation.Copies.Domain;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Signing.Services;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Copies.Services;

/// <summary>
/// Extends one file whose signatures each take an archive time-stamp of their own, whether it stands alone or inside an ASiC
/// container.
/// </summary>
internal interface ISignatureCopyFile
{
    /// <summary>
    /// Gets the kind of the signatures: CAdES or XAdES.
    /// </summary>
    SignatureFormat Kind { get; }

    /// <summary>
    /// Reads the uses of certificates in a file.
    /// </summary>
    /// <param name="content">The file.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The uses, or why the file is not extended.</returns>
    /// <exception cref="TimeoutException">The server is busy with other files.</exception>
    Task<(LongTermCopyUses? Uses, LongTermCopyFailure? Failure)> ReadAsync(byte[] content, CancellationToken cancellationToken);

    /// <summary>
    /// Makes the next version of a file.
    /// </summary>
    /// <param name="source">The file and what is added.</param>
    /// <param name="files">The signed files; of a CAdES signature that holds its document, possibly none.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The new version, or why there is none.</returns>
    /// <exception cref="TimeoutException">The server is busy with other files.</exception>
    Task<LongTermCopyOutcome> ExtendAsync(LongTermCopySource source, IReadOnlyList<(string? Name, byte[] Data)> files, CancellationToken cancellationToken);

    /// <summary>
    /// Checks that a version is the one before it with the archival form added to every signature and nothing else, and verifies the
    /// new time-stamps.
    /// </summary>
    /// <param name="previous">The version before.</param>
    /// <param name="content">The new version.</param>
    /// <param name="files">The signed files.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The new time-stamps, or <see langword="null"/> when the version may not be kept.</returns>
    Task<IReadOnlyList<CadesCopyStamp>?> CheckAsync(byte[] previous, byte[] content, IReadOnlyList<(string? Name, byte[] Data)> files, CancellationToken cancellationToken);
}
