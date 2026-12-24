using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Counterparties.Dtos;
using ODC.Modules.Documents.Counterparties.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Counterparties.Commands.CreateCounterparty;

/// <summary>
/// <c>POST /api/v1/counterparties</c>.
/// </summary>
internal sealed class CreateCounterpartyEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost(string.Empty, HandleAsync)
            .RequirePermission(Permissions.Counterparties.Manage)
            .RequireRateLimiting(CounterpartyRateLimitPolicies.Counterparties);

    /// <summary>
    /// Adds a counterparty (409 <c>counterparty_code_taken</c>).
    /// </summary>
    /// <param name="body">The counterparty.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>201 with the new identifier.</returns>
    private static async Task<Results<Created<CreatedIdDto>, ProblemHttpResult>> HandleAsync(
        CounterpartyRequestDto body,
        IRequestHandler<CreateCounterpartyCommand, Result<Guid>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new CreateCounterpartyCommand(body.ToData()), cancellationToken)).ToCreated(static id => $"{ApiRoutes.Root}/counterparties/{id}");
}
