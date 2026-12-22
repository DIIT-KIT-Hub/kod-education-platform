using System.Security.Claims;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using ODC.Modules.Identity.Auth.Commands.ChangePassword;
using ODC.Modules.Identity.Auth.Commands.CompleteSignIn;
using ODC.Modules.Identity.Auth.Commands.ConfirmAuthenticatorCode;
using ODC.Modules.Identity.Auth.Commands.EnrollAuthenticator;
using ODC.Modules.Identity.Auth.Commands.ReportActivity;
using ODC.Modules.Identity.Auth.Commands.SendAuthenticatorCode;
using ODC.Modules.Identity.Auth.Commands.SetLanguage;
using ODC.Modules.Identity.Auth.Commands.SignIn;
using ODC.Modules.Identity.Auth.Commands.SignInWithPasskey;
using ODC.Modules.Identity.Auth.Commands.SignOut;
using ODC.Modules.Identity.Auth.Commands.StartPasskeySignIn;
using ODC.Modules.Identity.Auth.Dtos;
using ODC.Modules.Identity.Auth.Queries.GetAuthContext;
using ODC.Modules.Identity.Auth.Queries.GetAuthenticatorKey;
using ODC.Modules.Identity.Auth.Queries.GetPendingSignIn;
using ODC.Modules.Identity.Auth.Queries.GetSession;
using ODC.Modules.Identity.Profile.Dtos;
using ODC.Modules.Identity.Profile.Queries.GetColors;
using ODC.Platform.Endpoints;
using ODC.Platform.Infrastructure.Identity.SignIn;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Localization;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Controllers;

/// <summary>
/// The sign-in with its second factor, the session, the password and the language.
/// </summary>
[Route("api/v1/auth")]
internal sealed class AuthController : ApiControllerBase
{
    /// <summary>
    /// Gets the start context of the application: language, antiforgery token, the signed-in user and their
    /// organizations.
    /// </summary>
    /// <param name="antiforgery">Issues antiforgery tokens.</param>
    /// <param name="organization">The organization of the request.</param>
    /// <param name="workplaces">The organizations of people.</param>
    /// <param name="colors">Reads the colours the user chose.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The context.</returns>
    [HttpGet("context")]
    [AllowAnonymous]
    public async Task<Ok<AuthContextResponseDto>> GetAuthContextAsync(
        IAntiforgery antiforgery,
        OrganizationContext organization,
        Workplaces workplaces,
        IRequestHandler<GetColorsQuery, Result<InterfaceColorsDto>> colors,
        CancellationToken cancellationToken)
    {
        var principal = HttpContext.User;
        var user = principal.UserId is { } id
            ? new CurrentUserResponseDto(
                id,
                principal.FindFirstValue(AppClaimTypes.Email) ?? string.Empty,
                principal.FullName,
                principal.ShortName,
                principal.PhotoId,
                [.. principal.FindAll(AppClaimTypes.Permission).Select(static c => c.Value)],
                await colors.HandleAsync(new GetColorsQuery(), cancellationToken) is { IsSuccess: true, Value: { } chosenColors } ? chosenColors : new InterfaceColorsDto(null, null))
            : null;

        List<OrganizationSummaryDto> organizations = [];
        if (user is not null)
        {
            var platform = principal.HasPermission(Permissions.Administration.AllOrganizations);
            foreach (var place in await workplaces.GetWorkplacesAsync(user.Id, platform, cancellationToken))
            {
                organizations.Add(Summary(place.Organization, place.Access));
            }
        }

        var current = user is not null && organization.Current is { } chosen ? Summary(chosen, organization.Access) : null;
        return TypedResults.Ok(new AuthContextResponseDto(
            Languages.Current,
            antiforgery.GetAndStoreTokens(HttpContext).RequestToken ?? string.Empty,
            user,
            current,
            organizations));
    }

