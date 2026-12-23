using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using ODC.Modules.Identity.Auth.Dtos;
using ODC.Modules.Identity.Profile.Commands.AddPasskey;
using ODC.Modules.Identity.Profile.Commands.RemovePasskey;
using ODC.Modules.Identity.Profile.Commands.StartAddingPasskey;
using ODC.Modules.Identity.Profile.Queries.ListPasskeys;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Profile.Controllers;

/// <summary>
/// The person's own passkeys.
/// </summary>
[Route("api/v1/profile/passkeys")]
[Tags("Profile")]
internal sealed class PasskeysController : ApiControllerBase
{
    /// <summary>
    /// Lists the passkeys of the account.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The passkeys, the oldest first.</returns>
    [HttpGet]
    public async Task<Results<Ok<IReadOnlyList<PasskeyDto>>, ProblemHttpResult>> ListPasskeysAsync(
        IRequestHandler<ListPasskeysQuery, Result<IReadOnlyList<PasskeyDto>>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ListPasskeysQuery(), cancellationToken)).ToOk();

    /// <summary>
    /// Begins adding a passkey after the authenticator code is confirmed: a valid session alone is not enough.
    /// </summary>
    /// <param name="stepUp">The authenticator code.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What to ask the browser for; the challenge is kept in an <c>HttpOnly</c> cookie for five minutes.</returns>
    [HttpPost("options")]
    public async Task<Results<Ok<PasskeyOptionsDto>, ProblemHttpResult>> StartAddingPasskeyAsync(
        StepUpRequestDto stepUp,
        IRequestHandler<StartAddingPasskeyCommand, Result<PasskeyOptionsDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new StartAddingPasskeyCommand(stepUp.Code), cancellationToken)).ToOk();

    /// <summary>
    /// Adds the passkey the browser made.
    /// </summary>
    /// <param name="passkey">The browser's answer and the passkey's name.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204; 400 <c>passkey_not_added</c> when the answer is refused or too late.</returns>
    [HttpPost]
    public async Task<Results<NoContent, ProblemHttpResult>> AddPasskeyAsync(
        NewPasskeyRequestDto passkey,
        IRequestHandler<AddPasskeyCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new AddPasskeyCommand(passkey.Credential, passkey.Name), cancellationToken)).ToNoContent();

    /// <summary>
    /// Removes a passkey: it signs in no more. Needs a fresh confirmation with a second factor (403
    /// <c>step_up_required</c>, audit AUTH-04).
    /// </summary>
    /// <param name="id">The passkey.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204.</returns>
    [HttpDelete("{id:guid}")]
    public async Task<Results<NoContent, ProblemHttpResult>> RemovePasskeyAsync(
        Guid id,
        IRequestHandler<RemovePasskeyCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new RemovePasskeyCommand(id), cancellationToken)).ToNoContent();
}
