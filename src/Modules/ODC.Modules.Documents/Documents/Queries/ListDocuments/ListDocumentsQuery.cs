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
    /// Gets the list scope (every visible document when not given).
    /// </summary>
    public DocumentScope? Scope { get; init; }

    /// <summary>
    /// Gets the status filter.
    /// </summary>
    public DocumentStatus? Status { get; init; }

    /// <summary>
    /// Gets the kind filter.
    /// </summary>
    public DocumentKind? Kind { get; init; }
}