    /// <summary>
    /// Verifies the e-mail and password.
    /// </summary>
    /// <param name="credentials">The credentials.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The next step.</returns>
    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<Results<Ok<LoginResponseDto>, ProblemHttpResult>> SignInAsync(
        LoginRequestDto credentials,
        IRequestHandler<SignInCommand, Result<LoginResponseDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new SignInCommand(credentials.Email, credentials.Password, credentials.RememberMe), cancellationToken)).ToOk();

    /// <summary>
    /// Begins a sign-in with a passkey.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What to ask the browser for; the challenge is kept in an <c>HttpOnly</c> cookie for five minutes.</returns>
    [HttpPost("login/passkey/options")]
    [AllowAnonymous]
    public async Task<Results<Ok<PasskeyOptionsDto>, ProblemHttpResult>> StartPasskeySignInAsync(
        IRequestHandler<StartPasskeySignInCommand, Result<PasskeyOptionsDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new StartPasskeySignInCommand(), cancellationToken)).ToOk();

    /// <summary>
    /// Signs in with a passkey: it replaces the password and the authenticator code.
    /// </summary>
    /// <param name="answer">The browser's answer.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 when signed in; 400 <c>passkey_failed</c> for every refusal.</returns>
    [HttpPost("login/passkey")]
    [AllowAnonymous]
    public async Task<Results<NoContent, ProblemHttpResult>> SignInWithPasskeyAsync(
        PasskeySignInRequestDto answer,
        IRequestHandler<SignInWithPasskeyCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new SignInWithPasskeyCommand(answer.Credential, answer.RememberMe), cancellationToken)).ToNoContent();

    /// <summary>
    /// Describes the sign-in waiting for the second factor.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The pending sign-in, or 401 when there is none.</returns>
    [HttpGet("login/pending")]
    [AllowAnonymous]
    public async Task<Results<Ok<PendingSignInResponseDto>, ProblemHttpResult>> GetPendingSignInAsync(
        IRequestHandler<GetPendingSignInQuery, Result<PendingSignInResponseDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetPendingSignInQuery(), cancellationToken)).ToOk();

    /// <summary>
    /// Completes the sign-in with an authenticator code.
    /// </summary>
    /// <param name="code">The code.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 when signed in.</returns>
    [HttpPost("login/two-factor")]
    [AllowAnonymous]
    public async Task<Results<NoContent, ProblemHttpResult>> CompleteSignInWithAuthenticatorAsync(
        CodeRequestDto code,
        IRequestHandler<CompleteSignInWithAuthenticatorCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new CompleteSignInWithAuthenticatorCommand(code.Code, code.RememberMe), cancellationToken)).ToNoContent();

    /// <summary>
    /// Completes the sign-in with a one-time recovery code instead of the authenticator.
    /// </summary>
    /// <param name="code">The recovery code.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 when signed in.</returns>
    [HttpPost("login/recovery")]
    [AllowAnonymous]
    public async Task<Results<NoContent, ProblemHttpResult>> CompleteSignInWithRecoveryCodeAsync(
        CodeRequestDto code,
        IRequestHandler<CompleteSignInWithRecoveryCodeCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new CompleteSignInWithRecoveryCodeCommand(code.Code), cancellationToken)).ToNoContent();

    /// <summary>
    /// Creates the authenticator key of the pending user (once) with its QR code.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The key; 403 <c>email_code_required</c> after an administrator's reset, until the code e-mailed to the
    /// account's address is entered.</returns>
    [HttpGet("login/authenticator")]
    [AllowAnonymous]
    public async Task<Results<Ok<AuthenticatorSetupResponseDto>, ProblemHttpResult>> GetAuthenticatorKeyAsync(
        IRequestHandler<GetAuthenticatorKeyQuery, Result<AuthenticatorSetupResponseDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetAuthenticatorKeyQuery(), cancellationToken)).ToOk();

    /// <summary>
    /// E-mails the code that lets the pending user connect a new authenticator after an administrator's reset (audit AUTH-02:
    /// the password alone is not enough then).
    /// </summary>
    /// <param name="previous">The token of the code the browser holds, if any: that code stays valid too.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The opaque token to send back with the code; 429 <c>too_many_codes</c>; 503 <c>email_unavailable</c>.</returns>
    [HttpPost("login/authenticator/email-code")]
    [AllowAnonymous]
    public async Task<Results<Ok<AuthenticatorCodeSentDto>, ProblemHttpResult>> SendAuthenticatorCodeAsync(
        AuthenticatorCodeRequestDto previous,
        IRequestHandler<SendAuthenticatorCodeCommand, Result<AuthenticatorCodeSentDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new SendAuthenticatorCodeCommand(previous.PreviousToken), cancellationToken)).ToOk();

    /// <summary>
    /// Checks the code e-mailed to the pending user: the authenticator can be connected in this browser from then on.
    /// </summary>
    /// <param name="confirmation">The token and the code.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204; 400 <c>email_code_invalid</c> or <c>email_confirmation_invalid</c>; 429 <c>too_many_attempts</c>.</returns>
    [HttpPost("login/authenticator/email-code/confirmation")]
    [AllowAnonymous]
    public async Task<Results<NoContent, ProblemHttpResult>> ConfirmAuthenticatorCodeAsync(
        AuthenticatorCodeConfirmationDto confirmation,
        IRequestHandler<ConfirmAuthenticatorCodeCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ConfirmAuthenticatorCodeCommand(confirmation.Token, confirmation.Code), cancellationToken)).ToNoContent();

    /// <summary>
    /// Verifies the first authenticator code, enables two-factor authentication, issues recovery codes and signs in.
    /// </summary>
    /// <param name="code">The code.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The recovery codes, shown once.</returns>
    [HttpPost("login/authenticator")]
    [AllowAnonymous]
    public async Task<Results<Ok<RecoveryCodesResponseDto>, ProblemHttpResult>> EnrollAuthenticatorAsync(
        CodeRequestDto code,
        IRequestHandler<EnrollAuthenticatorCommand, Result<RecoveryCodesResponseDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new EnrollAuthenticatorCommand(code.Code, code.RememberMe), cancellationToken)).ToOk();

    /// <summary>
    /// Tells how long the sign-in of this browser still lasts. Asking does not prolong it, and neither does any other
    /// request: only what the person does (<see cref="ReportActivityAsync"/>).
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The time left.</returns>
    [HttpGet("session")]
    public async Task<Results<Ok<SessionDto>, ProblemHttpResult>> GetSessionAsync(
        IRequestHandler<GetSessionQuery, Result<SessionDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetSessionQuery(User.SignInId ?? Guid.Empty), cancellationToken)).ToOk();

    /// <summary>
    /// Reports that the person used the pointer or the keyboard: the sign-in goes on for the idle timeout from then, never
    /// past its longest time.
    /// </summary>
    /// <param name="activity">When it was.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The time left.</returns>
    [HttpPut("session/activity")]
    public async Task<Results<Ok<SessionDto>, ProblemHttpResult>> ReportActivityAsync(
        ActivityRequestDto activity,
        IRequestHandler<ReportActivityCommand, Result<SessionDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ReportActivityCommand(User.SignInId ?? Guid.Empty, activity.SecondsAgo), cancellationToken)).ToOk();

    /// <summary>
    /// Signs out: revokes the refresh token family, removes the token cookies and has the browser forget what it cached
    /// of the cabinet (photos and files are cached; audit WEB-08). Only the cache: the cookies left keep the language and
    /// the known device, the storage the theme — nothing of the session.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204.</returns>
    [HttpPost("logout")]
    [AllowAnonymous]
    public async Task<Results<NoContent, ProblemHttpResult>> SignOutAsync(
        IRequestHandler<SignOutCommand, Result> handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new SignOutCommand(), cancellationToken);
        if (result.IsSuccess)
        {
            Response.Headers["Clear-Site-Data"] = "\"cache\"";
        }

        return result.ToNoContent();
    }

    /// <summary>
    /// Changes the password of the signed-in user and re-issues the tokens of this browser; the other sign-ins end.
    /// </summary>
    /// <remarks>
    /// Safe to continue this browser's sign-in (review R1-Z01): the request's own change, which
    /// needed the current password, set the new security stamp on top of the one the request was authenticated under; a sign-in an administrator ended meanwhile is not
    /// continued (<c>JwtAuthenticationHandler</c>).
    /// </remarks>
    /// <param name="passwords">The passwords.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="userManager">The user manager.</param>
    /// <param name="signInManager">The sign-in manager.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 when changed.</returns>
    [HttpPost("password")]
    public async Task<Results<NoContent, ProblemHttpResult>> ChangePasswordAsync(
        ChangePasswordRequestDto passwords,
        IRequestHandler<ChangePasswordCommand, Result> handler,
        UserManager<User> userManager,
        SignInManager<User> signInManager,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new ChangePasswordCommand(passwords.CurrentPassword ?? string.Empty, passwords.NewPassword ?? string.Empty), cancellationToken);
        if (result.IsSuccess && await userManager.GetUserAsync(User) is { } user)
        {
            await signInManager.RefreshSignInAsync(user);
        }

        return result.ToNoContent();
    }

    /// <summary>
    /// Changes the interface language: remembered in this browser and, for a signed-in user, saved in the profile with
    /// the tokens re-issued so the new language applies at once.
    /// </summary>
    /// <remarks>
    /// Safe to continue this browser's sign-in (review R1-Z01): the language changes no security stamp, so the
    /// family is renewed only under the very stamp the request was authenticated under; a sign-in an administrator ended meanwhile is not
    /// continued (<c>JwtAuthenticationHandler</c>).
    /// </remarks>
    /// <param name="language">The language.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="userManager">The user manager.</param>
    /// <param name="signInManager">The sign-in manager.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204.</returns>
    [HttpPut("language")]
    [AllowAnonymous]
    public async Task<Results<NoContent, ProblemHttpResult>> SetLanguageAsync(
        LanguageRequestDto language,
        IRequestHandler<SetLanguageCommand, Result> handler,
        UserManager<User> userManager,
        SignInManager<User> signInManager,
        CancellationToken cancellationToken)
    {
        if (Languages.Normalize(language.Language) is not { } code)
        {
            return Error.Validation(Texts.T("Такої мови інтерфейсу немає. Оберіть українську або англійську.")).ToProblem();
        }

        if (HttpContext.User.UserId is not null)
        {
            var saved = await handler.HandleAsync(new SetLanguageCommand(code), cancellationToken);
            if (!saved.IsSuccess)
            {
                return saved.Error.ToProblem();
            }

            if (await userManager.GetUserAsync(HttpContext.User) is { } user)
            {
                await signInManager.RefreshSignInAsync(user);
            }
        }

        LanguageCultureProvider.Remember(HttpContext.Response, code);
        return TypedResults.NoContent();
    }

    /// <summary>
    /// Describes an organization for the client.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="access">Why the user may act there.</param>
    /// <returns>The summary.</returns>
    private static OrganizationSummaryDto Summary(ODC.Platform.Shared.Domain.Tenancy.Organization organization, OrganizationAccess access)
        => new(organization.Id, organization.Code, organization.Name, organization.ShortName, access);
}
