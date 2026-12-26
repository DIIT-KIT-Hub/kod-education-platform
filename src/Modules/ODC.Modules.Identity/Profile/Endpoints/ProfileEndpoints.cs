using ODC.Modules.Identity.Profile.Commands.ConfirmEmail;
using ODC.Modules.Identity.Profile.Commands.RegenerateRecoveryCodes;
using ODC.Modules.Identity.Profile.Commands.SendEmailConfirmation;
using ODC.Modules.Identity.Profile.Commands.SetProfilePhoto;
using ODC.Modules.Identity.Profile.Commands.SignOutEverywhere;
using ODC.Modules.Identity.Profile.Commands.UpdateColors;
using ODC.Modules.Identity.Profile.Commands.UpdateProfile;
using ODC.Modules.Identity.Profile.Commands.UpdateProfileTaxNumber;
using ODC.Modules.Identity.Profile.Queries.GetProfile;
using ODC.Platform.Endpoints;

namespace ODC.Modules.Identity.Profile.Endpoints;

/// <summary>
/// The person's own profile, contacts and security settings.
/// </summary>
internal static class ProfileEndpoints
{
    /// <summary>
    /// Maps <c>/api/v1/profile</c>: every address of the group but the photo with what they share.
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    public static void MapProfile(this IEndpointRouteBuilder endpoints)
        => endpoints.MapGroup($"{ApiRoutes.Root}/profile")
            .WithTags("Profile")
            .MapEndpoint<GetProfileEndpoint>()
            .MapEndpoint<UpdateProfileEndpoint>()
            .MapEndpoint<UpdateProfileTaxNumberEndpoint>()
            .MapEndpoint<UpdateColorsEndpoint>()
            .MapEndpoint<SendEmailConfirmationEndpoint>()
            .MapEndpoint<ConfirmEmailEndpoint>()
            .MapEndpoint<RegenerateRecoveryCodesEndpoint>()
            .MapEndpoint<SignOutEverywhereEndpoint>();

    /// <summary>
    /// Maps <c>/api/v1/profile/photo</c>, which the process that serves the cabinet answers and not the authentication server.
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    public static void MapProfilePhoto(this IEndpointRouteBuilder endpoints)
        => endpoints.MapGroup($"{ApiRoutes.Root}/profile")
            .WithTags("Profile")
            .MapEndpoint<SetProfilePhotoEndpoint>();
}
