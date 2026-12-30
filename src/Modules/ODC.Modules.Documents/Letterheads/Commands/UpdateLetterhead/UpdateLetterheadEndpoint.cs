using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Letterheads.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Letterheads.Commands.UpdateLetterhead;

/// <summary>
/// <c>PUT /api/v1/letterheads/{id}</c>.
/// </summary>
internal sealed class UpdateLetterheadEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPut("{id:guid}", HandleAsync)
            .RequireRateLimiting(LetterheadRateLimitPolicies.Letterheads);

    /// <summary>
    /// Changes a letterhead whole (409 <c>letterhead_taken</c>, <c>concurrency</c> for another revision). The files made before stay as they are.
    /// </summary>
    /// <param name="id">The letterhead.</param>
    /// <param name="body">The letterhead as it becomes.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        UpdateLetterheadRequestDto body,
        IRequestHandler<UpdateLetterheadCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new UpdateLetterheadCommand(id, body.Name, body.IsActive!.Value, body.ToContent(), body.Revision), cancellationToken)).ToNoContent();
}
