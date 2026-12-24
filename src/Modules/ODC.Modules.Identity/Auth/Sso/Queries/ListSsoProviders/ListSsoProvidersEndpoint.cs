using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Security;

namespace ODC.Modules.Identity.Auth.Sso.Queries.ListSsoProviders;

/// <summary>
/// <c>GET /api/v1/auth/sso/providers</c>.
/// </summary>
internal sealed class ListSsoProvidersEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("providers", HandleAsync)
            .AllowAnonymous()
            .WithMetadata(new WithoutSignInAttribute());

    /// <summary>
    /// Lists the providers the sign-in page offers. It takes no address, so it tells nobody which provider an address has.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The enabled providers by their names; none when nobody set one up.</returns>
    private static async Task<Ok<IReadOnlyList<SsoProviderDto>>> HandleAsync(
        IRequestHandler<ListSsoProvidersQuery, IReadOnlyList<SsoProviderDto>> handler,
        CancellationToken cancellationToken)
        => TypedResults.Ok(await handler.HandleAsync(new ListSsoProvidersQuery(), cancellationToken));
}
