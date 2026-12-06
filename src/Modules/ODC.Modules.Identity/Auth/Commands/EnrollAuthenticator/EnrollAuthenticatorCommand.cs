using ODC.Modules.Identity.Auth.Dtos;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Identity.Auth.Commands.EnrollAuthenticator;

/// <summary>
/// The first code of the new authenticator.
/// </summary>
/// <param name="Code">The code.</param>
/// <param name="RememberMe">Whether the sign-in survives the browser session.</param>
[NoPermission("A step of the sign-in or of the own account.")]
public sealed record EnrollAuthenticatorCommand(string? Code, bool RememberMe) : ICommand<Result<RecoveryCodesResponseDto>>;
