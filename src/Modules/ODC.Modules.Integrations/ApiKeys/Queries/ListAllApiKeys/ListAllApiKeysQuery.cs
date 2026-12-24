using ODC.Modules.Integrations.ApiKeys.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Integrations.ApiKeys.Queries.ListAllApiKeys;

/// <summary>
/// Lists the API keys that work in this organization, of the people the current user administers.
/// </summary>
[RequirePermission(Permissions.Users.Manage)]
public sealed record ListAllApiKeysQuery : IQuery<IReadOnlyList<ApiKeyDto>>;
