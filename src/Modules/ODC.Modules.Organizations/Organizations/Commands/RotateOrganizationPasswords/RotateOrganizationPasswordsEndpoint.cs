using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Organizations.Organizations.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Organizations.Organizations.Commands.RotateOrganizationPasswords;

/// <summary>
/// <c>POST /api/v1/organizations/{id:guid}/rotate-passwords</c>.
/// </summary>
internal sealed class RotateOrganizationPasswordsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api) => api.MapOrganizations().MapPost("{id:guid}/rotate-passwords", HandleAsync);

    /// <summary>
    /// Rotates the passwords of an organization's database.
    /// </summary>
    /// <param name="id">The organization.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(Guid id, IRequestHandler<RotateOrganizationPasswordsCommand, Result> handler, CancellationToken cancellationToken)
        => (await handler.HandleAsync(new RotateOrganizationPasswordsCommand(id), cancellationToken)).ToNoContent();
}
