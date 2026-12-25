using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;

namespace ODC.Modules.Documents.Registration.Queries.GetIncomingOptions;

/// <summary>
/// <c>GET /api/v1/incoming-documents/options</c>.
/// </summary>
internal sealed class GetIncomingOptionsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("options", HandleAsync);

    /// <summary>
    /// Returns the units and the journals the user registers incoming documents in.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The units and the journals.</returns>
    private static async Task<Ok<IncomingOptionsDto>> HandleAsync(
        IRequestHandler<GetIncomingOptionsQuery, IncomingOptionsDto> handler,
        CancellationToken cancellationToken)
        => TypedResults.Ok(await handler.HandleAsync(new GetIncomingOptionsQuery(), cancellationToken));
}
