using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.Resolutions.Domain;

/// <summary>
/// A document a report names as its answer. It gives nobody access: whoever does not see the document is not told of it.
/// </summary>
public sealed class ResolutionAnswer : Entity
{
    /// <summary>
    /// The most documents of one report.
    /// </summary>
    public const int MaxPerReport = 10;

    /// <summary>
    /// Initializes a new instance of the <see cref="ResolutionAnswer"/> class.
    /// </summary>
    /// <param name="assigneeId">The part of the resolution.</param>
    /// <param name="documentId">The document.</param>
    internal ResolutionAnswer(Guid assigneeId, Guid documentId)
    {
        AssigneeId = assigneeId;
        DocumentId = documentId;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ResolutionAnswer"/> class for EF Core materialization.
    /// </summary>
    private ResolutionAnswer()
    {
    }

    /// <summary>
    /// Gets the part of the resolution the report is about.
    /// </summary>
    public Guid AssigneeId { get; private set; }

    /// <summary>
    /// Gets the document.
    /// </summary>
    public Guid DocumentId { get; private set; }
}
