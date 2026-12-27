using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Appeals.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Appeals.Commands.ShortenAppeal;

/// <summary>
/// <c>POST /api/v1/appeals/{id}/shortening</c>.
/// </summary>
internal sealed class ShortenAppealEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/shortening", HandleAsync)
            .RequirePermission(Permissions.Appeals.Manage)
            .RequireRateLimiting(AppealRateLimitPolicies.Appeals);

    /// <summary>
    /// Shortens the deadline of an appeal at the applicant's reasoned request.
    /// </summary>
    /// <param name="id">The appeal.</param>
    /// <param name="body">What the user entered.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        AppealShorteningRequestDto body,
        IRequestHandler<ShortenAppealCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ShortenAppealCommand(id, body.DueOn!.Value, body.Reason, body.Revision!.Value), cancellationToken)).ToNoContent();
}
