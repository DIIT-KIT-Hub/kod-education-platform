using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using ODC.Modules.Identity.Auth.Dtos;
using ODC.Modules.Identity.Profile.Commands.ReplaceAuthenticator;
using ODC.Modules.Identity.Profile.Commands.StartReplacingAuthenticator;
using ODC.Modules.Identity.Profile.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Profile.Controllers;

/// <summary>
/// The person's own authenticator: moving the second factor to a new telephone without an administrator (audit AUTH-01).
/// </summary>
[Route("api/v1/profile/authenticator")]
[Tags("Profile")]
internal sealed class AuthenticatorController : ApiControllerBase
{
    /// <summary>
    /// Begins the replacement of the authenticator: the former second factor is confirmed and a new key made. Nothing of the
    /// account changes yet.
    /// </summary>
    /// <param name="proof">The current authenticator code, or a recovery code.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The new key with its QR code and the token to send back; 400 <c>code_invalid</c>; 429
    /// <c>too_many_attempts</c> while wrong codes lock the second factor.</returns>
    [HttpPost]
    public async Task<Results<Ok<AuthenticatorDraftDto>, ProblemHttpResult>> StartReplacingAuthenticatorAsync(
        AuthenticatorProofRequestDto proof,
        IRequestHandler<StartReplacingAuthenticatorCommand, Result<AuthenticatorDraftDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new StartReplacingAuthenticatorCommand(proof.Code), cancellationToken)).ToOk();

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
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The new recovery codes (shown once); 400 <c>code_invalid</c>; 409 <c>authenticator_draft_expired</c> when the
    /// replacement must begin anew.</returns>
    [HttpPut]
    public async Task<Results<Ok<RecoveryCodesResponseDto>, ProblemHttpResult>> ReplaceAuthenticatorAsync(
        NewAuthenticatorRequestDto authenticator,
        IRequestHandler<ReplaceAuthenticatorCommand, Result<IReadOnlyList<string>>> handler,
        UserManager<User> userManager,
        SignInManager<User> signInManager,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new ReplaceAuthenticatorCommand(authenticator.Token, authenticator.Code), cancellationToken);
        if (!result.IsSuccess)
        {
            return result.Error.ToProblem();
        }

        await ProfileAccount.RefreshSignInAsync(User, userManager, signInManager);
        return TypedResults.Ok(new RecoveryCodesResponseDto(result.Value));
    }
}
