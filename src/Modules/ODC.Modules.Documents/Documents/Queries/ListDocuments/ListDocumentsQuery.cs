using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Queries.ListDocuments;

/// <summary>
/// Paging and filter parameters of the document registry.
/// </summary>
[RequirePermission(Permissions.Documents.View)]
public sealed record ListDocumentsQuery : PageRequest, IQuery<Result<PagedResult<DocumentListItemDto>>>
{
    /// <summary>
    /// How many documents a list may leave out.
    /// </summary>
    public const int MaxExcluded = 50;

    /// <summary>
    /// Gets the list scope (every visible document when not given).
    /// </summary>
    public DocumentScope? Scope { get; init; }

    /// <summary>
    /// Gets the status filter.
    /// </summary>
    public DocumentStatus? Status { get; init; }

    /// <summary>
    /// Gets the type filter.
    /// </summary>
    public Guid? TypeId { get; init; }

    /// <summary>
    /// Gets the tags filter: the documents that have every one of them.
    /// </summary>
    [Display(Name = "Теги")]
    [MaxLength(DocumentTag.MaxPerDocument)]
    public string[]? Tags { get; init; }

    /// <summary>
    /// Gets whether to list only the documents the user signed this month (Kyiv time), as the home page counts them: the
    /// archived ones too, since they were signed all the same.
    /// </summary>
    public bool? SignedThisMonth { get; init; }

    /// <summary>
    /// Gets the first Kyiv day of registration.
    /// </summary>
    public DateOnly? CreatedFrom { get; init; }

    /// <summary>
    /// Gets the last Kyiv day of registration (inclusive).
    /// </summary>
    public DateOnly? CreatedTo { get; init; }

    /// <summary>
    /// Gets the author filter (not for guests).
    /// </summary>
    public Guid? AuthorId { get; init; }

    /// <summary>
    /// Gets the unit filter: the documents of the unit and of the units under it (not for guests).
    /// </summary>
    public Guid? UnitId { get; init; }

    /// <summary>
    /// Gets the participant filter: the documents whose route names the person (not for guests).
    /// </summary>
    public Guid? ParticipantId { get; init; }

    /// <summary>
    /// Gets the counterparty filter: the documents that name it (not for guests).
    /// </summary>
    public Guid? CounterpartyId { get; init; }

    /// <summary>
    /// Gets the case filter: the documents filed into it, the archived ones too (not for guests).
    /// </summary>
    public Guid? CaseFileId { get; init; }

    /// <summary>
    /// Gets whether to list only the documents that wait for somebody whose deadline has passed.
    /// </summary>
    public bool? Overdue { get; init; }

    /// <summary>
    /// Gets whether to list only the documents with a resolution that waits for the user's report.
    /// </summary>
    public bool? WithMyResolutions { get; init; }

    /// <summary>
    /// Gets whether annexes have rows of their own beside their main documents (not when not given).
    /// </summary>
    public bool? ShowAnnexes { get; init; }

    /// <summary>
    /// Gets whether the search looks into the texts of the files too, not only at the titles and the numbers (not for
    /// guests).
    /// </summary>
    public bool? Content { get; init; }

    /// <summary>
    /// Gets the origin filter: the documents made in the cabinet or those signed elsewhere and brought in.
    /// </summary>
    public DocumentOrigin? Origin { get; init; }

    /// <summary>
    /// Gets the documents to leave out, such as the one a picker is opened from.
    /// </summary>
    [Display(Name = "Вилучені документи")]
    [MaxLength(MaxExcluded)]
    public Guid[]? Exclude { get; init; }
}
