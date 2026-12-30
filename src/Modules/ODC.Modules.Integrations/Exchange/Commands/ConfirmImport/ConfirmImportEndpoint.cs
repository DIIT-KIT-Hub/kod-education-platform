using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Integrations.ApiKeys.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Infrastructure.Jobs;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.Exchange.Commands.ConfirmImport;

/// <summary>
/// <c>POST /api/v1/jobs/{id}/confirmation</c>.
/// </summary>
internal sealed class ConfirmImportEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/confirmation", HandleAsync).RequireRateLimiting(IntegrationRateLimitPolicies.Exchange);

    /// <summary>
    /// Confirms a checked import: its data are saved in the background (403 <c>step_up_required</c> when the kind asks for a
    /// fresh confirmation, 409 <c>job_not_confirmable</c> when it is not checked or has something to correct).
    /// </summary>
    /// <param name="id">The job.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The confirmed import.</returns>
    private static async Task<Results<Ok<JobDto>, ProblemHttpResult>> HandleAsync(Guid id, IRequestHandler<ConfirmImportCommand, Result<JobDto>> handler, CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ConfirmImportCommand(id), cancellationToken)).ToOk();
}
