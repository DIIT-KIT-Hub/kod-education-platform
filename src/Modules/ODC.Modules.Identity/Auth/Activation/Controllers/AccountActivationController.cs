using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ODC.Modules.Identity.Auth.Activation.Commands.SetActivationPassword;
using ODC.Modules.Identity.Auth.Activation.Commands.StartActivation;
using ODC.Modules.Identity.Auth.Activation.Commands.VerifyActivationCode;
using ODC.Modules.Identity.Auth.Activation.Dtos;
using ODC.Modules.Identity.Auth.Activation.Queries.GetActivationStatus;
using ODC.Modules.Identity.Auth.Activation.Services;
using ODC.Modules.Identity.Auth.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Activation.Controllers;

/// <summary>
/// The activation of an account by a one-time code sent by e-mail: the request, the code, the password. An encrypted
/// <c>__Host-</c> cookie binds an activation to one browser (scripts cannot read it); the rules themselves are in
/// <see cref="AccountActivationService"/>.
/// </summary>
[Route("api/v1/auth/activation")]
[AllowAnonymous]
internal sealed class AccountActivationController : ApiControllerBase
{
    /// <summary>
    /// The name of the rate limit policy of code requests.
    /// </summary>
    public const string RateLimitPolicy = "activation";

    /// <summary>
    /// The cookie that binds an activation to this browser.
    /// </summary>
    private const string CookieName = "__Host-odc.activation";

    /// <summary>
    /// The error code of a browser without an activation.
    /// </summary>
    private const string NoActivationCode = "no_activation";

    /// <summary>
    /// Gets the activation of this browser (after a reload of the page).
    /// </summary>
    /// <param name="activation">The activation engine (reads the cookie).</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The state.</returns>
    [HttpGet]
    public async Task<Results<Ok<ActivationStatusResponseDto>, ProblemHttpResult>> GetActivationStatusAsync(
        AccountActivationService activation,
        IRequestHandler<GetActivationStatusQuery, ActivationStatus> handler,
        CancellationToken cancellationToken)
    {
        if (CurrentFlow(activation) is not { } flow)
        {
            return NoActivation().ToProblem();
        }

        return TypedResults.Ok(ToResponse(await handler.HandleAsync(new GetActivationStatusQuery(flow), cancellationToken)));
    }

    /// <summary>
    /// Sends a one-time code to the e-mail when it belongs to an account waiting for activation. The answer is the
    /// same for every address, so the endpoint does not reveal which accounts exist.
    /// </summary>
    /// <param name="start">The e-mail.</param>
    /// <param name="activation">The activation engine (reads the cookie this browser already holds).</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The state.</returns>
    [HttpPost]
    [EnableRateLimiting(RateLimitPolicy)]
    public async Task<Results<Ok<ActivationStatusResponseDto>, ProblemHttpResult>> StartActivationAsync(
        ActivationStartRequestDto start,
        AccountActivationService activation,
        IRequestHandler<StartActivationCommand, Result<ActivationStart>> handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new StartActivationCommand(start.Email, CurrentFlow(activation)), cancellationToken);
        if (!result.IsSuccess)
        {
            return result.Error.ToProblem();
        }

