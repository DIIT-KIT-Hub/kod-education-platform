using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Signing.Commands.IssueTaxNumberChallenge;

/// <summary>
/// <c>POST /api/v1/signing/tax-number/challenge</c>.
/// </summary>
internal sealed class IssueTaxNumberChallengeEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api) => api.MapPost("signing/tax-number/challenge", HandleAsync).WithTags("Signing");

    /// <summary>
    /// Issues a challenge to bind the person's taxpayer number to their account, or tells that it is bound.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>
    /// 200 with the challenge (or <c>confirmed</c>); 403 <c>tax_number_required</c> without a number; 409
    /// <c>email_unconfirmed</c> while the owner has not proven the account's e-mail.
    /// </returns>
    private static async Task<Results<Ok<TaxNumberChallengeDto>, ProblemHttpResult>> HandleAsync(
        IRequestHandler<IssueTaxNumberChallengeCommand, Result<TaxNumberChallengeDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new IssueTaxNumberChallengeCommand(), cancellationToken)).ToOk();
}
