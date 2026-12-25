using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Integrations.Scim.Protocol.Commands.RemoveScimUser;

/// <summary>
/// Lets an account of a connection go: blocked, without the position the connection gave, never deleted.
/// </summary>
/// <param name="ConnectionId">The connection the request was authenticated with.</param>
/// <param name="Id">The account.</param>
/// <param name="IfMatch">The version the request was made from, if it names one.</param>
[NoPermission("A provisioning connection has no account: its token opens these addresses alone, and what it may touch is decided for every account.")]
public sealed record RemoveScimUserCommand(Guid ConnectionId, Guid Id, string? IfMatch) : ICommand<Result>;
