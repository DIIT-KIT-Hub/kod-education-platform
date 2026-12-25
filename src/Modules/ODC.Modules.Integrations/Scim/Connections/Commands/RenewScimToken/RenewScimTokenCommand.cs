using ODC.Modules.Integrations.Scim.Connections.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Integrations.Scim.Connections.Commands.RenewScimToken;

/// <summary>
/// Gives a connection a new token; the former one stops working at once.
/// </summary>
/// <param name="Id">The connection.</param>
/// <param name="LifetimeDays">For how many days the token works.</param>
[RequirePermission(Permissions.Users.Manage)]
[RequiresStepUp]
public sealed record RenewScimTokenCommand(Guid Id, int LifetimeDays) : ICommand<Result<ScimTokenDto>>;
