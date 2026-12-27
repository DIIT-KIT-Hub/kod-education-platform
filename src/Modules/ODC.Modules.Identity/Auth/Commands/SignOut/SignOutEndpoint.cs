using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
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
            .AllowAnonymous()
            .WorksDuringMaintenance("whoever leaves a computer must be able to sign out of it");

    /// <summary>
    /// Signs out: revokes the refresh token family, removes the token cookies and has the browser forget what it kept
    /// of the cabinet: the cache and the storage, never the cookies (<see cref="ClearSiteData"/>).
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
            ClearSiteData.Write(response);
        }

        return result.ToNoContent();
    }
}
