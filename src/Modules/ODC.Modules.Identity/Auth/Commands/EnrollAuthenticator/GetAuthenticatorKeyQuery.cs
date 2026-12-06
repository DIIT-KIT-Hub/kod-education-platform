using ODC.SharedKernel;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Identity.Auth.Commands.EnrollAuthenticator;

/// <summary>
/// The authenticator key of the pending user.
/// </summary>
[NoPermission("A step of the sign-in or of the own account.")]
public sealed record GetAuthenticatorKeyQuery : IQuery<Result<AuthenticatorSetupResponse>>;
