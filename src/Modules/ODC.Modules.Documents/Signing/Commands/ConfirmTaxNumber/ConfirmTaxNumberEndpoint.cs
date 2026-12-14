using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Signing.Commands.ConfirmTaxNumber;

/// <summary>
/// <c>POST /api/v1/signing/tax-number/confirmation</c>. One person confirms at most
/// <see cref="RateLimitOptions.TaxNumberConfirmations"/> times an hour (rate limit <see cref="RateLimitPolicy"/>): every
/// attempt verifies a signature on the server.
/// </summary>
internal sealed class ConfirmTaxNumberEndpoint : IEndpoint
{
    /// <summary>
    /// The rate limit policy: confirmations per person in an hour.
    /// </summary>
    public const string RateLimitPolicy = "tax-number-confirmations";

    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api)
        => api.MapPost("signing/tax-number/confirmation", HandleAsync).WithTags("Signing").RequireRateLimiting(RateLimitPolicy);

    /// <summary>
    /// The partition of the rate limit <see cref="RateLimitPolicy"/> a request falls into: its person (or, signed out,
    /// its client address) with at most <paramref name="limit"/> confirmations in an hour.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="limit">The confirmations one person may send in an hour.</param>
    /// <returns>The partition.</returns>
    internal static RateLimitPartition<string> Partition(HttpContext context, int limit)
        => RateLimitPartition.GetFixedWindowLimiter(
            $"tax-number-confirmations:{context.User.UserId?.ToString() ?? ClientAddress.Key(context.Connection.RemoteIpAddress)}",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = limit, Window = TimeSpan.FromHours(1) });

    /// <summary>
    /// Binds the person's taxpayer number to their account with a signature of the challenge.
    /// </summary>
    /// <param name="body">The challenge and its signature.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>
    /// 204; 400 <c>tax_number_challenge_invalid</c> or a code of the signature check; 403 <c>tax_number_required</c>;
    /// 409 <c>tax_number_taken</c> when another account's owner confirmed the number first, <c>email_unconfirmed</c> while
    /// the owner has not proven the account's e-mail.
    /// </returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        ConfirmTaxNumberRequestDto body,
        IRequestHandler<ConfirmTaxNumberCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ConfirmTaxNumberCommand(body.Challenge, body.Signature), cancellationToken)).ToNoContent();
}
