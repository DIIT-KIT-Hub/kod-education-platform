using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Organizations.Organizations.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Organizations.Organizations.Commands.SuspendOrganization;

/// <summary>
/// <c>POST /api/v1/organizations/{id:guid}/suspend</c>.
/// </summary>
internal sealed class SuspendOrganizationEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api) => api.MapOrganizations().MapPost("{id:guid}/suspend", HandleAsync);

    /// <summary>
    /// Suspends an organization.
    /// </summary>
    /// <param name="id">The organization.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(Guid id, IRequestHandler<SuspendOrganizationCommand, Result> handler, CancellationToken cancellationToken)
        => (await handler.HandleAsync(new SuspendOrganizationCommand(id), cancellationToken)).ToNoContent();
}
