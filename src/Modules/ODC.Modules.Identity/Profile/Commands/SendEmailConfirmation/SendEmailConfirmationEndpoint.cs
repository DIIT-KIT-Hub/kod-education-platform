using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using ODC.Modules.Identity.Profile.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Profile.Commands.SendEmailConfirmation;

/// <summary>
/// <c>POST /api/v1/profile/email/code</c>. One person asks at most <see cref="RateLimitOptions.EmailConfirmations"/>
/// codes an hour (rate limit <see cref="RateLimitPolicy"/>): every one is an e-mail.
/// </summary>
internal sealed class SendEmailConfirmationEndpoint : IEndpoint
{
    /// <summary>
    /// The rate limit policy: codes per person in an hour.
    /// </summary>
    public const string RateLimitPolicy = "email-confirmations";

    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api)
        => ProfileAccount.MapProfile(api).MapPost("email/code", HandleAsync).RequireRateLimiting(RateLimitPolicy);

    /// <summary>
    /// The partition of the rate limit <see cref="RateLimitPolicy"/> a request falls into: its person (or, signed out,
    /// its client address) with at most <paramref name="limit"/> codes in an hour.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="limit">The codes one person may ask for in an hour.</param>
    /// <returns>The partition.</returns>
    internal static RateLimitPartition<string> Partition(HttpContext context, int limit)
        => RateLimitPartition.GetFixedWindowLimiter(
            $"email-confirmations:{context.User.UserId?.ToString() ?? ClientAddress.Key(context.Connection.RemoteIpAddress)}",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = limit, Window = TimeSpan.FromHours(1) });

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
