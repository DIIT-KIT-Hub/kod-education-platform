using ODC.SharedKernel.Auditing;

namespace ODC.Modules.Documents.DocumentTypes.Domain;

/// <summary>
/// The last number a document type with its own numbers gave in a year. One statement in the transaction that registers the
/// document moves it, so a refused document leaves no gap; the number itself is in the audit entry of the document.
/// </summary>
[AuditIgnore]
public sealed class DocumentTypeCounter
{
    /// <summary>
    /// Initializes a new instance of the <see cref="DocumentTypeCounter"/> class for EF Core materialization.
    /// </summary>
    private DocumentTypeCounter()
    {
    }

    /// <summary>
    /// Gets the type.
    /// </summary>
    public Guid TypeId { get; private set; }

    /// <summary>
    /// Gets the Kyiv year.
    /// </summary>
    public int Year { get; private set; }

    /// <summary>
    /// Gets the last number given.
    /// </summary>
    public long LastNumber { get; private set; }
}
