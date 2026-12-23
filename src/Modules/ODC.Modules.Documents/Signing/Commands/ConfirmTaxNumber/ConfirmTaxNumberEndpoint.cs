using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Signing.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Signing.Commands.ConfirmTaxNumber;

/// <summary>
/// <c>POST /api/v1/signing/tax-number/confirmation</c>.
/// </summary>
internal sealed class ConfirmTaxNumberEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("tax-number/confirmation", HandleAsync)
            .RequireRateLimiting(SigningRateLimitPolicies.TaxNumberConfirmations)
            .LimitRequestSize(ConfirmTaxNumberRequestDto.MaxRequestLength);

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
