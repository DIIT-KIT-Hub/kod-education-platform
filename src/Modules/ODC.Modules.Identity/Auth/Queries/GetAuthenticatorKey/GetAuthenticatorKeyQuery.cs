using ODC.Modules.Identity.Auth.Dtos;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Identity.Auth.Queries.GetAuthenticatorKey;

/// <summary>
/// The authenticator key of the pending user.
/// </summary>
[NoPermission("A step of the sign-in or of the own account.")]
public sealed record GetAuthenticatorKeyQuery : IQuery<Result<AuthenticatorSetupResponseDto>>;
