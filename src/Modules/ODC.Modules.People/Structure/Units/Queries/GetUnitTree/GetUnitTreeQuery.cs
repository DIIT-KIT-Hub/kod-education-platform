using ODC.Modules.People.Structure.Units.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.People.Structure.Units.Queries.GetUnitTree;

/// <summary>
/// The request.
/// </summary>
/// <param name="IncludeInactive">Whether inactive units are included.</param>
[RequirePermission(Permissions.Structure.View)]
public sealed record GetUnitTreeQuery(bool IncludeInactive) : IQuery<Result<IReadOnlyList<UnitTreeNodeDto>>>;
