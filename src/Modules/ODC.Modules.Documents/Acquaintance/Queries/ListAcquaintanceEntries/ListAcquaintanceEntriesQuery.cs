using ODC.Modules.Documents.Acquaintance.Domain;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Acquaintance.Queries.ListAcquaintanceEntries;

/// <summary>
/// Lists the people of a round by their names, a hundred a page.
/// </summary>
/// <param name="DocumentId">The document.</param>
/// <param name="RoundId">The round.</param>
/// <param name="UnitId">Only people of this unit.</param>
/// <param name="State">Only people in this state.</param>
/// <param name="Page">The page, from 1.</param>
[RequirePermission(Permissions.Documents.Create, Permissions.Documents.Manage, Permissions.Documents.Acquaint)]
public sealed record ListAcquaintanceEntriesQuery(Guid DocumentId, Guid RoundId, Guid? UnitId, AcquaintanceEntryState? State, int Page)
    : IQuery<Result<PagedResult<AcquaintanceEntryDto>>>;
