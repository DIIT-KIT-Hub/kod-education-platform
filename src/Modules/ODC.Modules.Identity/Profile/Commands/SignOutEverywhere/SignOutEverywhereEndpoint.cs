using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using ODC.Modules.Identity.Profile.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Profile.Commands.SignOutEverywhere;

/// <summary>
/// <c>POST /api/v1/profile/sign-out-everywhere</c>.
/// </summary>
internal sealed class SignOutEverywhereEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api) => ProfileAccount.MapProfile(api).MapPost("sign-out-everywhere", HandleAsync);

    /// <summary>
    /// Signs out on every other device: tokens issued before are no longer renewed, this browser gets new ones.
    /// </summary>
    /// <remarks>
    /// Safe to continue this browser's sign-in (review R1-Z01): the request itself set the new security stamp on
    /// top of the one it was authenticated under; a sign-in an administrator ended meanwhile is not
    /// continued (<c>JwtAuthenticationHandler</c>).
    /// </remarks>
    /// <param name="handler">The handler.</param>
    /// <param name="principal">The signed-in user.</param>
    /// <param name="userManager">The user manager.</param>
    /// <param name="signInManager">The sign-in manager.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        IRequestHandler<SignOutEverywhereCommand, Result> handler,
        ClaimsPrincipal principal,
        UserManager<User> userManager,
        SignInManager<User> signInManager,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new SignOutEverywhereCommand(), cancellationToken);
        if (result.IsSuccess)
        {
            await ProfileAccount.RefreshSignInAsync(principal, userManager, signInManager);
        }

        return result.ToNoContent();
    }
}
