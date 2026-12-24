using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;

namespace ODC.Modules.Identity.Auth.Sso.Queries.ListSignInProviders;

/// <summary>
/// <c>GET /api/v1/sign-in-providers</c>.
/// </summary>
internal sealed class ListSignInProvidersEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet(string.Empty, HandleAsync);

    /// <summary>
    /// Lists the providers, without their secrets, and the redirect URI to register at them.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The providers.</returns>
    private static async Task<Ok<SignInProvidersDto>> HandleAsync(
        IRequestHandler<ListSignInProvidersQuery, SignInProvidersDto> handler,
        CancellationToken cancellationToken)
        => TypedResults.Ok(await handler.HandleAsync(new ListSignInProvidersQuery(), cancellationToken));
}
