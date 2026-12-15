using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using ODC.Modules.Identity.Profile.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Profile.Commands.SetProfilePhoto;

/// <summary>
/// <c>PUT /api/v1/profile/photo</c> (multipart).
/// </summary>
internal sealed class SetProfilePhotoEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api)
        => ProfileAccount.MapProfile(api).MapPut("photo", HandleAsync).WithMetadata(new RequestSizeLimitAttribute(FileRules.MaxImageSize + (64 * 1024)));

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
    /// <param name="principal">The signed-in user.</param>
    /// <param name="userManager">The user manager.</param>
    /// <param name="signInManager">The sign-in manager.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The identifier of the new photo (its URL is <c>/media/{id}</c>).</returns>
    private static async Task<Results<Ok<Guid>, ProblemHttpResult>> HandleAsync(
        IFormFile? file,
        [FromForm] PhotoCropFormDto? crop,
        IRequestHandler<SetProfilePhotoCommand, Result<Guid>> handler,
        ClaimsPrincipal principal,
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
            await ProfileAccount.RefreshSignInAsync(principal, userManager, signInManager);
        }

        return result.ToOk();
    }
}
