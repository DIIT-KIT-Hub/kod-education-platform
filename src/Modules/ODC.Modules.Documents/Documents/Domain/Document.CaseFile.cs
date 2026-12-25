using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Documents.Documents.Domain;

/// <content>
/// The case a completed document is filed into.
/// </content>
public sealed partial class Document
{
    /// <summary>
    /// Gets the case the document is filed into.
    /// </summary>
    public Guid? CaseFileId { get; private set; }

    /// <summary>
    /// Gets when it was filed into its present case.
    /// </summary>
    public DateTimeOffset? FiledAt { get; private set; }

    /// <summary>
    /// Gets who filed it.
    /// </summary>
    public Guid? FiledById { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the work on the document is over, so it may be filed into a case: signed, approved or
    /// annulled, in the archive section too. A draft, a document on its route and a refused one are not.
    /// </summary>
    public bool CanBeFiled => (Status == DocumentStatus.Archived ? ArchivedFrom : Status) is DocumentStatus.Signed or DocumentStatus.Approved or DocumentStatus.Annulled;

    /// <summary>
    /// Files the document into a case, or moves it to another one.
    /// </summary>
    /// <param name="caseFileId">The case.</param>
    /// <param name="userId">Who files it.</param>
    /// <param name="moment">The current moment.</param>
    internal void FileInto(Guid caseFileId, Guid userId, DateTimeOffset moment)
    {
        if (!CanBeFiled)
        {
            throw new DomainException(Texts.T("До справи можна покласти лише підписаний або погоджений документ."));
        }

        CaseFileId = caseFileId;
        FiledAt = moment;
        FiledById = userId;
    }
}
