using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using ODC.Modules.Identity.Auth.Endpoints;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Commands.ChangePassword;

/// <summary>
/// <c>POST /api/v1/auth/password</c>.
/// </summary>
internal sealed class ChangePasswordEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api) => AuthApi.MapAuth(api).MapPost("password", HandleAsync);

    /// <summary>
    /// Changes the password of the signed-in user and re-issues the tokens of this browser; the other sign-ins end.
    /// </summary>
    /// <remarks>
    /// Safe to continue this browser's sign-in (review R1-Z01): the request's own change, which
    /// needed the current password, set the new security stamp on top of the one the request was authenticated under; a sign-in an administrator ended meanwhile is not
    /// continued (<c>JwtAuthenticationHandler</c>).
    /// </remarks>
    /// <param name="passwords">The passwords.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="principal">The signed-in user.</param>
    /// <param name="userManager">The user manager.</param>
    /// <param name="signInManager">The sign-in manager.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 when changed.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        ChangePasswordRequestDto passwords,
        IRequestHandler<ChangePasswordCommand, Result> handler,
        ClaimsPrincipal principal,
        UserManager<User> userManager,
        SignInManager<User> signInManager,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new ChangePasswordCommand(passwords.CurrentPassword ?? string.Empty, passwords.NewPassword ?? string.Empty), cancellationToken);
        if (result.IsSuccess && await userManager.GetUserAsync(principal) is { } user)
        {
            await signInManager.RefreshSignInAsync(user);
        }

        return result.ToNoContent();
    }
}
