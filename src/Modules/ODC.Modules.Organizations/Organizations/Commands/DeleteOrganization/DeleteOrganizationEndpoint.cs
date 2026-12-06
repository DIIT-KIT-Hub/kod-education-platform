using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Organizations.Organizations.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Organizations.Organizations.Commands.DeleteOrganization;

/// <summary>
/// <c>DELETE /api/v1/organizations/{id:guid}</c>.
/// </summary>
internal sealed class DeleteOrganizationEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api) => api.MapOrganizations().MapDelete("{id:guid}", HandleAsync);

    /// <summary>
    /// Deletes a suspended organization.
    /// </summary>
    /// <param name="id">The organization.</param>
    /// <param name="confirmation">The organization's code typed again.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(Guid id, string? confirmation, IRequestHandler<DeleteOrganizationCommand, Result> handler, CancellationToken cancellationToken)
        => (await handler.HandleAsync(new DeleteOrganizationCommand(id, confirmation), cancellationToken)).ToNoContent();
}
