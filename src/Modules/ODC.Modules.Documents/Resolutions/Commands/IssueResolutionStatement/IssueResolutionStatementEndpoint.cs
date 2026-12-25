using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Resolutions.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Resolutions.Commands.IssueResolutionStatement;

/// <summary>
/// <c>POST /api/v1/resolutions/{id}/statement</c>.
/// </summary>
internal sealed class IssueResolutionStatementEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/statement", HandleAsync)
            .RequireRateLimiting(DocumentRateLimitPolicies.DocumentDecisions);

    /// <summary>
    /// Writes the statement the author signs in the browser with their key.
    /// </summary>
    /// <param name="id">The resolution.</param>
    /// <param name="body">The revision that was shown.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The statement; 403 <c>tax_number_required</c>; 409 <c>tax_number_unconfirmed</c>, <c>concurrency</c>, <c>resolutions_closed</c>.</returns>
    private static async Task<Results<Ok<ResolutionStatementDto>, ProblemHttpResult>> HandleAsync(
        Guid id,
        ResolutionRevisionDto body,
        IRequestHandler<IssueResolutionStatementCommand, Result<ResolutionStatementDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new IssueResolutionStatementCommand(id, body.Revision!.Value), cancellationToken)).ToOk();
}
