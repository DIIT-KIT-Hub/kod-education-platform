using ODC.Modules.Documents.Documents.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.SignerGroups.Queries.SearchRouteAddressees;

/// <summary>
/// Finds the positions somebody holds and the groups a step of a route may be addressed to.
/// </summary>
/// <param name="Term">A part of the name.</param>
[RequirePermission(Permissions.Documents.Create)]
public sealed record SearchRouteAddresseesQuery(string? Term) : IQuery<IReadOnlyList<RouteAddresseeDto>>;
