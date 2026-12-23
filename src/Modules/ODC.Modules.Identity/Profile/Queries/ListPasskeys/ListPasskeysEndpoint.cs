using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Profile.Queries.ListPasskeys;

/// <summary>
/// <c>GET /api/v1/profile/passkeys</c>.
/// </summary>
internal sealed class ListPasskeysEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet(string.Empty, HandleAsync);

    /// <summary>
    /// Lists the passkeys of the account.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The passkeys, the oldest first.</returns>
    private static async Task<Results<Ok<IReadOnlyList<PasskeyDto>>, ProblemHttpResult>> HandleAsync(
        IRequestHandler<ListPasskeysQuery, Result<IReadOnlyList<PasskeyDto>>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ListPasskeysQuery(), cancellationToken)).ToOk();
}
