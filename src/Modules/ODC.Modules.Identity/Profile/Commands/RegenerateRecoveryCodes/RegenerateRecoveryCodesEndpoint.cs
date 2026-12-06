using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Identity.Auth.Dtos;
using ODC.Modules.Identity.Profile.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Profile.Commands.RegenerateRecoveryCodes;

/// <summary>
/// <c>POST /api/v1/profile/recovery-codes</c>.
/// </summary>
internal sealed class RegenerateRecoveryCodesEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api) => ProfileAccount.MapProfile(api).MapPost("recovery-codes", HandleAsync);

    /// <summary>
    /// Replaces the recovery codes after the authenticator code is confirmed: a valid session alone is not enough.
    /// </summary>
    /// <param name="stepUp">The authenticator code.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The new codes (shown once).</returns>
    private static async Task<Results<Ok<RecoveryCodesResponseDto>, ProblemHttpResult>> HandleAsync(
        StepUpRequestDto stepUp,
        IRequestHandler<RegenerateRecoveryCodesCommand, Result<IReadOnlyList<string>>> handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new RegenerateRecoveryCodesCommand(stepUp.Code), cancellationToken);
        return result.IsSuccess ? TypedResults.Ok(new RecoveryCodesResponseDto(result.Value)) : result.Error.ToProblem();
    }
}
