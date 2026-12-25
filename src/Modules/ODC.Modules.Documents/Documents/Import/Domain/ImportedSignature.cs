using ODC.Modules.Documents.Documents.Domain;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.Documents.Import.Domain;

/// <summary>
/// A signature of a document signed elsewhere, as the server found it. It names whoever its certificate names and no account
/// of the cabinet, and is never one of the document's own signatures.
/// </summary>
public sealed class ImportedSignature : Entity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ImportedSignature"/> class.
    /// </summary>
    /// <param name="importId">The import.</param>
    /// <param name="order">The place in the file, from 1.</param>
    /// <param name="findings">What was found.</param>
    internal ImportedSignature(Guid importId, int order, ImportedSignatureFindings findings)
    {
        ImportId = importId;
        Order = order;
        Certificate = findings.Certificate;
        Record(findings);
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ImportedSignature"/> class for EF Core.
    /// </summary>
    private ImportedSignature() => Certificate = null!;

    /// <summary>
    /// Gets the import.
    /// </summary>
    public Guid ImportId { get; private set; }

    /// <summary>
    /// Gets the place in the file, from 1.
    /// </summary>
    public int Order { get; private set; }

    /// <summary>
    /// Gets the certificate; the taxpayer number only by its last digits.
    /// </summary>
    public SignerCertificate Certificate { get; private set; }

    /// <summary>
    /// Gets a value indicating whether it is an electronic seal.
    /// </summary>
    public bool IsSeal { get; private set; }

    /// <summary>
    /// Gets the level, if it could be told.
    /// </summary>
    public string? Level { get; private set; }

    /// <summary>
    /// Gets the time of signing, if the file tells one.
    /// </summary>
    public DateTimeOffset? SignedAt { get; private set; }

    /// <summary>
    /// Gets what tells that time.
    /// </summary>
    public ImportTimeSource TimeSource { get; private set; }

    /// <summary>
    /// Gets the verdict.
    /// </summary>
    public ImportVerdict Verdict { get; private set; }

    /// <summary>
    /// Gets why it is not simply valid.
    /// </summary>
    public ImportReason Reason { get; private set; }

    /// <summary>
    /// Takes what a check found.
    /// </summary>
    /// <param name="findings">What was found.</param>
    internal void Record(ImportedSignatureFindings findings)
    {
        if (findings.Certificate != Certificate)
        {
            Certificate = findings.Certificate;
        }

        IsSeal = findings.IsSeal;
        Level = findings.Level;
        SignedAt = findings.SignedAt;
        TimeSource = findings.TimeSource;
        Verdict = findings.Verdict;
        Reason = findings.Reason;
    }
}
