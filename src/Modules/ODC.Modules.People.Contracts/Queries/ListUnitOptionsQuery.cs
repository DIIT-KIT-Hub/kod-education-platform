using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Models;
using ODC.SharedKernel.Security;

namespace ODC.Modules.People.Contracts.Queries;

/// <summary>
/// The request.
/// </summary>
/// <param name="Permission">The administrative permission, e.g. <c>users.manage</c>.</param>
[RequirePermission(Permissions.Structure.Manage, Permissions.Users.View, Permissions.Users.Manage, Permissions.News.Manage)]
public sealed record ListUnitOptionsQuery(string Permission) : IQuery<IReadOnlyList<UnitOptionDto>>;
