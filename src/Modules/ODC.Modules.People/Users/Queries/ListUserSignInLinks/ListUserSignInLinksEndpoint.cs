using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Users.Queries.ListUserSignInLinks;

/// <summary>
/// <c>GET /api/v1/users/{id}/sign-in-links</c>.
/// </summary>
internal sealed class ListUserSignInLinksEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("{id:guid}/sign-in-links", HandleAsync)
            .RequirePermission(Permissions.Users.Security);

    /// <summary>
    /// Lists the providers of organizations the user signs in with in place of the password.
    /// </summary>
    /// <param name="id">The identifier.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The providers by their names.</returns>
    private static async Task<Results<Ok<IReadOnlyList<UserSignInLinkDto>>, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<ListUserSignInLinksQuery, Result<IReadOnlyList<UserSignInLinkDto>>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ListUserSignInLinksQuery(id), cancellationToken)).ToOk();
}
