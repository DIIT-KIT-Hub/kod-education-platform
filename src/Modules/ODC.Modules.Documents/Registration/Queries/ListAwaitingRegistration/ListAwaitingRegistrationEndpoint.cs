using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Paging;

namespace ODC.Modules.Documents.Registration.Queries.ListAwaitingRegistration;

/// <summary>
/// <c>GET /api/v1/registration-journals/awaiting</c>.
/// </summary>
internal sealed class ListAwaitingRegistrationEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("awaiting", HandleAsync)
            .RequirePermission(Permissions.Documents.Register);

    /// <summary>
    /// Lists the documents whose route is over and that wait for a registrar.
    /// </summary>
    /// <param name="paging">The page and the search.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The page.</returns>
    private static async Task<Ok<PagedResult<AwaitingRegistrationDto>>> HandleAsync(
        [AsParameters] PageRequest paging,
        IRequestHandler<ListAwaitingRegistrationQuery, PagedResult<AwaitingRegistrationDto>> handler,
        CancellationToken cancellationToken)
        => TypedResults.Ok(await handler.HandleAsync(new ListAwaitingRegistrationQuery(paging), cancellationToken));
}
