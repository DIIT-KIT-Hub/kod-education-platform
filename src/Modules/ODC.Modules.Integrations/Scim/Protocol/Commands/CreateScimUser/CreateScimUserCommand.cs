using System.Text.Json;
using ODC.Modules.People.Contracts.Dtos;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Integrations.Scim.Protocol.Commands.CreateScimUser;

/// <summary>
/// Creates an account for a person of the organization's identity system.
/// </summary>
/// <param name="ConnectionId">The connection the request was authenticated with.</param>
/// <param name="Body">The resource.</param>
[NoPermission("A provisioning connection has no account: its token opens these addresses alone, and what it may touch is decided for every account.")]
public sealed record CreateScimUserCommand(Guid ConnectionId, JsonElement Body) : ICommand<Result<ProvisionedAccountDto>>;
