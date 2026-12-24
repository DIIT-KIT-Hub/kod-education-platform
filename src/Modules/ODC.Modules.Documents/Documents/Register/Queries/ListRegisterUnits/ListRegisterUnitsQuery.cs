using ODC.SharedKernel.Access;
using ODC.SharedKernel.Dtos;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Register.Queries.ListRegisterUnits;

/// <summary>
/// The units the documents the user sees are filed under, with the units above them, in tree order. A guest is offered
/// none.
/// </summary>
[RequirePermission(Permissions.Documents.View)]
public sealed record ListRegisterUnitsQuery : IQuery<IReadOnlyList<UnitOptionDto>>;
