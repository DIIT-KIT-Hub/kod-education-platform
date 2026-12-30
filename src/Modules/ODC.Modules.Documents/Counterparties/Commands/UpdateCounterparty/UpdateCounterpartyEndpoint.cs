using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Counterparties.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Counterparties.Commands.UpdateCounterparty;

/// <summary>
/// <c>PUT /api/v1/counterparties/{id}</c>.
/// </summary>
internal sealed class UpdateCounterpartyEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPut("{id:guid}", HandleAsync)
            .RequirePermission(Permissions.Counterparties.Manage)
            .RequireRateLimiting(CounterpartyRateLimitPolicies.Counterparties);

    /// <summary>
    /// Changes a counterparty; its contacts are replaced as a whole (409 <c>counterparty_code_taken</c>, <c>concurrency</c> for another revision).
    /// </summary>
    /// <param name="id">The counterparty.</param>
    /// <param name="body">What it becomes.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        UpdateCounterpartyRequestDto body,
        IRequestHandler<UpdateCounterpartyCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new UpdateCounterpartyCommand(id, body.ToData(), body.Revision), cancellationToken)).ToNoContent();
}
