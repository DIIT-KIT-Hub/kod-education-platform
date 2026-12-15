using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using ODC.Modules.Identity.Auth.Activation.Endpoints;
using ODC.Modules.Identity.Auth.Activation.Services;
using ODC.Modules.Identity.Auth.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Activation.Commands.SetActivationPassword;

/// <summary>
/// <c>POST /api/v1/auth/activation/password</c>.
/// </summary>
internal sealed class SetActivationPasswordEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api) => ActivationApi.MapActivation(api).MapPost("password", HandleAsync);

    /// <summary>
    /// Sets the first password and starts the sign-in. No session is issued here (review R1-Z01): the password step only
    /// opens the second factor, bound to the security stamp the activation itself set.
    /// </summary>
    /// <param name="password">The password.</param>
    /// <param name="activation">The activation engine (reads the cookie).</param>
    /// <param name="handler">The handler.</param>
    /// <param name="signInManager">The sign-in manager (the password step of the usual sign-in).</param>
    /// <param name="context">The HTTP context (the activation cookie).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The next sign-in step.</returns>
    private static async Task<Results<Ok<LoginResponseDto>, ProblemHttpResult>> HandleAsync(
        NewPasswordRequestDto password,
        AccountActivationService activation,
        IRequestHandler<SetActivationPasswordCommand, Result<User>> handler,
        SignInManager<User> signInManager,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        if (ActivationApi.CurrentFlow(context.Request, activation) is not { } flow)
        {
            return ActivationApi.NoActivation().ToProblem();
        }

        var result = await handler.HandleAsync(new SetActivationPasswordCommand(flow, password.NewPassword), cancellationToken);
        if (!result.IsSuccess)
        {
            return result.Error.ToProblem();
        }

        ActivationApi.DeleteCookie(context.Response);
        var user = result.Value;

        // The password step of the usual sign-in: it opens the second factor step (mandatory for everyone).
        var signIn = await signInManager.PasswordSignInAsync(user, password.NewPassword ?? string.Empty, isPersistent: false, lockoutOnFailure: true);
        if (!signIn.RequiresTwoFactor && !signIn.Succeeded)
        {
            return Error.Validation(Texts.T("Пароль збережено, але увійти зараз не вдалося. Увійдіть зі сторінки входу.")).ToProblem();
        }

        return TypedResults.Ok(new LoginResponseDto(user.TwoFactorEnabled ? LoginResponseDto.TwoFactor : LoginResponseDto.Setup));
    }
}
