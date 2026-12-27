using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.CaseFiles.Queries.ListDestructionActs;

/// <summary>
/// The acts of destruction the user works with, the latest first unless sorted by <c>name</c>, <c>prepared</c>,
/// <c>cases</c>, <c>documents</c>, <c>approvals</c> or <c>state</c>.
/// </summary>
[RequirePermission(Permissions.Documents.KeepCaseFiles, Permissions.Documents.Destroy)]
public sealed record ListDestructionActsQuery : PageRequest, IQuery<PagedResult<DestructionActListItemDto>>
{
    /// <summary>
    /// Gets whether to list only the acts that wait for an approval the user may give.
    /// </summary>
    public bool? AwaitingMe { get; init; }
}
