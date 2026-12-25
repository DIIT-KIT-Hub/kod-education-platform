using ODC.Modules.People.Contracts.Dtos;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Integrations.Scim.Protocol.Queries.GetScimUser;

/// <summary>
/// Reads an account a connection keeps.
/// </summary>
/// <param name="ConnectionId">The connection the request was authenticated with.</param>
/// <param name="Id">The account.</param>
[NoPermission("A provisioning connection has no account: its token opens these addresses alone, and it sees only the accounts it keeps.")]
public sealed record GetScimUserQuery(Guid ConnectionId, Guid Id) : IQuery<Result<ProvisionedAccountDto>>;
