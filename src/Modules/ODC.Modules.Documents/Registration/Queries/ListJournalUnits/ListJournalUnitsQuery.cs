using ODC.SharedKernel.Access;
using ODC.SharedKernel.Dtos;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Registration.Queries.ListJournalUnits;

/// <summary>
/// The units a journal may be limited to.
/// </summary>
[RequirePermission(Permissions.Documents.ManageJournals)]
public sealed record ListJournalUnitsQuery : IQuery<IReadOnlyList<UnitOptionDto>>;
