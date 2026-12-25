using System.Text.Json;
using ODC.Modules.People.Contracts.Dtos;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Integrations.Scim.Protocol.Commands.PatchScimUser;

/// <summary>
/// Changes some attributes of an account.
/// </summary>
/// <param name="ConnectionId">The connection the request was authenticated with.</param>
/// <param name="Id">The account.</param>
/// <param name="IfMatch">The version the request was made from, if it names one.</param>
/// <param name="Body">The operations.</param>
[NoPermission("A provisioning connection has no account: its token opens these addresses alone, and what it may touch is decided for every account.")]
public sealed record PatchScimUserCommand(Guid ConnectionId, Guid Id, string? IfMatch, JsonElement Body) : ICommand<Result<ProvisionedAccountDto>>;
