using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Identity.Auth.Activation.Dtos;
using ODC.Modules.Identity.Auth.Activation.Endpoints;
using ODC.Modules.Identity.Auth.Activation.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Activation.Commands.VerifyActivationCode;

/// <summary>
/// <c>POST /api/v1/auth/activation/code</c>.
/// </summary>
internal sealed class VerifyActivationCodeEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api) => ActivationApi.MapActivation(api).MapPost("code", HandleAsync);

    /// <summary>
    /// Checks the code from the e-mail.
    /// </summary>
    /// <param name="code">The code.</param>
    /// <param name="activation">The activation engine (reads the cookie).</param>
    /// <param name="handler">The handler.</param>
    /// <param name="request">The HTTP request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What the next steps need to know.</returns>
    private static async Task<Results<Ok<ActivationVerifiedResponseDto>, ProblemHttpResult>> HandleAsync(
        ActivationCodeRequestDto code,
        AccountActivationService activation,
        IRequestHandler<VerifyActivationCodeCommand, Result<ActivatedAccount>> handler,
        HttpRequest request,
        CancellationToken cancellationToken)
    {
        if (ActivationApi.CurrentFlow(request, activation) is not { } flow)
        {
            return ActivationApi.NoActivation().ToProblem();
        }

        var result = await handler.HandleAsync(new VerifyActivationCodeCommand(flow, code.Code), cancellationToken);
        return result.IsSuccess
            ? TypedResults.Ok(new ActivationVerifiedResponseDto(result.Value.FirstName, result.Value.HasAuthenticator, result.Value.HasPhoto))
            : result.Error.ToProblem();
    }
}
