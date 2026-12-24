using ODC.Modules.Integrations.ApiKeys.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Integrations.ApiKeys.Queries.GetApiKeyOptions;

/// <summary>
/// Reads what the form of a new API key offers the current user.
/// </summary>
[RequirePermission(Permissions.Integrations.Use)]
public sealed record GetApiKeyOptionsQuery : IQuery<ApiKeyOptionsDto>;
