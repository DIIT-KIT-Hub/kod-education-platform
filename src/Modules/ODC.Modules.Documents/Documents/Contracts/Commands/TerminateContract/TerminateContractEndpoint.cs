using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Documents.Contracts.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Contracts.Commands.TerminateContract;

/// <summary>
/// <c>POST /api/v1/documents/{id}/contract/termination</c>.
/// </summary>
internal sealed class TerminateContractEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/contract/termination", HandleAsync)
            .RequireRateLimiting(ContractRateLimitPolicies.ContractChanges)
            .RequirePermission(Permissions.Documents.Manage);

    /// <summary>
    /// Records that a contract was ended early. It cannot be opened again.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="body">The day and the reason.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        ContractTerminationRequestDto body,
        IRequestHandler<TerminateContractCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new TerminateContractCommand(id, body.Day!.Value, body.Reason, body.ShownChangedAt!.Value), cancellationToken)).ToNoContent();
}
