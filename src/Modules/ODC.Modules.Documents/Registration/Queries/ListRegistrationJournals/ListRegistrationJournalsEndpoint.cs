using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Registration.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;

namespace ODC.Modules.Documents.Registration.Queries.ListRegistrationJournals;

/// <summary>
/// <c>GET /api/v1/registration-journals</c>.
/// </summary>
internal sealed class ListRegistrationJournalsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet(string.Empty, HandleAsync);

    /// <summary>
    /// Lists the journals whose books the user reads, and every journal for whoever keeps them.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The journals in their order.</returns>
    private static async Task<Ok<IReadOnlyList<RegistrationJournalDto>>> HandleAsync(
        IRequestHandler<ListRegistrationJournalsQuery, IReadOnlyList<RegistrationJournalDto>> handler,
        CancellationToken cancellationToken)
        => TypedResults.Ok(await handler.HandleAsync(new ListRegistrationJournalsQuery(), cancellationToken));
}
