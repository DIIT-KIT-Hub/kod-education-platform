using ODC.Modules.Identity.Auth.Dtos;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Identity.Auth.Queries.GetPendingSignIn;

/// <summary>
/// The pending sign-in.
/// </summary>
[NoPermission("A step of the sign-in or of the own account.")]
public sealed record GetPendingSignInQuery : IQuery<Result<PendingSignInResponseDto>>;
