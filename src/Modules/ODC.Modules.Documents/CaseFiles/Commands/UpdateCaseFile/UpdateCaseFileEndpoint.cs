using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.CaseFiles.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.CaseFiles.Commands.UpdateCaseFile;

/// <summary>
/// <c>PUT /api/v1/case-files/{id}</c>.
/// </summary>
internal sealed class UpdateCaseFileEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPut("{id:guid}", HandleAsync)
            .RequirePermission(Permissions.Documents.KeepCaseFiles)
            .RequireRateLimiting(CaseFileRateLimitPolicies.CaseFiles);

    /// <summary>
    /// Changes an open case (409 <c>casefile_index_taken</c>, <c>concurrency</c> for another revision).
    /// </summary>
    /// <param name="id">The case.</param>
    /// <param name="body">What it becomes.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        UpdateCaseFileRequestDto body,
        IRequestHandler<UpdateCaseFileCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new UpdateCaseFileCommand(id, body.ToDetails(), body.Revision), cancellationToken)).ToNoContent();
}
