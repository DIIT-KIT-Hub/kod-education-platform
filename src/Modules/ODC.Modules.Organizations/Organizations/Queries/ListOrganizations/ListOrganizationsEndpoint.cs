using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Organizations.Organizations.Queries.ListOrganizations;

/// <summary>
/// <c>GET /api/v1/organizations</c>.
/// </summary>
internal sealed class ListOrganizationsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet(string.Empty, HandleAsync);

    /// <summary>
    /// Lists the organizations.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The organizations.</returns>
    private static async Task<Results<Ok<List<OrganizationListItemDto>>, ProblemHttpResult>> HandleAsync(
        IRequestHandler<ListOrganizationsQuery, Result<List<OrganizationListItemDto>>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ListOrganizationsQuery(), cancellationToken)).ToOk();
}
