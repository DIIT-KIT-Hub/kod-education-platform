using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Commands.SignOut;

/// <summary>
/// <c>POST /api/v1/auth/logout</c>.
/// </summary>
internal sealed class SignOutEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("logout", HandleAsync)
            .AllowAnonymous();

    /// <summary>
    /// Signs out: revokes the refresh token family, removes the token cookies and has the browser forget what it cached
    /// of the cabinet (photos and files are cached; audit WEB-08). Only the cache: the cookies left keep the language and
    /// the known device, the storage the theme — nothing of the session.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="response">The response.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        IRequestHandler<SignOutCommand, Result> handler,
        HttpResponse response,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new SignOutCommand(), cancellationToken);
        if (result.IsSuccess)
        {
            response.Headers["Clear-Site-Data"] = "\"cache\"";
        }

        return result.ToNoContent();
    }
}
