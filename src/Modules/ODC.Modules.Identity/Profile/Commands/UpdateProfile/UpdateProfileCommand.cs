using ODC.Modules.Identity.Profile.Dtos;
using ODC.SharedKernel;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Identity.Profile.Commands.UpdateProfile;

/// <summary>
/// The request.
/// </summary>
/// <param name="Changes">The changes; a missing name part or e-mail keeps the stored one.</param>
[NoPermission("The person's own data: the handler reads only theirs.")]
public sealed record UpdateProfileCommand(ProfileUpdateRequestDto Changes) : ICommand<Result>;