        WriteCookie(result.Value.Ticket);
        return TypedResults.Ok(ToResponse(result.Value.Status));
    }

    /// <summary>
    /// Forgets the activation of this browser (to start over with another e-mail).
    /// </summary>
    /// <returns>204.</returns>
    [HttpDelete]
    public NoContent CancelActivation()
    {
        DeleteCookie();
        return TypedResults.NoContent();
    }

    /// <summary>
    /// Checks the code from the e-mail.
    /// </summary>
    /// <param name="code">The code.</param>
    /// <param name="activation">The activation engine (reads the cookie).</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What the next steps need to know.</returns>
    [HttpPost("code")]
    public async Task<Results<Ok<ActivationVerifiedResponseDto>, ProblemHttpResult>> VerifyActivationCodeAsync(
        ActivationCodeRequestDto code,
        AccountActivationService activation,
        IRequestHandler<VerifyActivationCodeCommand, Result<ActivatedAccount>> handler,
        CancellationToken cancellationToken)
    {
        if (CurrentFlow(activation) is not { } flow)
        {
            return NoActivation().ToProblem();
        }

        var result = await handler.HandleAsync(new VerifyActivationCodeCommand(flow, code.Code), cancellationToken);
        return result.IsSuccess
            ? TypedResults.Ok(new ActivationVerifiedResponseDto(result.Value.FirstName, result.Value.HasAuthenticator, result.Value.HasPhoto))
            : result.Error.ToProblem();
    }

    /// <summary>
    /// Sets the first password and starts the sign-in. No session is issued here (review R1-Z01): the password step only
    /// opens the second factor, bound to the security stamp the activation itself set.
    /// </summary>
    /// <param name="password">The password.</param>
    /// <param name="activation">The activation engine (reads the cookie).</param>
    /// <param name="handler">The handler.</param>
    /// <param name="signInManager">The sign-in manager (the password step of the usual sign-in).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The next sign-in step.</returns>
    [HttpPost("password")]
    public async Task<Results<Ok<LoginResponseDto>, ProblemHttpResult>> SetActivationPasswordAsync(
        NewPasswordRequestDto password,
        AccountActivationService activation,
        IRequestHandler<SetActivationPasswordCommand, Result<User>> handler,
        SignInManager<User> signInManager,
        CancellationToken cancellationToken)
    {
        if (CurrentFlow(activation) is not { } flow)
        {
            return NoActivation().ToProblem();
        }

        var result = await handler.HandleAsync(new SetActivationPasswordCommand(flow, password.NewPassword), cancellationToken);
        if (!result.IsSuccess)
        {
            return result.Error.ToProblem();
        }

        DeleteCookie();
        var user = result.Value;

        // The password step of the usual sign-in: it opens the second factor step (mandatory for everyone).
        var signIn = await signInManager.PasswordSignInAsync(user, password.NewPassword ?? string.Empty, isPersistent: false, lockoutOnFailure: true);
        if (!signIn.RequiresTwoFactor && !signIn.Succeeded)
        {
            return Error.Validation(Texts.T("Пароль збережено, але увійти зараз не вдалося. Увійдіть зі сторінки входу.")).ToProblem();
        }

        return TypedResults.Ok(new LoginResponseDto(user.TwoFactorEnabled ? LoginResponseDto.TwoFactor : LoginResponseDto.Setup));
    }

    /// <summary>
    /// The error of a browser without an activation.
    /// </summary>
    /// <returns>The error.</returns>
    private static Error NoActivation()
        => new(NoActivationCode, Texts.T("Активацію не розпочато або час на неї минув. Почніть знову."), ErrorType.NotFound);

    /// <summary>
    /// Converts a state to the response.
    /// </summary>
    /// <param name="status">The state.</param>
    /// <returns>The response.</returns>
    private static ActivationStatusResponseDto ToResponse(ActivationStatus status) => new(status.Stage, status.Email, status.ResendAfterSeconds);

    /// <summary>
    /// Reads the activation of this browser.
    /// </summary>
    /// <param name="activation">The activation engine.</param>
    /// <returns>The activation, or <see langword="null"/>.</returns>
    private ActivationFlow? CurrentFlow(AccountActivationService activation) => activation.ReadTicket(Request.Cookies[CookieName]);

    /// <summary>
    /// Binds the activation to this browser.
    /// </summary>
    /// <param name="ticket">The protected ticket.</param>
    private void WriteCookie(string ticket)
        => Response.Cookies.Append(CookieName, ticket, new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Strict,
            Path = "/",
            IsEssential = true,
            MaxAge = AccountActivationService.TicketLifetime,
        });

    /// <summary>
    /// Removes the activation cookie.
    /// </summary>
    private void DeleteCookie()
        => Response.Cookies.Delete(CookieName, new CookieOptions { HttpOnly = true, Secure = true, SameSite = SameSiteMode.Strict, Path = "/" });
}
