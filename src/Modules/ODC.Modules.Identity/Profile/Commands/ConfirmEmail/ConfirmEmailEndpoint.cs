using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Identity.Profile.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Profile.Commands.ConfirmEmail;

/// <summary>
/// <c>POST /api/v1/profile/email/confirmation</c>.
/// </summary>
internal sealed class ConfirmEmailEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api) => ProfileAccount.MapProfile(api).MapPost("email/confirmation", HandleAsync);

    /// <summary>
    /// Confirms the account's address with the code e-mailed to it.
    /// </summary>
    /// <param name="body">The token and the code.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>
    /// 204; 400 <c>email_code_invalid</c> for a wrong code, <c>email_confirmation_invalid</c> for a token that expired or
    /// names another address; 429 <c>too_many_attempts</c> while wrong codes lock the account.
    /// </returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        ConfirmEmailRequestDto body,
        IRequestHandler<ConfirmEmailCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ConfirmEmailCommand(body.Token, body.Code), cancellationToken)).ToNoContent();
}
