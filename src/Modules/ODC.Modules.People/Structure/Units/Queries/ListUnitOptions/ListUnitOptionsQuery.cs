using ODC.SharedKernel.Access;
using ODC.SharedKernel.Dtos;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.People.Structure.Units.Queries.ListUnitOptions;

/// <summary>
/// The units an administrative permission reaches, as the options of a select: the structure asks with its own, the users with theirs.
/// </summary>
/// <param name="Permission">The administrative permission, e.g. <c>users.manage</c>.</param>
[RequirePermission(Permissions.Structure.Manage, Permissions.Users.View, Permissions.Users.Manage)]
public sealed record ListUnitOptionsQuery(string Permission) : IQuery<IReadOnlyList<UnitOptionDto>>;
