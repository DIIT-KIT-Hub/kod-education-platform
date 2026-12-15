using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using ODC.Modules.Identity.Profile.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Profile.Commands.UpdateProfile;

/// <summary>
/// <c>PATCH /api/v1/profile</c>.
/// </summary>
internal sealed class UpdateProfileEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api) => ProfileAccount.MapProfile(api).MapPatch(string.Empty, HandleAsync);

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
    /// <param name="principal">The signed-in user.</param>
    /// <param name="userManager">The user manager.</param>
    /// <param name="signInManager">The sign-in manager.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        ProfileUpdateRequestDto changes,
        IRequestHandler<UpdateProfileCommand, Result> handler,
        ClaimsPrincipal principal,
        UserManager<User> userManager,
        SignInManager<User> signInManager,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new UpdateProfileCommand(changes), cancellationToken);
        if (result.IsSuccess && (changes.LastName ?? changes.FirstName ?? changes.MiddleName ?? changes.Email) is not null)
        {
            // The access token carries the name and the e-mail: re-issue it so the cabinet shows the new ones at once.
            await ProfileAccount.RefreshSignInAsync(principal, userManager, signInManager);
        }

        return result.ToNoContent();
    }
}
