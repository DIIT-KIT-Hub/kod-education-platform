using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Counterparties.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Counterparties.Commands.SetCounterpartyStatus;

/// <summary>
/// <c>PUT /api/v1/counterparties/{id}/status</c>.
/// </summary>
internal sealed class SetCounterpartyStatusEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPut("{id:guid}/status", HandleAsync)
            .RequirePermission(Permissions.Counterparties.Manage)
            .RequireRateLimiting(CounterpartyRateLimitPolicies.Counterparties);

    /// <summary>
    /// Makes a counterparty active or inactive.
    /// </summary>
    /// <param name="id">The counterparty.</param>
    /// <param name="status">The new state.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        CounterpartyStatusRequestDto status,
        IRequestHandler<SetCounterpartyStatusCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new SetCounterpartyStatusCommand(id, status.IsActive!.Value), cancellationToken)).ToNoContent();
}
