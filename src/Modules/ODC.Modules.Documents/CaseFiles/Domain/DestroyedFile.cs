using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.CaseFiles.Domain;

/// <summary>
/// A stored file of a destroyed document that is still to be deleted from the storage. It is written in the transaction that
/// removes the document and goes away once the file is gone, so a crash in between forgets no file.
/// </summary>
/// <param name="actId">The act.</param>
/// <param name="caseFileId">The case.</param>
/// <param name="storageKey">The key of the file.</param>
public sealed class DestroyedFile(Guid actId, Guid caseFileId, string storageKey) : Entity
{
    /// <summary>
    /// Gets the act.
    /// </summary>
    public Guid ActId { get; private set; } = actId;

    /// <summary>
    /// Gets the case.
    /// </summary>
    public Guid CaseFileId { get; private set; } = caseFileId;

    /// <summary>
    /// Gets the key of the file.
    /// </summary>
    public string StorageKey { get; private set; } = storageKey;
}
