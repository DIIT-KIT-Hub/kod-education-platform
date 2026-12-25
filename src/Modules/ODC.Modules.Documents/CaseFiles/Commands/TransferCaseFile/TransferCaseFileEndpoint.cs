using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.CaseFiles.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.CaseFiles.Commands.TransferCaseFile;

/// <summary>
/// <c>POST /api/v1/case-files/{id}/transfer</c>.
/// </summary>
internal sealed class TransferCaseFileEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/transfer", HandleAsync)
            .RequirePermission(Permissions.Documents.KeepCaseFiles)
            .RequireRateLimiting(CaseFileRateLimitPolicies.CaseFiles);

    /// <summary>
    /// Marks a closed case as handed over: from now on it is only read.
    /// </summary>
    /// <param name="id">The case.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<TransferCaseFileCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new TransferCaseFileCommand(id), cancellationToken)).ToNoContent();
}
