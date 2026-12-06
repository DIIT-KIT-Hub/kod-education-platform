using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Organizations.Organizations.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Organizations.Organizations.Commands.ResumeOrganization;

/// <summary>
/// <c>POST /api/v1/organizations/{id:guid}/resume</c>.
/// </summary>
internal sealed class ResumeOrganizationEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api) => api.MapOrganizations().MapPost("{id:guid}/resume", HandleAsync);

    /// <summary>
    /// Resumes an organization.
    /// </summary>
    /// <param name="id">The organization.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(Guid id, IRequestHandler<ResumeOrganizationCommand, Result> handler, CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ResumeOrganizationCommand(id), cancellationToken)).ToNoContent();
}
