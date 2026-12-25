using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Appeals.Dtos;
using ODC.Modules.Documents.Appeals.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Appeals.Commands.LinkAppealFile;

/// <summary>
/// <c>POST /api/v1/appeals/{id}/files</c>.
/// </summary>
internal sealed class LinkAppealFileEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/files", HandleAsync)
            .RequirePermission(Permissions.Appeals.Manage)
            .RequireRateLimiting(AppealRateLimitPolicies.Appeals);

    /// <summary>
    /// Adds a received document to an appeal.
    /// </summary>
    /// <param name="id">The appeal.</param>
    /// <param name="body">What the user entered.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        AppealDocumentRequestDto body,
        IRequestHandler<LinkAppealFileCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new LinkAppealFileCommand(id, body.DocumentId!.Value, body.Revision!.Value), cancellationToken)).ToNoContent();
}
