using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.CaseFiles.Queries.GetCaseInventory;

/// <summary>
/// The inventory of a case, without holes: a line for every document it holds or held, whatever the user may open. In the order
/// of registration unless sorted by <c>title</c>, <c>position</c>, <c>number</c> or <c>registered</c>.
/// </summary>
/// <param name="CaseFileId">The case.</param>
/// <param name="Paging">The paging and the order.</param>
[RequirePermission(Permissions.Documents.KeepCaseFiles, Permissions.Documents.Destroy)]
public sealed record GetCaseInventoryQuery(Guid CaseFileId, PageRequest Paging) : IQuery<Result<PagedResult<CaseInventoryItemDto>>>;
