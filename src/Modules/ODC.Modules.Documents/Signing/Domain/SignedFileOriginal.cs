using ODC.Modules.Documents.Documents.Domain;
using ODC.SharedKernel.Auditing;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.Signing.Domain;

/// <summary>
/// A signed file kept beside a detached signature of <see cref="SignedFile"/> (the signature alone does not hold it).
/// </summary>
public sealed class SignedFileOriginal : Entity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SignedFileOriginal"/> class.
    /// </summary>
    /// <param name="signedFileId">The signed file it belongs to.</param>
    /// <param name="file">The stored file.</param>
    internal SignedFileOriginal(Guid signedFileId, StoredFile file)
    {
        SignedFileId = signedFileId;
        File = file;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="SignedFileOriginal"/> class for EF Core.
    /// </summary>
    private SignedFileOriginal()
    {
        File = null!;
    }

    /// <summary>
    /// Gets the signed file it belongs to.
    /// </summary>
    public Guid SignedFileId { get; private set; }

    /// <summary>
    /// Gets the stored file.
    /// </summary>
    [AuditMask]
    public StoredFile File { get; private set; }
}
