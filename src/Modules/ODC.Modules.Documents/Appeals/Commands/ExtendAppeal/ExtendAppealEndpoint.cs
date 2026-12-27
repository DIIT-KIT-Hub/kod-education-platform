using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Appeals.Domain;
using ODC.Modules.Documents.Appeals.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Appeals.Commands.ExtendAppeal;

/// <summary>
/// <c>POST /api/v1/appeals/{id}/extension</c>.
/// </summary>
internal sealed class ExtendAppealEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/extension", HandleAsync)
            .RequirePermission(Permissions.Appeals.Manage)
            .RequireRateLimiting(AppealRateLimitPolicies.Appeals);

    /// <summary>
    /// Extends the deadline within what the law admits.
    /// </summary>
    /// <param name="id">The appeal.</param>
    /// <param name="body">What the user entered.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        AppealExtensionRequestDto body,
        IRequestHandler<ExtendAppealCommand, Result> handler,
        CancellationToken cancellationToken)
    {
        var extension = new AppealExtension(body.DueOn!.Value, body.Reason, body.InformedOn!.Value, body.Ground, body.DecidedBy);
        return (await handler.HandleAsync(new ExtendAppealCommand(id, extension, body.Revision!.Value), cancellationToken)).ToNoContent();
    }
}
