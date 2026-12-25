using ODC.Modules.Documents.Appeals.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Appeals.Queries.SearchAppeals;

/// <summary>
/// Lists the appeals the user reads.
/// </summary>
/// <param name="Filter">The list, its filters and its page.</param>
[RequirePermission(Permissions.Documents.View, Permissions.Appeals.View, Permissions.Appeals.Manage)]
public sealed record SearchAppealsQuery(AppealSearchRequestDto Filter) : IQuery<Result<PagedResult<AppealListItemDto>>>;
