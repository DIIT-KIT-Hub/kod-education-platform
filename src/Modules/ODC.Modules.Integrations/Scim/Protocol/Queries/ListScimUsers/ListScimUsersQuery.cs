using ODC.Modules.People.Contracts.Dtos;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Integrations.Scim.Protocol.Queries.ListScimUsers;

/// <summary>
/// Lists the accounts a connection keeps.
/// </summary>
/// <param name="ConnectionId">The connection the request was authenticated with.</param>
/// <param name="Filter">The filter, if any.</param>
/// <param name="StartIndex">The place of the first one, from 1.</param>
/// <param name="Count">How many at most.</param>
[NoPermission("A provisioning connection has no account: its token opens these addresses alone, and it sees only the accounts it keeps.")]
public sealed record ListScimUsersQuery(Guid ConnectionId, string? Filter, int StartIndex, int Count) : IQuery<Result<ProvisionedPageDto>>;
