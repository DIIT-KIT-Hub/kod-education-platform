using ODC.Modules.Documents.CaseFiles.Domain;
using ODC.Modules.Documents.CaseFiles.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.CaseFiles.Queries.ListCaseFiles;

/// <summary>
/// The nomenclature by year and index, narrowed by a part of an index or a title, the year and the state. Sorted by
/// <c>title</c>, <c>index</c>, <c>year</c>, <c>retention</c>, <c>until</c>, <c>documents</c> or <c>state</c> when asked.
/// </summary>
[RequirePermission(Permissions.Documents.View)]
public sealed record ListCaseFilesQuery : PageRequest, IQuery<PagedResult<CaseFileListItemDto>>
{
    /// <summary>
    /// Gets the year.
    /// </summary>
    public int? Year { get; init; }

    /// <summary>
    /// Gets the state.
    /// </summary>
    public CaseFileState? State { get; init; }

    /// <summary>
    /// Gets whether to list only the cases whose retention period is over and that no act names yet, the oldest first.
    /// </summary>
    public bool? Expired { get; init; }

    /// <summary>
    /// Gets whether to list only the cases the user keeps: those a document may be filed into.
    /// </summary>
    public bool? Kept { get; init; }
}
