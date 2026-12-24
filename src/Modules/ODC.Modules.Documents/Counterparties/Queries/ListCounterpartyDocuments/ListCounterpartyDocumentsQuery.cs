using ODC.Modules.Documents.Documents.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Counterparties.Queries.ListCounterpartyDocuments;

/// <summary>
/// The documents that name a counterparty, of those the current user sees and as they see them.
/// </summary>
/// <param name="Id">The counterparty.</param>
/// <param name="Archive">Whether to list the archived documents instead of the others.</param>
/// <param name="Paging">The page and the sorting of the register.</param>
[RequirePermission(Permissions.Documents.Create, Permissions.Counterparties.Manage)]
public sealed record ListCounterpartyDocumentsQuery(Guid Id, bool Archive, PageRequest Paging) : IQuery<Result<PagedResult<DocumentListItemDto>>>;
