using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Integrations.ApiKeys.Commands.RevokeApiKey;

/// <summary>
/// Revokes one's own API key.
/// </summary>
/// <param name="Id">The key.</param>
[NoPermission("One's own key, and revoking only takes power away: what a person does in a hurry when a key leaked.")]
public sealed record RevokeApiKeyCommand(Guid Id) : ICommand<Result>;
