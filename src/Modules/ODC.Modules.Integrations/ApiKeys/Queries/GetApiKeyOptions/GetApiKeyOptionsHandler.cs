using Microsoft.Extensions.Options;
using ODC.Modules.Integrations.ApiKeys.Dtos;
using ODC.Modules.Integrations.ApiKeys.Options;
using ODC.Modules.Integrations.ApiKeys.Services;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Identity;

namespace ODC.Modules.Integrations.ApiKeys.Queries.GetApiKeyOptions;

/// <summary>
/// Lists the scopes the person holds here, with the limits of a key.
/// </summary>
/// <param name="currentUser">The current user.</param>
/// <param name="organization">The organization of the request.</param>
/// <param name="options">The limits.</param>
internal sealed class GetApiKeyOptionsHandler(ICurrentUser currentUser, OrganizationContext organization, IOptions<ApiKeyOptions> options)
    : IRequestHandler<GetApiKeyOptionsQuery, ApiKeyOptionsDto>
{
    /// <inheritdoc />
    public Task<ApiKeyOptionsDto> HandleAsync(GetApiKeyOptionsQuery request, CancellationToken cancellationToken)
        => Task.FromResult(new ApiKeyOptionsDto(
            [.. ApiKeyScopes.All.Where(currentUser.Has).Select(ApiKeyScopes.Describe)],
            options.Value.DefaultLifetimeDays,
            options.Value.LongestLifetimeDays,
            options.Value.MaxPerPerson,
            organization.Access == OrganizationAccess.Member));
}
