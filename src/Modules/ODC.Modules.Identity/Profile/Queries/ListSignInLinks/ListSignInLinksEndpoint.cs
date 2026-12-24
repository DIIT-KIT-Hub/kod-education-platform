using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Profile.Queries.ListSignInLinks;

/// <summary>
/// <c>GET /api/v1/profile/sign-in-links</c>.
/// </summary>
internal sealed class ListSignInLinksEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet(string.Empty, HandleAsync);

    /// <summary>
    /// Lists the providers of organizations the account signs in with in place of the password.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The providers by their names.</returns>
    private static async Task<Results<Ok<IReadOnlyList<SignInLinkDto>>, ProblemHttpResult>> HandleAsync(
        IRequestHandler<ListSignInLinksQuery, Result<IReadOnlyList<SignInLinkDto>>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ListSignInLinksQuery(), cancellationToken)).ToOk();
}
