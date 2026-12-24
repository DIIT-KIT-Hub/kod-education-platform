using ODC.Modules.Integrations.ApiKeys.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Integrations.ApiKeys.Commands.CreateApiKey;

/// <summary>
/// Creates an API key of the current user in this organization.
/// </summary>
/// <param name="Name">The name.</param>
/// <param name="Scopes">The codes of the permissions it may use.</param>
/// <param name="LifetimeDays">In how many days it ends.</param>
[RequirePermission(Permissions.Integrations.Use)]
[RequiresStepUp]
public sealed record CreateApiKeyCommand(string Name, IReadOnlyList<string> Scopes, int LifetimeDays) : ICommand<Result<CreatedApiKeyDto>>;
