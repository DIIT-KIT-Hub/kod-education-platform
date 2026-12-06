using ODC.SharedKernel;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Identity.Auth.Commands.CompleteSignIn;

/// <summary>
/// The pending sign-in.
/// </summary>
[NoPermission("A step of the sign-in or of the own account.")]
public sealed record GetPendingSignInQuery : IQuery<Result<PendingSignInResponse>>;
