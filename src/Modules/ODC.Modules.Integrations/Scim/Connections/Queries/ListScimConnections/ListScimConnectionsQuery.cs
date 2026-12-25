using ODC.Modules.Integrations.Scim.Connections.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Integrations.Scim.Connections.Queries.ListScimConnections;

/// <summary>
/// Lists the provisioning connections of this organization the administrator manages.
/// </summary>
[RequirePermission(Permissions.Users.Manage)]
public sealed record ListScimConnectionsQuery : IQuery<IReadOnlyList<ScimConnectionDto>>;
