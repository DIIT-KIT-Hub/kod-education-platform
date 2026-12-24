using ODC.Modules.Integrations.ApiKeys.Dtos;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Integrations.ApiKeys.Queries.ListApiKeys;

/// <summary>
/// Lists the current user's own API keys, of all their organizations.
/// </summary>
[NoPermission("One's own keys: whoever may no longer create any still sees and revokes those they have.")]
public sealed record ListApiKeysQuery : IQuery<IReadOnlyList<ApiKeyDto>>;
