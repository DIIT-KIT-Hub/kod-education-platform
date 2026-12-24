using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Sso.Commands.StartSso;

/// <summary>
/// <c>POST /api/v1/auth/sso/{id}/start</c>.
/// </summary>
internal sealed class StartSsoEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/start", HandleAsync)
            .AllowAnonymous();

    /// <summary>
    /// Begins a sign-in at a provider; what binds its answer to this browser is kept in an <c>HttpOnly</c> cookie for ten minutes.
    /// </summary>
    /// <param name="id">The provider.</param>
    /// <param name="body">What the sign-in goes on with afterwards.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The address to open, 404 for a provider that is not offered, or 503 <c>sso_unavailable</c>.</returns>
    private static async Task<Results<Ok<SsoStartDto>, ProblemHttpResult>> HandleAsync(
        Guid id,
        SsoStartRequestDto body,
        IRequestHandler<StartSsoCommand, Result<SsoStartDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new StartSsoCommand(id, body.ReturnUrl, body.RememberMe ?? false), cancellationToken)).ToOk();
}
