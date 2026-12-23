using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using ODC.Modules.Identity.Auth.Dtos;
using ODC.Modules.Identity.Profile.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Profile.Commands.ReplaceAuthenticator;

/// <summary>
/// <c>PUT /api/v1/profile/authenticator</c>.
/// </summary>
internal sealed class ReplaceAuthenticatorEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPut(string.Empty, HandleAsync);

    /// <summary>
    /// Connects the new authenticator with its first code: the former one and the former recovery codes stop working, the
    /// other sign-ins end, and this browser gets new tokens.
    /// </summary>
    /// <remarks>
    /// Safe to continue this browser's sign-in (review R1-Z01): the request itself set the new security stamp on
    /// top of the one it was authenticated under; a sign-in an administrator ended meanwhile is not
    /// continued (<c>JwtAuthenticationHandler</c>).
    /// </remarks>
    /// <param name="authenticator">The token and the code.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="userManager">The user manager.</param>
    /// <param name="signInManager">The sign-in manager.</param>
    /// <param name="principal">The signed-in person.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The new recovery codes (shown once); 400 <c>code_invalid</c>; 409 <c>authenticator_draft_expired</c> when the
    /// replacement must begin anew.</returns>
    private static async Task<Results<Ok<RecoveryCodesResponseDto>, ProblemHttpResult>> HandleAsync(
        NewAuthenticatorRequestDto authenticator,
        IRequestHandler<ReplaceAuthenticatorCommand, Result<IReadOnlyList<string>>> handler,
        UserManager<User> userManager,
        SignInManager<User> signInManager,
        ClaimsPrincipal principal,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new ReplaceAuthenticatorCommand(authenticator.Token, authenticator.Code), cancellationToken);
        if (!result.IsSuccess)
        {
            return result.Error.ToProblem();
        }

        await ProfileAccount.RefreshSignInAsync(principal, userManager, signInManager);
        return TypedResults.Ok(new RecoveryCodesResponseDto(result.Value));
    }
}
