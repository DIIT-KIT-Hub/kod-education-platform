using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Integrations.ApiKeys.Commands.RevokeMemberApiKey;

/// <summary>
/// Revokes the API key of a person the current user administers.
/// </summary>
/// <param name="Id">The key.</param>
[RequirePermission(Permissions.Users.Manage)]
public sealed record RevokeMemberApiKeyCommand(Guid Id) : ICommand<Result>;
