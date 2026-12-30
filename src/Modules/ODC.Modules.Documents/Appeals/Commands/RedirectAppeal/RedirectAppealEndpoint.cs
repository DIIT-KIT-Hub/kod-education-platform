using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Appeals.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Appeals.Commands.RedirectAppeal;

/// <summary>
/// <c>POST /api/v1/appeals/{id}/redirection</c>.
/// </summary>
internal sealed class RedirectAppealEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/redirection", HandleAsync)
            .RequirePermission(Permissions.Appeals.Manage)
            .RequireRateLimiting(AppealRateLimitPolicies.Appeals);

    /// <summary>
    /// Records that an appeal was sent on to another body.
    /// </summary>
    /// <param name="id">The appeal.</param>
    /// <param name="body">What the user entered.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        AppealRedirectionRequestDto body,
        IRequestHandler<RedirectAppealCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new RedirectAppealCommand(id, body.Addressee, body.Day!.Value, body.InformedOn!.Value, body.Note, body.Revision!.Value, body.Time), cancellationToken)).ToNoContent();
}
