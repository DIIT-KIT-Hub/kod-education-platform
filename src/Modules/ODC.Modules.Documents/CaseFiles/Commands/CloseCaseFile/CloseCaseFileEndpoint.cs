using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.CaseFiles.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.CaseFiles.Commands.CloseCaseFile;

/// <summary>
/// <c>POST /api/v1/case-files/{id}/closure</c>.
/// </summary>
internal sealed class CloseCaseFileEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/closure", HandleAsync)
            .RequirePermission(Permissions.Documents.KeepCaseFiles)
            .RequireRateLimiting(CaseFileRateLimitPolicies.CaseFiles);

    /// <summary>
    /// Closes a case for good.
    /// </summary>
    /// <param name="id">The case.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<CloseCaseFileCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new CloseCaseFileCommand(id), cancellationToken)).ToNoContent();
}
