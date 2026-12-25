using ODC.SharedKernel.Access;
using ODC.SharedKernel.Dtos;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.CaseFiles.Queries.ListCaseFileUnits;

/// <summary>
/// The active units the user keeps the cases of, in the order of the structure.
/// </summary>
[RequirePermission(Permissions.Documents.KeepCaseFiles)]
public sealed record ListCaseFileUnitsQuery : IQuery<IReadOnlyList<UnitOptionDto>>;
