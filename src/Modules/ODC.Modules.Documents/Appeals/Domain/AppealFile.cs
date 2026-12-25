using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.Appeals.Domain;

/// <summary>
/// A received document of an appeal: the scan of a letter, its annexes. It is an ordinary incoming document of the cabinet,
/// which the appeal opens to its executor.
/// </summary>
public sealed class AppealFile : Entity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AppealFile"/> class.
    /// </summary>
    /// <param name="appealId">The appeal.</param>
    /// <param name="documentId">The document.</param>
    /// <param name="linkedById">Who added it.</param>
    /// <param name="linkedAt">When.</param>
    internal AppealFile(Guid appealId, Guid documentId, Guid linkedById, DateTimeOffset linkedAt)
    {
        AppealId = appealId;
        DocumentId = documentId;
        LinkedById = linkedById;
        LinkedAt = linkedAt;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="AppealFile"/> class for EF Core materialization.
    /// </summary>
    private AppealFile()
    {
    }

    /// <summary>
    /// Gets the appeal.
    /// </summary>
    public Guid AppealId { get; private set; }

    /// <summary>
    /// Gets the document.
    /// </summary>
    public Guid DocumentId { get; private set; }

    /// <summary>
    /// Gets who added it.
    /// </summary>
    public Guid LinkedById { get; private set; }

    /// <summary>
    /// Gets when it was added: the executor reads of the document what happened since.
    /// </summary>
    public DateTimeOffset LinkedAt { get; private set; }
}
