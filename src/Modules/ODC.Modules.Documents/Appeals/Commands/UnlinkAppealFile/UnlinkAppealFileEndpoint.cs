using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Appeals.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Appeals.Commands.UnlinkAppealFile;

/// <summary>
/// <c>DELETE /api/v1/appeals/{id}/files/{documentId}</c>.
/// </summary>
internal sealed class UnlinkAppealFileEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapDelete("{id:guid}/files/{documentId:guid}", HandleAsync)
            .RequirePermission(Permissions.Appeals.Manage)
            .RequireRateLimiting(AppealRateLimitPolicies.Appeals);

    /// <summary>
    /// Takes a received document off an appeal.
    /// </summary>
    /// <param name="id">The appeal.</param>
    /// <param name="documentId">The document.</param>
    /// <param name="revision">The revision the user was shown; none is a stale one.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        Guid documentId,
        int? revision,
        IRequestHandler<UnlinkAppealFileCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new UnlinkAppealFileCommand(id, documentId, revision ?? 0), cancellationToken)).ToNoContent();
}
