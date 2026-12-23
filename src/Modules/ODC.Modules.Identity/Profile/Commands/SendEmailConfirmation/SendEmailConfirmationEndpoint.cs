using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using ODC.Modules.Identity.Profile.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Profile.Commands.SendEmailConfirmation;

/// <summary>
/// <c>POST /api/v1/profile/email/code</c>.
/// </summary>
internal sealed class SendEmailConfirmationEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("email/code", HandleAsync)
            .RequireRateLimiting(ProfileRateLimitPolicies.EmailConfirmations);

    /// <summary>
    /// E-mails a code that confirms the account's address.
    /// </summary>
    /// <param name="body">The token of the code the browser holds, if any (the body may be empty).</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>
    /// The token to send back with the code; 409 <c>email_already_confirmed</c>; 503 <c>email_unavailable</c> without
    /// e-mail.
    /// </returns>
    private static async Task<Results<Ok<EmailConfirmationDto>, ProblemHttpResult>> HandleAsync(
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] SendEmailConfirmationRequestDto? body,
        IRequestHandler<SendEmailConfirmationCommand, Result<EmailConfirmationDto>> handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new SendEmailConfirmationCommand(body?.PreviousToken), cancellationToken);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.Error.ToProblem();
    }
}
