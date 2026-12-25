using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Documents.Contracts.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Contracts.Commands.CompleteContract;

/// <summary>
/// <c>POST /api/v1/documents/{id}/contract/completion</c>.
/// </summary>
internal sealed class CompleteContractEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/contract/completion", HandleAsync)
            .RequireRateLimiting(ContractRateLimitPolicies.ContractChanges)
            .RequirePermission(Permissions.Documents.Manage);

    /// <summary>
    /// Records that a contract was carried out. It cannot be opened again.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="body">The day and a note.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        ContractCompletionRequestDto body,
        IRequestHandler<CompleteContractCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new CompleteContractCommand(id, body.Day!.Value, body.Note, body.ShownChangedAt!.Value), cancellationToken)).ToNoContent();
}
