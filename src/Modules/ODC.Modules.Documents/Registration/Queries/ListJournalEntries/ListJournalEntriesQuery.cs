using ODC.Modules.Documents.Registration.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Registration.Queries.ListJournalEntries;

/// <summary>
/// A page of the book of a journal.
/// </summary>
/// <param name="JournalId">The journal.</param>
/// <param name="Filter">The page and the filters.</param>
[RequirePermission(Permissions.Documents.Register, Permissions.Documents.Manage)]
public sealed record ListJournalEntriesQuery(Guid JournalId, JournalFilterDto Filter) : IQuery<Result<PagedResult<JournalEntryDto>>>;
