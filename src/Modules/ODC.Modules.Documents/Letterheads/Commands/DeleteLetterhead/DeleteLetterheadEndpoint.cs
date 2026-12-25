using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Letterheads.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Letterheads.Commands.DeleteLetterhead;

/// <summary>
/// <c>DELETE /api/v1/letterheads/{id}</c>.
/// </summary>
internal sealed class DeleteLetterheadEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapDelete("{id:guid}", HandleAsync)
            .RequireRateLimiting(LetterheadRateLimitPolicies.Letterheads);

    /// <summary>
    /// Deletes a letterhead: not one a type prints on (409 <c>letterhead_in_use</c>).
    /// </summary>
    /// <param name="id">The letterhead.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<DeleteLetterheadCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new DeleteLetterheadCommand(id), cancellationToken)).ToNoContent();
}
