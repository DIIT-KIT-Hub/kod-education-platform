using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using ODC.Modules.Identity.Auth.Commands.ConfirmStepUp;
using ODC.Modules.Identity.Auth.Commands.ConfirmStepUpWithPasskey;
using ODC.Modules.Identity.Auth.Commands.StartPasskeyStepUp;
using ODC.Modules.Identity.Auth.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Controllers;

/// <summary>
/// The fresh confirmation with a second factor that a sensitive action needs (403 <c>step_up_required</c>, audit AUTH-01):
/// it holds for ten minutes in this very sign-in.
/// </summary>
[Route("api/v1/auth/step-up")]
[Tags("Auth")]
internal sealed class StepUpController : ApiControllerBase
{
    /// <summary>
    /// Confirms with a code of the authenticator app.
    /// </summary>
    /// <param name="stepUp">The code.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204; 400 <c>code_invalid</c> for a wrong or used code; 429 <c>too_many_attempts</c> while wrong codes lock the
    /// second factor.</returns>
    [HttpPost]
    public async Task<Results<NoContent, ProblemHttpResult>> ConfirmStepUpAsync(
        StepUpRequestDto stepUp,
        IRequestHandler<ConfirmStepUpCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ConfirmStepUpCommand(User.SignInId ?? Guid.Empty, stepUp.Code), cancellationToken)).ToNoContent();

    /// <summary>
    /// Begins a confirmation with one of the person's passkeys.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What to ask the browser for; the challenge is kept in an <c>HttpOnly</c> cookie for five minutes.</returns>
    [HttpPost("passkey/options")]
    public async Task<Results<Ok<PasskeyOptionsDto>, ProblemHttpResult>> StartPasskeyStepUpAsync(
        IRequestHandler<StartPasskeyStepUpCommand, Result<PasskeyOptionsDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new StartPasskeyStepUpCommand(), cancellationToken)).ToOk();

    /// <summary>
    /// Confirms with a passkey.
    /// </summary>
    /// <param name="answer">The browser's answer.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204; 400 <c>passkey_failed</c> for every refusal.</returns>
    [HttpPost("passkey")]
    public async Task<Results<NoContent, ProblemHttpResult>> ConfirmStepUpWithPasskeyAsync(
        PasskeyStepUpRequestDto answer,
        IRequestHandler<ConfirmStepUpWithPasskeyCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ConfirmStepUpWithPasskeyCommand(User.SignInId ?? Guid.Empty, answer.Credential), cancellationToken)).ToNoContent();
}
