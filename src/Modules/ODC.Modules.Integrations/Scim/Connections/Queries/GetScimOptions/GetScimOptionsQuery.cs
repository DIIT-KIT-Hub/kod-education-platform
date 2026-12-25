using ODC.Modules.Integrations.Scim.Connections.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Integrations.Scim.Connections.Queries.GetScimOptions;

/// <summary>
/// Reads what the form of a new connection offers the administrator.
/// </summary>
[RequirePermission(Permissions.Users.Manage)]
public sealed record GetScimOptionsQuery : IQuery<ScimOptionsDto>;
