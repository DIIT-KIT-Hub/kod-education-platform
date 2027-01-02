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
    /// Gets what became of the check by the trusted lists of the EU; <see langword="null"/> when this signature is not checked so.
    /// </summary>
    public EuropeanCheckState? EuropeanCheck { get; private set; }

    /// <summary>
    /// Gets the main indication of that check, in the tool's words.
    /// </summary>
    public string? EuropeanIndication { get; private set; }

    /// <summary>
    /// Gets its sub-indication.
    /// </summary>
    public string? EuropeanSubIndication { get; private set; }

    /// <summary>
    /// Gets what the tool calls the qualification.
    /// </summary>
    public string? EuropeanQualification { get; private set; }

    /// <summary>
    /// Gets the format with the level the tool found.
    /// </summary>
    public string? EuropeanLevel { get; private set; }

    /// <summary>
    /// Gets the signing time the tool reports.
    /// </summary>
    public DateTimeOffset? EuropeanSignedAt { get; private set; }

    /// <summary>
    /// Gets what tells that time.
    /// </summary>
    public ImportTimeSource? EuropeanTimeSource { get; private set; }

    /// <summary>
    /// Takes what the check by the trusted lists of the EU concluded. The cabinet's own verdict stays as it is.
    /// </summary>
    /// <param name="state">What became of the check; <see langword="null"/>: this signature is not checked so.</param>
    /// <param name="findings">The conclusion, only of a check that was made.</param>
    internal void RecordEuropean(EuropeanCheckState? state, EuropeanFindings? findings)
    {
        if ((state == EuropeanCheckState.Made) != (findings is not null))
        {
            throw new ArgumentException("A check that was made has a conclusion, any other has none.", nameof(findings));
        }

        EuropeanCheck = state;
        EuropeanIndication = findings?.Indication;
        EuropeanSubIndication = findings?.SubIndication;
        EuropeanQualification = findings?.Qualification;
        EuropeanLevel = findings?.Level;
        EuropeanSignedAt = findings?.SignedAt;
        EuropeanTimeSource = findings?.TimeSource;
    }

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
