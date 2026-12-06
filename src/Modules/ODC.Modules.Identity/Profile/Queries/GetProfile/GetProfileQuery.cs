using ODC.Modules.Identity.Profile.Dtos;
using ODC.SharedKernel;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Identity.Profile.Queries.GetProfile;

/// <summary>
/// The request.
/// </summary>
[NoPermission("The person's own data: the handler reads only theirs.")]
public sealed record GetProfileQuery : IQuery<Result<ProfileDto>>;
