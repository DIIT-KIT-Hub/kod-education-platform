using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Integrations.ApiKeys.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.Exchange.Commands.RemoveJob;

/// <summary>
/// <c>DELETE /api/v1/jobs/{id}</c>.
/// </summary>
internal sealed class RemoveJobEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapDelete("{id:guid}", HandleAsync).RequireRateLimiting(IntegrationRateLimitPolicies.Exchange);

    /// <summary>
    /// Gives up an unfinished export or import of one's own, or deletes the file and the report of a finished one (409
    /// <c>job_applying</c> while a confirmed import is being saved).
    /// </summary>
    /// <param name="id">The job.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204, or 404 for a job that is not one's own.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(Guid id, IRequestHandler<RemoveJobCommand, Result> handler, CancellationToken cancellationToken)
        => (await handler.HandleAsync(new RemoveJobCommand(id), cancellationToken)).ToNoContent();
}
