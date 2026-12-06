using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Organizations.Organizations.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Organizations.Organizations.Queries.GetOrganization;

/// <summary>
/// <c>GET /api/v1/organizations/{code}</c>.
/// </summary>
internal sealed class GetOrganizationEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api) => api.MapOrganizations().MapGet("{code}", HandleAsync);

    /// <summary>
    /// Shows one organization in detail.
    /// </summary>
    /// <param name="code">The code of the organization.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The organization in detail.</returns>
    private static async Task<Results<Ok<OrganizationDetailsDto>, ProblemHttpResult>> HandleAsync(
        string code,
        IRequestHandler<GetOrganizationQuery, Result<OrganizationDetailsDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetOrganizationQuery(code), cancellationToken)).ToOk();
}
