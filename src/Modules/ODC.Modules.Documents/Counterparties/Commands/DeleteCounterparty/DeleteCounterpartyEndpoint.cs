using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Counterparties.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Counterparties.Commands.DeleteCounterparty;

/// <summary>
/// <c>DELETE /api/v1/counterparties/{id}</c>.
/// </summary>
internal sealed class DeleteCounterpartyEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapDelete("{id:guid}", HandleAsync)
            .RequirePermission(Permissions.Counterparties.Manage)
            .RequireRateLimiting(CounterpartyRateLimitPolicies.Counterparties);

    /// <summary>
    /// Deletes a counterparty; one that documents name is only made inactive (409 <c>counterparty_in_use</c>).
    /// </summary>
    /// <param name="id">The counterparty.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<DeleteCounterpartyCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new DeleteCounterpartyCommand(id), cancellationToken)).ToNoContent();
}
