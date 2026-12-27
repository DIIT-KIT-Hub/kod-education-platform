using ODC.Modules.Documents.CaseFiles.Preservation.Copies.Domain;
using ODC.Modules.Documents.CaseFiles.Preservation.Services;
using ODC.Modules.Documents.Documents.Domain;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Copies.Services;

/// <summary>
/// Extends the files of one format: adds validation data and archive time-stamps without changing a byte of what was signed.
/// It asks nobody but the authority, through <see cref="LongTermCopySource.StampAsync"/>, and stores nothing.
/// </summary>
internal interface ILongTermCopyBuilder
{
    /// <summary>
    /// Gets how the builder extends a file.
    /// </summary>
    LongTermCopyForm Form { get; }

    /// <summary>
    /// Whether the builder extends signatures of a format.
    /// </summary>
    /// <param name="format">The format.</param>
    /// <param name="inside">The kind of signature inside an ASiC container; <see langword="null"/> for the other formats.</param>
    /// <returns>Whether it does.</returns>
    bool Handles(SignatureFormat format, SignatureFormat? inside);

    /// <summary>
    /// Reads whose validation data a file needs before it can be stamped.
    /// </summary>
    /// <param name="content">The current version of the file.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The certificates, or why the file is not extended.</returns>
    Task<LongTermCopyReading> ReadAsync(byte[] content, CancellationToken cancellationToken);

    /// <summary>
    /// Makes the next version of a file.
    /// </summary>
    /// <param name="source">The file and what is added.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The new version, or why there is none.</returns>
    Task<LongTermCopyOutcome> ExtendAsync(LongTermCopySource source, CancellationToken cancellationToken);

    /// <summary>
    /// Checks a new version with the server's verifier: everything of the version before is there, with the same signatures and
    /// document, and exactly the new time-stamp — or one of every signer — is added.
    /// </summary>
    /// <param name="previous">The version before.</param>
    /// <param name="content">The new version, as the storage gave it back.</param>
    /// <param name="document">The signed document of a detached signature.</param>
    /// <param name="stamp">The time-stamp the new version must have; of several, the one whose authority's certificate ends first.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether the version may be kept.</returns>
    Task<bool> CheckAsync(byte[] previous, byte[] content, byte[]? document, TimeStampAnswer stamp, CancellationToken cancellationToken);
}
