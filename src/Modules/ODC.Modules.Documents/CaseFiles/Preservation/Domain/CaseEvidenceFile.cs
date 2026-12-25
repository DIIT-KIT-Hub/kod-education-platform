using ODC.SharedKernel.Auditing;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Domain;

/// <summary>
/// A file an evidence record covers. It only names the file: the document holds it, and a destruction neither asks this row
/// nor waits for it.
/// </summary>
[AuditIgnore]
public sealed class CaseEvidenceFile
{
    /// <summary>
    /// Initializes a new instance of the <see cref="CaseEvidenceFile"/> class.
    /// </summary>
    /// <param name="caseFileId">The case.</param>
    /// <param name="documentId">The document the file belongs to.</param>
    /// <param name="kind">What the file is.</param>
    /// <param name="storageKey">Where it is stored.</param>
    /// <param name="sha256">The registered SHA-256, in hexadecimal.</param>
    public CaseEvidenceFile(Guid caseFileId, Guid documentId, EvidenceObjectKind kind, string storageKey, string sha256)
    {
        CaseFileId = caseFileId;
        DocumentId = documentId;
        Kind = kind;
        StorageKey = storageKey;
        Sha256 = sha256;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="CaseEvidenceFile"/> class for EF Core materialization.
    /// </summary>
    private CaseEvidenceFile()
    {
        StorageKey = string.Empty;
        Sha256 = string.Empty;
    }

    /// <summary>
    /// Gets the case.
    /// </summary>
    public Guid CaseFileId { get; private set; }

    /// <summary>
    /// Gets the document the file belongs to.
    /// </summary>
    public Guid DocumentId { get; private set; }

    /// <summary>
    /// Gets what the file is.
    /// </summary>
    public EvidenceObjectKind Kind { get; private set; }

    /// <summary>
    /// Gets where the file is stored.
    /// </summary>
    public string StorageKey { get; private set; }

    /// <summary>
    /// Gets the registered SHA-256, in lower-case hexadecimal.
    /// </summary>
    public string Sha256 { get; private set; }

    /// <summary>
    /// Gets the digest the newest chain of the record holds for the file.
    /// </summary>
    public byte[] Digest { get; private set; } = [];

    /// <summary>
    /// Sets the digest of the newest chain.
    /// </summary>
    /// <param name="digest">The digest.</param>
    public void Hashed(byte[] digest)
    {
        ArgumentNullException.ThrowIfNull(digest);
        Digest = digest;
    }
}
