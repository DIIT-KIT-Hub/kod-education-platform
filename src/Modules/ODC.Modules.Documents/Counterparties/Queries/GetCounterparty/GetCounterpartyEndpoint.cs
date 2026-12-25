using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Counterparties.Queries.GetCounterparty;

/// <summary>
/// <c>GET /api/v1/counterparties/{id}</c>.
/// </summary>
internal sealed class GetCounterpartyEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("{id:guid}", HandleAsync);

    /// <summary>
    /// Reads a counterparty with its contacts.
    /// </summary>
    /// <param name="id">The counterparty.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The counterparty with its contacts.</returns>
    private static async Task<Results<Ok<CounterpartyDetailsDto>, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<GetCounterpartyQuery, Result<CounterpartyDetailsDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetCounterpartyQuery(id), cancellationToken)).ToOk();
}
