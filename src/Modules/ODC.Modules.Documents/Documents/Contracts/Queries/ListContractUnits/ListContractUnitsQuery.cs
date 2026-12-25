using ODC.SharedKernel.Access;
using ODC.SharedKernel.Dtos;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Contracts.Queries.ListContractUnits;

/// <summary>
/// The units the user may make responsible for a contract.
/// </summary>
[RequirePermission(Permissions.Documents.Create, Permissions.Documents.Manage)]
public sealed record ListContractUnitsQuery : IQuery<IReadOnlyList<UnitOptionDto>>;
