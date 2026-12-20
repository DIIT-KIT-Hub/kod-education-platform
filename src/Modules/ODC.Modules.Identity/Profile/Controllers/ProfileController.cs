using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.RateLimiting;
using ODC.Modules.Identity.Auth.Dtos;
using ODC.Modules.Identity.Profile.Commands.ConfirmEmail;
using ODC.Modules.Identity.Profile.Commands.RegenerateRecoveryCodes;
using ODC.Modules.Identity.Profile.Commands.SendEmailConfirmation;
using ODC.Modules.Identity.Profile.Commands.SetProfilePhoto;
using ODC.Modules.Identity.Profile.Commands.SignOutEverywhere;
using ODC.Modules.Identity.Profile.Commands.UpdateColors;
using ODC.Modules.Identity.Profile.Commands.UpdateProfile;
using ODC.Modules.Identity.Profile.Commands.UpdateProfileTaxNumber;
using ODC.Modules.Identity.Profile.Dtos;
using ODC.Modules.Identity.Profile.Queries.GetProfile;
using ODC.Modules.Identity.Profile.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Profile.Controllers;

/// <summary>
/// The person's own profile, contacts and security settings.
/// </summary>
[Route("api/v1/profile")]
internal sealed class ProfileController : ApiControllerBase
{
    /// <summary>
    /// Gets the profile.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The profile.</returns>
    [HttpGet]
    public async Task<Results<Ok<ProfileDto>, ProblemHttpResult>> GetProfileAsync(
        IRequestHandler<GetProfileQuery, Result<ProfileDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetProfileQuery(), cancellationToken)).ToOk();

    /// <summary>
    /// Updates the contact phone number and, for users who administer their whole account, the name and the e-mail.
    /// </summary>
    /// <remarks>
    /// Safe to continue this browser's sign-in (review R1-Z01): the profile changes no security stamp, so the family is
    /// renewed only under the very stamp the request was authenticated under; a sign-in an administrator ended meanwhile
    /// is not continued (<c>JwtAuthenticationHandler</c>).
    /// </remarks>
    /// <param name="changes">The changes.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="userManager">The user manager.</param>
    /// <param name="signInManager">The sign-in manager.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    [HttpPatch]
    public async Task<Results<NoContent, ProblemHttpResult>> UpdateProfileAsync(
        ProfileUpdateRequestDto changes,
        IRequestHandler<UpdateProfileCommand, Result> handler,
        UserManager<User> userManager,
        SignInManager<User> signInManager,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new UpdateProfileCommand(changes), cancellationToken);
        if (result.IsSuccess && (changes.LastName ?? changes.FirstName ?? changes.MiddleName ?? changes.Email) is not null)
        {
            // The access token carries the name and the e-mail: re-issue it so the cabinet shows the new ones at once.
            await ProfileAccount.RefreshSignInAsync(User, userManager, signInManager);
        }

        return result.ToNoContent();
    }

    /// <summary>
    /// Enters or changes the person's own taxpayer number (a platform administrator only).
    /// </summary>
    /// <param name="body">The number.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204; 400 for an invalid number; 403 <c>forbidden</c> for anyone else; 409 <c>tax_number_taken</c>.</returns>
    [HttpPut("tax-number")]
    public async Task<Results<NoContent, ProblemHttpResult>> UpdateProfileTaxNumberAsync(
        UpdateProfileTaxNumberRequestDto body,
        IRequestHandler<UpdateProfileTaxNumberCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new UpdateProfileTaxNumberCommand(body.TaxNumber), cancellationToken)).ToNoContent();

    /// <summary>
    /// Replaces the profile photo (JPEG, PNG, WebP, AVIF or GIF up to 15 MB, stored as AVIF): the chosen square, or
    /// the centre square when no crop is sent.
    /// </summary>
    /// <remarks>
    /// Safe to continue this browser's sign-in (review R1-Z01): the photo changes no security stamp, so the family
    /// is renewed only under the very stamp the request was authenticated under; a sign-in an administrator ended meanwhile is not
    /// continued (<c>JwtAuthenticationHandler</c>).
    /// </remarks>
    /// <param name="file">The photo (required; optional only in the document because the client builds the form itself).</param>
    /// <param name="crop">The crop square as fractions of the image (optional).</param>
    /// <param name="handler">The handler.</param>
    /// <param name="userManager">The user manager.</param>
    /// <param name="signInManager">The sign-in manager.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The identifier of the new photo (its URL is <c>/media/{id}</c>).</returns>
    [HttpPut("photo")]
    [RequestSizeLimit(UploadRequestLimits.Image)]
    public async Task<Results<Ok<Guid>, ProblemHttpResult>> SetProfilePhotoAsync(
        IFormFile? file,
        [FromForm] PhotoCropFormDto? crop,
        IRequestHandler<SetProfilePhotoCommand, Result<Guid>> handler,
        UserManager<User> userManager,
        SignInManager<User> signInManager,
        CancellationToken cancellationToken)
    {
        if (file is null)
        {
            return Error.Validation(Texts.T("Оберіть фото.")).ToProblem();
        }

        await using var content = file.OpenReadStream();
        var result = await handler.HandleAsync(new SetProfilePhotoCommand(new FileUpload(content, file.FileName, file.ContentType, file.Length), crop?.ToCrop()), cancellationToken);
        if (result.IsSuccess)
        {
            // The access token carries the photo: without a new one the cabinet would keep asking for it.
            await ProfileAccount.RefreshSignInAsync(User, userManager, signInManager);
        }

        return result.ToOk();
    }

    /// <summary>
    /// Replaces the person's own colours of the interface, one palette per theme; the auth context carries them.
    /// </summary>
    /// <param name="colors">The palettes; a theme without one goes back to the cabinet's colours.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204; 400 for a colour that is not <c>#rrggbb</c>.</returns>
    [HttpPut("colors")]
    public async Task<Results<NoContent, ProblemHttpResult>> UpdateColorsAsync(
        InterfaceColorsDto colors,
        IRequestHandler<UpdateColorsCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new UpdateColorsCommand(colors), cancellationToken)).ToNoContent();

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
    [HttpPost("email/code")]
    [EnableRateLimiting(RateLimitPolicies.EmailConfirmations)]
    public async Task<Results<Ok<EmailConfirmationDto>, ProblemHttpResult>> SendEmailConfirmationAsync(
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] SendEmailConfirmationRequestDto? body,
        IRequestHandler<SendEmailConfirmationCommand, Result<EmailConfirmationDto>> handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new SendEmailConfirmationCommand(body?.PreviousToken), cancellationToken);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.Error.ToProblem();
    }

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
    [HttpPost("email/confirmation")]
    public async Task<Results<NoContent, ProblemHttpResult>> ConfirmEmailAsync(
        ConfirmEmailRequestDto body,
        IRequestHandler<ConfirmEmailCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ConfirmEmailCommand(body.Token, body.Code), cancellationToken)).ToNoContent();

    /// <summary>
    /// Replaces the recovery codes after the authenticator code is confirmed: a valid session alone is not enough.
    /// </summary>
    /// <param name="stepUp">The authenticator code.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The new codes (shown once).</returns>
    [HttpPost("recovery-codes")]
    public async Task<Results<Ok<RecoveryCodesResponseDto>, ProblemHttpResult>> RegenerateRecoveryCodesAsync(
        StepUpRequestDto stepUp,
        IRequestHandler<RegenerateRecoveryCodesCommand, Result<IReadOnlyList<string>>> handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new RegenerateRecoveryCodesCommand(stepUp.Code), cancellationToken);
        return result.IsSuccess ? TypedResults.Ok(new RecoveryCodesResponseDto(result.Value)) : result.Error.ToProblem();
    }

    /// <summary>
    /// Signs out on every other device: tokens issued before are no longer renewed, this browser gets new ones.
    /// </summary>
    /// <remarks>
    /// Safe to continue this browser's sign-in (review R1-Z01): the request itself set the new security stamp on
    /// top of the one it was authenticated under; a sign-in an administrator ended meanwhile is not
    /// continued (<c>JwtAuthenticationHandler</c>).
    /// </remarks>
    /// <param name="handler">The handler.</param>
    /// <param name="userManager">The user manager.</param>
    /// <param name="signInManager">The sign-in manager.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    [HttpPost("sign-out-everywhere")]
    public async Task<Results<NoContent, ProblemHttpResult>> SignOutEverywhereAsync(
        IRequestHandler<SignOutEverywhereCommand, Result> handler,
        UserManager<User> userManager,
        SignInManager<User> signInManager,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new SignOutEverywhereCommand(), cancellationToken);
        if (result.IsSuccess)
        {
            await ProfileAccount.RefreshSignInAsync(User, userManager, signInManager);
        }

        return result.ToNoContent();
    }
}
